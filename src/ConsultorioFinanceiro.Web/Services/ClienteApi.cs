using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Web.Services;

/// <summary>Um pedido que não deu certo; a mensagem já está pronta para a tela.</summary>
public class FalhaDaApiException(string mensagem, Exception? causa = null) : Exception(mensagem, causa);

/// <summary>O acesso venceu, foi encerrado ou não existe.</summary>
public sealed class SemAcessoException(string mensagem) : FalhaDaApiException(mensagem);

/// <summary>Chamadas à API, com o token antifalsificação nas que gravam e os erros traduzidos.</summary>
public sealed class ClienteApi(HttpClient http)
{
    private const string SemConexao = "Não foi possível falar com o sistema. Confira a internet e tente de novo.";

    public Task<T> LerAsync<T>(string rota) => EnviarAsync<T>(HttpMethod.Get, rota, null);

    public Task<T> GravarAsync<T>(string rota, object? corpo = null) => EnviarAsync<T>(HttpMethod.Post, rota, corpo);

    /// <summary>Quando a API responde só "criado", sem corpo.</summary>
    public Task CriarAsync(string rota, object corpo) => EnviarAsync<object?>(HttpMethod.Post, rota, corpo);

    public Task<T> AlterarAsync<T>(string rota, object corpo) => EnviarAsync<T>(HttpMethod.Put, rota, corpo);

    public Task ApagarAsync(string rota) => EnviarAsync<object?>(HttpMethod.Delete, rota, null);

    private async Task<T> EnviarAsync<T>(HttpMethod metodo, string rota, object? corpo)
    {
        try
        {
            using var pedido = new HttpRequestMessage(metodo, rota);
            if (metodo != HttpMethod.Get)
            {
                // pedido a cada gravação: o token muda ao entrar e ao sair, inclusive em outra aba
                var token = await http.GetFromJsonAsync<TokenResponse>("api/acesso/token");
                pedido.Headers.Add(TokenResponse.Cabecalho, token!.Token);
            }
            if (corpo is not null)
                pedido.Content = JsonContent.Create(corpo, corpo.GetType());

            using var resposta = await http.SendAsync(pedido);
            if (resposta.StatusCode == HttpStatusCode.NoContent || resposta is { IsSuccessStatusCode: true, Content.Headers.ContentLength: 0 })
                return default!;
            if (resposta.IsSuccessStatusCode)
                return (await resposta.Content.ReadFromJsonAsync<T>())!;
            if (resposta.StatusCode == HttpStatusCode.TooManyRequests)
                throw new FalhaDaApiException("Muitas tentativas. Aguarde um minuto.");

            var mensagem = await MensagemDeErroAsync(resposta);
            throw resposta.StatusCode == HttpStatusCode.Unauthorized
                ? new SemAcessoException(mensagem)
                : new FalhaDaApiException(mensagem);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException)
        {
            throw new FalhaDaApiException(SemConexao, e);
        }
    }

    private static async Task<string> MensagemDeErroAsync(HttpResponseMessage resposta)
    {
        if ((int)resposta.StatusCode >= 500)
            return "O sistema encontrou um erro. Tente de novo em instantes.";
        var problema = await resposta.Content.ReadFromJsonAsync<Problema>();
        return problema?.Errors?.Values.SelectMany(e => e).FirstOrDefault()
            ?? problema?.Detail
            ?? "Confira os dados e tente de novo.";
    }

    private sealed record Problema(string? Detail, Dictionary<string, string[]>? Errors);
}

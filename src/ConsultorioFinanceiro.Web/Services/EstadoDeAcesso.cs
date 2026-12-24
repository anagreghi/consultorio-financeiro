using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Web.Services;

/// <summary>Quem está usando o sistema. O cookie é invisível para o site, então quem responde é a API.</summary>
public sealed class EstadoDeAcesso(ClienteApi api)
{
    public event Action? Mudou;

    public AcessoResponse? Atual { get; private set; }

    /// <summary>Recado para a tela de entrada, quando o acesso termina sem a usuária pedir.</summary>
    public string? Aviso { get; private set; }

    /// <summary>Descobre se já existe um acesso válido, ao abrir ou recarregar a página.</summary>
    public async Task CarregarAsync()
    {
        try
        {
            Definir(await api.LerAsync<AcessoResponse>("api/acesso/eu"));
        }
        catch (SemAcessoException)
        {
            Definir(null);
        }
    }

    public async Task EntrarAsync(EntrarRequest pedido) =>
        Definir(await api.GravarAsync<AcessoResponse>("api/acesso/entrar", pedido));

    public Task TrocarSenhaAsync(TrocarSenhaRequest pedido) => ProtegidoAsync(async () =>
        Definir(await api.GravarAsync<AcessoResponse>("api/acesso/senha", pedido)));

    public Task SairAsync() => ProtegidoAsync(async () =>
    {
        await api.GravarAsync<object?>("api/acesso/sair");
        Definir(null);
    });

    /// <summary>Executa uma chamada e volta para a tela de entrada se o acesso tiver terminado.</summary>
    public async Task ProtegidoAsync(Func<Task> acao)
    {
        try
        {
            await acao();
        }
        catch (SemAcessoException)
        {
            Definir(null, "Seu acesso terminou. Entre de novo.");
        }
    }

    private void Definir(AcessoResponse? acesso, string? aviso = null)
    {
        Atual = acesso;
        Aviso = aviso;
        Mudou?.Invoke();
    }
}

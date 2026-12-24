using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConsultorioFinanceiro.Tests;

public sealed class PasskeyTests : IDisposable
{
    private const string Eu = "/api/acesso/eu";

    private readonly ApiFactory _api = new();
    private readonly HttpClient _http;
    private readonly AutenticadorDeSoftware _autenticador = new();

    public PasskeyTests() => _http = _api.NovoAparelho();

    public void Dispose()
    {
        _autenticador.Dispose();
        _api.Dispose();
    }

    private static void Confere(HttpStatusCode esperado, HttpResponseMessage resposta) => Assert.Equal(esperado, resposta.StatusCode);

    private async Task EntrarComSenhaDefinitivaAsync()
    {
        Confere(HttpStatusCode.OK, await _http.EntrarAsync(ApiFactory.SenhaInicial));
        Confere(HttpStatusCode.OK, await _http.TrocarSenhaAsync(ApiFactory.SenhaInicial, ApiFactory.SenhaDefinitiva));
    }

    private static async Task<PasskeyOpcoesResponse> OpcoesAsync(HttpResponseMessage resposta)
    {
        Confere(HttpStatusCode.OK, resposta);
        return (await resposta.Content.ReadFromJsonAsync<PasskeyOpcoesResponse>())!;
    }

    private async Task<HttpResponseMessage> CadastrarAsync(HttpClient http, AutenticadorDeSoftware autenticador, string nome = "celular")
    {
        var desafio = await OpcoesAsync(await http.GravarAsync("/api/acesso/passkeys/opcoes"));
        return await http.GravarAsync("/api/acesso/passkeys",
            new PasskeyCadastrarRequest { Id = desafio.Id, Nome = nome, Resposta = autenticador.Criar(desafio.Opcoes) });
    }

    private static async Task<HttpResponseMessage> EntrarComPasskeyAsync(HttpClient http, AutenticadorDeSoftware autenticador)
    {
        var desafio = await OpcoesAsync(await http.GravarAsync("/api/acesso/passkey/entrar/opcoes"));
        return await http.GravarAsync("/api/acesso/passkey/entrar",
            new PasskeyRespostaRequest { Id = desafio.Id, Resposta = autenticador.Usar(desafio.Opcoes) });
    }

    [Fact]
    public async Task Opcoes_de_cadastro_trazem_o_rp_id_configurado_e_exigem_verificacao_do_usuario()
    {
        await EntrarComSenhaDefinitivaAsync();
        var desafio = await OpcoesAsync(await _http.GravarAsync("/api/acesso/passkeys/opcoes"));

        using var json = JsonDocument.Parse(desafio.Opcoes);
        var raiz = json.RootElement;
        Assert.Equal(ApiFactory.RpId, raiz.GetProperty("rp").GetProperty("id").GetString());
        var selecao = raiz.GetProperty("authenticatorSelection");
        Assert.Equal("required", selecao.GetProperty("userVerification").GetString());
        Assert.Equal("required", selecao.GetProperty("residentKey").GetString());
        Assert.Equal("none", raiz.GetProperty("attestation").GetString());
        // o identificador da usuária no WebAuthn é aleatório, não o nome nem o id do banco
        Assert.Equal(32, B64.Ler(raiz.GetProperty("user").GetProperty("id").GetString()!).Length);
        Assert.True(B64.Ler(raiz.GetProperty("challenge").GetString()!).Length >= 16);
    }

    [Fact]
    public async Task Opcoes_de_entrada_trazem_o_rp_id_e_exigem_verificacao_do_usuario()
    {
        var desafio = await OpcoesAsync(await _http.GravarAsync("/api/acesso/passkey/entrar/opcoes"));
        using var json = JsonDocument.Parse(desafio.Opcoes);
        Assert.Equal(ApiFactory.RpId, json.RootElement.GetProperty("rpId").GetString());
        Assert.Equal("required", json.RootElement.GetProperty("userVerification").GetString());
    }

    [Fact]
    public async Task Cadastro_exige_login_completo_e_autenticacao_recente()
    {
        Confere(HttpStatusCode.Unauthorized, await _http.GravarAsync("/api/acesso/passkeys/opcoes"));

        await _http.EntrarAsync(ApiFactory.SenhaInicial);
        Confere(HttpStatusCode.Forbidden, await _http.GravarAsync("/api/acesso/passkeys/opcoes")); // senha provisória
        await _http.TrocarSenhaAsync(ApiFactory.SenhaInicial, ApiFactory.SenhaDefinitiva);

        _api.Relogio.Advance(TimeSpan.FromMinutes(11));
        var recusada = await _http.GravarAsync("/api/acesso/passkeys/opcoes");
        Confere(HttpStatusCode.Forbidden, recusada);
        Assert.Contains(TiposDeProblema.ReautenticacaoNecessaria, await recusada.Content.ReadAsStringAsync());

        Confere(HttpStatusCode.NoContent, await _http.ReautenticarAsync(ApiFactory.SenhaDefinitiva));
        await OpcoesAsync(await _http.GravarAsync("/api/acesso/passkeys/opcoes"));
    }

    [Fact]
    public async Task Cadastra_entra_e_confirma_a_identidade_com_passkey()
    {
        await EntrarComSenhaDefinitivaAsync();
        var cadastro = await CadastrarAsync(_http, _autenticador);
        Confere(HttpStatusCode.Created, cadastro);
        var criada = (await cadastro.Content.ReadFromJsonAsync<PasskeyResponse>())!;
        Assert.Equal("celular", criada.Nome);

        using var outro = _api.NovoAparelho();
        var entrada = await EntrarComPasskeyAsync(outro, _autenticador);
        Confere(HttpStatusCode.OK, entrada);
        Assert.Equal(new AcessoResponse(ApiFactory.Usuario, false), await entrada.Content.ReadFromJsonAsync<AcessoResponse>());
        Confere(HttpStatusCode.OK, await outro.GetAsync(Eu));

        var lista = await outro.GetFromJsonAsync<List<PasskeyResponse>>("/api/acesso/passkeys");
        Assert.NotNull(Assert.Single(lista!).UsadaEmUtc);

        // depois de 11 minutos, remover pede confirmação; a passkey confirma
        _api.Relogio.Advance(TimeSpan.FromMinutes(11));
        Confere(HttpStatusCode.Forbidden, await outro.ApagarAsync($"/api/acesso/passkeys/{criada.Id}"));
        var desafio = await OpcoesAsync(await outro.GravarAsync("/api/acesso/passkey/reautenticar/opcoes"));
        using (var json = JsonDocument.Parse(desafio.Opcoes))
            Assert.Equal(B64.Escrever(_autenticador.IdDaCredencial), json.RootElement.GetProperty("allowCredentials")[0].GetProperty("id").GetString());
        Confere(HttpStatusCode.NoContent, await outro.GravarAsync("/api/acesso/passkey/reautenticar",
            new PasskeyRespostaRequest { Id = desafio.Id, Resposta = _autenticador.Usar(desafio.Opcoes) }));
        Confere(HttpStatusCode.NoContent, await outro.ApagarAsync($"/api/acesso/passkeys/{criada.Id}"));

        // removida, não entra mais
        using var terceiro = _api.NovoAparelho();
        Confere(HttpStatusCode.Unauthorized, await EntrarComPasskeyAsync(terceiro, _autenticador));
    }

    [Fact]
    public async Task Autenticador_sem_verificacao_do_usuario_e_recusado()
    {
        await EntrarComSenhaDefinitivaAsync();
        _autenticador.VerificaUsuario = false;
        Confere(HttpStatusCode.BadRequest, await CadastrarAsync(_http, _autenticador));

        _autenticador.VerificaUsuario = true;
        Confere(HttpStatusCode.Created, await CadastrarAsync(_http, _autenticador));
        _autenticador.VerificaUsuario = false;
        using var outro = _api.NovoAparelho();
        Confere(HttpStatusCode.Unauthorized, await EntrarComPasskeyAsync(outro, _autenticador));
        Confere(HttpStatusCode.Unauthorized, await outro.GetAsync(Eu));
    }

    [Fact]
    public async Task Resposta_de_outro_site_ou_desafio_reusado_sao_recusados()
    {
        await EntrarComSenhaDefinitivaAsync();
        Confere(HttpStatusCode.Created, await CadastrarAsync(_http, _autenticador));

        using var outro = _api.NovoAparelho();
        async Task<HttpResponseMessage> TentarAsync(string? rpId = null)
        {
            var d = await OpcoesAsync(await outro.GravarAsync("/api/acesso/passkey/entrar/opcoes"));
            return await outro.GravarAsync("/api/acesso/passkey/entrar",
                new PasskeyRespostaRequest { Id = d.Id, Resposta = _autenticador.Usar(d.Opcoes, rpId) });
        }

        // site falso: a origem não confere
        _autenticador.Origem = "https://consultorio-falso.exemplo";
        Confere(HttpStatusCode.Unauthorized, await TentarAsync());
        _autenticador.Origem = ApiFactory.Origem;
        // assinatura feita para outro domínio (RP ID)
        Confere(HttpStatusCode.Unauthorized, await TentarAsync(rpId: "consultorio-falso.exemplo"));
        Confere(HttpStatusCode.Unauthorized, await outro.GetAsync(Eu));

        // o mesmo desafio não vale duas vezes
        var desafio = await OpcoesAsync(await outro.GravarAsync("/api/acesso/passkey/entrar/opcoes"));
        var resposta = _autenticador.Usar(desafio.Opcoes);
        var pedido = new PasskeyRespostaRequest { Id = desafio.Id, Resposta = resposta };
        Confere(HttpStatusCode.OK, await outro.GravarAsync("/api/acesso/passkey/entrar", pedido));
        using var copia = _api.NovoAparelho();
        Confere(HttpStatusCode.Unauthorized, await copia.GravarAsync("/api/acesso/passkey/entrar", pedido));
    }

    [Fact]
    public async Task Nao_remove_passkey_de_outra_usuaria()
    {
        await EntrarComSenhaDefinitivaAsync();
        int idAlheio;
        using (var escopo = _api.Services.CreateScope())
        {
            var db = escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>();
            var outra = new Usuaria { Usuario = "outra.pessoa", SenhaHash = "x", Selo = "x" };
            outra.Passkeys.Add(new Passkey { Nome = "dela", IdDaCredencial = [1, 2, 3], ChavePublica = [4, 5, 6] });
            db.Usuarias.Add(outra);
            await db.SaveChangesAsync();
            idAlheio = outra.Passkeys[0].Id;
        }

        Confere(HttpStatusCode.NotFound, await _http.ApagarAsync($"/api/acesso/passkeys/{idAlheio}"));
        Assert.Empty((await _http.GetFromJsonAsync<List<PasskeyResponse>>("/api/acesso/passkeys"))!);
        using var verificacao = _api.Services.CreateScope();
        Assert.True(await verificacao.ServiceProvider.GetRequiredService<FinanceiroDbContext>().Passkeys.AnyAsync(p => p.Id == idAlheio));
    }

    [Fact]
    public async Task Sem_configuracao_as_passkeys_respondem_503_e_a_senha_continua()
    {
        using var api = _api.WithWebHostBuilder(b => b.UseSetting("Passkeys:RpId", ""));
        using var http = api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        Confere(HttpStatusCode.ServiceUnavailable, await http.GravarAsync("/api/acesso/passkey/entrar/opcoes"));
        Confere(HttpStatusCode.OK, await http.EntrarAsync(ApiFactory.SenhaInicial));
    }
}

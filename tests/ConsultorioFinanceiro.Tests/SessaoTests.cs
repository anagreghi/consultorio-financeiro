using System.Net;
using System.Net.Http.Json;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Tests;

/// <summary>Prazos da sessão, reautenticação, "encerrar todas as sessões" e bloqueio por conta.</summary>
public sealed class SessaoTests : IDisposable
{
    private const string Eu = "/api/acesso/eu";

    private readonly ApiFactory _api = new();
    private readonly HttpClient _http;

    public SessaoTests() => _http = _api.NovoAparelho();

    public void Dispose() => _api.Dispose();

    private static void Confere(HttpStatusCode esperado, HttpResponseMessage resposta) => Assert.Equal(esperado, resposta.StatusCode);

    private async Task EntrarComSenhaDefinitivaAsync(HttpClient? http = null)
    {
        http ??= _http;
        if ((await http.EntrarAsync(ApiFactory.SenhaInicial)).IsSuccessStatusCode)
            Confere(HttpStatusCode.OK, await http.TrocarSenhaAsync(ApiFactory.SenhaInicial, ApiFactory.SenhaDefinitiva));
        else
            Confere(HttpStatusCode.OK, await http.EntrarAsync(ApiFactory.SenhaDefinitiva));
    }

    private static async Task<string> DetalheAsync(HttpResponseMessage resposta) =>
        (await resposta.Content.ReadFromJsonAsync<Problema>())!.Detail;

    private sealed record Problema(string Detail, string? Type);

    // ---- prazos ----

    [Fact]
    public async Task Acesso_termina_12_horas_depois_da_entrada_mesmo_em_uso()
    {
        await EntrarComSenhaDefinitivaAsync();
        var decorrido = TimeSpan.Zero;
        while (decorrido + TimeSpan.FromMinutes(14) < ConfiguracaoDeAcesso.DuracaoMaxima)
        {
            _api.Relogio.Advance(TimeSpan.FromMinutes(14));
            decorrido += TimeSpan.FromMinutes(14);
            Confere(HttpStatusCode.OK, await _http.GetAsync(Eu));
        }
        _api.Relogio.Advance(ConfiguracaoDeAcesso.DuracaoMaxima - decorrido + TimeSpan.FromMinutes(1));
        Confere(HttpStatusCode.Unauthorized, await _http.GetAsync(Eu));
    }

    [Fact]
    public async Task Reautenticar_nao_estende_o_prazo_de_12_horas()
    {
        await EntrarComSenhaDefinitivaAsync();
        for (var i = 0; i < 60; i++) // 60 x 12 min = 12 horas
        {
            _api.Relogio.Advance(TimeSpan.FromMinutes(12));
            var resposta = await _http.ReautenticarAsync(ApiFactory.SenhaDefinitiva);
            if (i < 59)
                Confere(HttpStatusCode.NoContent, resposta);
        }
        _api.Relogio.Advance(TimeSpan.FromMinutes(1));
        Confere(HttpStatusCode.Unauthorized, await _http.GetAsync(Eu));
    }

    // ---- reautenticação ----

    [Fact]
    public async Task Trocar_senha_exige_autenticacao_dos_ultimos_10_minutos()
    {
        await EntrarComSenhaDefinitivaAsync();
        _api.Relogio.Advance(ConfiguracaoDeAcesso.JanelaDeReautenticacao + TimeSpan.FromMinutes(1));
        Confere(HttpStatusCode.OK, await _http.GetAsync(Eu)); // continua dentro

        var recusada = await _http.TrocarSenhaAsync(ApiFactory.SenhaDefinitiva, "uma terceira senha bem comprida");
        Confere(HttpStatusCode.Forbidden, recusada);
        Assert.Equal(TiposDeProblema.ReautenticacaoNecessaria, (await recusada.Content.ReadFromJsonAsync<Problema>())!.Type);

        Confere(HttpStatusCode.BadRequest, await _http.ReautenticarAsync("senha-errada-qualquer"));
        Confere(HttpStatusCode.Forbidden, await _http.TrocarSenhaAsync(ApiFactory.SenhaDefinitiva, "uma terceira senha bem comprida"));

        Confere(HttpStatusCode.NoContent, await _http.ReautenticarAsync(ApiFactory.SenhaDefinitiva));
        Confere(HttpStatusCode.OK, await _http.TrocarSenhaAsync(ApiFactory.SenhaDefinitiva, "uma terceira senha bem comprida"));
    }

    // ---- encerrar todas as sessões ----

    [Fact]
    public async Task Encerrar_todas_as_sessoes_invalida_os_cookies_antigos_em_todo_aparelho()
    {
        await EntrarComSenhaDefinitivaAsync();
        using var celular = _api.NovoAparelho();
        var entrada = await celular.EntrarAsync(ApiFactory.SenhaDefinitiva);
        var cookieAntigo = entrada.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(ConfiguracaoDeAcesso.CookieDeAcesso + "=")).Split(';')[0];

        Confere(HttpStatusCode.NoContent, await _http.GravarAsync("/api/acesso/sair-de-todos"));

        Confere(HttpStatusCode.Unauthorized, await _http.GetAsync(Eu));
        Confere(HttpStatusCode.Unauthorized, await celular.GetAsync(Eu));
        using var copiado = _api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var pedido = new HttpRequestMessage(HttpMethod.Get, Eu);
        pedido.Headers.Add("Cookie", cookieAntigo);
        Confere(HttpStatusCode.Unauthorized, await copiado.SendAsync(pedido));

        // a senha continua a mesma: é só entrar de novo
        Confere(HttpStatusCode.OK, await _http.EntrarAsync(ApiFactory.SenhaDefinitiva));
        Confere(HttpStatusCode.OK, await _http.GetAsync(Eu));
    }

    [Fact]
    public async Task Sair_apaga_o_cookie_neste_aparelho()
    {
        await EntrarComSenhaDefinitivaAsync();
        var saida = await _http.GravarAsync("/api/acesso/sair");
        Confere(HttpStatusCode.NoContent, saida);
        Assert.Contains(saida.Headers.GetValues("Set-Cookie"), c => c.StartsWith(ConfiguracaoDeAcesso.CookieDeAcesso + "=;"));
    }

    // ---- bloqueio por conta ----

    [Fact]
    public async Task Dez_senhas_erradas_bloqueiam_a_conta_por_15_minutos_mesmo_com_a_senha_certa()
    {
        for (var i = 1; i < ServicoDeAcesso.FalhasParaBloquear; i++)
            Assert.Equal("Usuário ou senha incorretos.", await DetalheAsync(await _http.EntrarAsync($"senha-errada-numero-{i}")));
        var bloqueio = await _http.EntrarAsync("mais-uma-senha-errada");
        Confere(HttpStatusCode.Unauthorized, bloqueio);
        Assert.Contains("bloqueada por 15 minutos", await DetalheAsync(bloqueio));

        // de outro "IP" e com a senha certa: continua bloqueada
        using var outro = _api.NovoAparelho();
        var certa = await outro.EntrarAsync(ApiFactory.SenhaInicial);
        Confere(HttpStatusCode.Unauthorized, certa);
        Assert.Contains("bloqueada", await DetalheAsync(certa));

        _api.Relogio.Advance(ServicoDeAcesso.TempoDeBloqueio + TimeSpan.FromSeconds(1));
        Confere(HttpStatusCode.OK, await outro.EntrarAsync(ApiFactory.SenhaInicial));
    }

    [Fact]
    public async Task Usuario_inexistente_recebe_as_mesmas_respostas_inclusive_o_bloqueio()
    {
        async Task<List<(HttpStatusCode, string)>> TentarAsync(string usuario)
        {
            var respostas = new List<(HttpStatusCode, string)>();
            for (var i = 0; i <= ServicoDeAcesso.FalhasParaBloquear; i++)
            {
                var r = await _http.EntrarAsync($"senha-errada-numero-{i}", usuario);
                respostas.Add((r.StatusCode, await DetalheAsync(r)));
            }
            return respostas;
        }

        var existente = await TentarAsync(ApiFactory.Usuario);
        var inexistente = await TentarAsync("ninguem.com.esse.nome");
        Assert.Equal(existente, inexistente);
        Assert.Contains("bloqueada", existente[^1].Item2);
    }

    [Fact]
    public async Task Bloqueio_da_senha_nao_impede_entrar_com_passkey()
    {
        await EntrarComSenhaDefinitivaAsync();
        using var autenticador = new AutenticadorDeSoftware();
        var desafio = (await (await _http.GravarAsync("/api/acesso/passkeys/opcoes")).Content.ReadFromJsonAsync<PasskeyOpcoesResponse>())!;
        Confere(HttpStatusCode.Created, await _http.GravarAsync("/api/acesso/passkeys",
            new PasskeyCadastrarRequest { Id = desafio.Id, Nome = "notebook", Resposta = autenticador.Criar(desafio.Opcoes) }));

        using var atacante = _api.NovoAparelho();
        for (var i = 0; i < ServicoDeAcesso.FalhasParaBloquear; i++)
            await atacante.EntrarAsync($"chute-{i}-de-senha-longa");
        Confere(HttpStatusCode.Unauthorized, await atacante.EntrarAsync(ApiFactory.SenhaDefinitiva));

        using var dona = _api.NovoAparelho();
        desafio = (await (await dona.GravarAsync("/api/acesso/passkey/entrar/opcoes")).Content.ReadFromJsonAsync<PasskeyOpcoesResponse>())!;
        Confere(HttpStatusCode.OK, await dona.GravarAsync("/api/acesso/passkey/entrar",
            new PasskeyRespostaRequest { Id = desafio.Id, Resposta = autenticador.Usar(desafio.Opcoes) }));
    }
}

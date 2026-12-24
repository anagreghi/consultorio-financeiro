using System.Net;
using System.Net.Http.Json;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConsultorioFinanceiro.Tests;

public sealed class AcessoTests : IDisposable
{
    private const string Eu = "/api/acesso/eu";
    private const string RotaQualquer = "/api/rota-que-nao-existe";

    private readonly ApiFactory _api = new();
    private readonly HttpClient _http;

    public AcessoTests() => _http = _api.NovoAparelho();

    public void Dispose() => _api.Dispose();

    private static void Confere(HttpStatusCode esperado, HttpResponseMessage resposta) => Assert.Equal(esperado, resposta.StatusCode);

    private async Task EntrarComSenhaDefinitivaAsync()
    {
        Confere(HttpStatusCode.OK, await _http.EntrarAsync(ApiFactory.SenhaInicial));
        Confere(HttpStatusCode.OK, await _http.TrocarSenhaAsync(ApiFactory.SenhaInicial, ApiFactory.SenhaDefinitiva));
    }

    [Fact]
    public async Task Sem_login_toda_rota_da_api_responde_401()
    {
        Confere(HttpStatusCode.Unauthorized, await _http.GetAsync(Eu));
        Confere(HttpStatusCode.Unauthorized, await _http.GetAsync(RotaQualquer));
        Confere(HttpStatusCode.Unauthorized, await _http.PostAsync("/api/acesso/sair", null));
        Confere(HttpStatusCode.Unauthorized, await _http.PostAsJsonAsync("/api/acesso/senha", new { senhaAtual = "x", novaSenha = "y" }));
    }

    [Fact]
    public async Task Rota_inexistente_da_api_responde_404_e_nao_a_pagina_do_site()
    {
        await EntrarComSenhaDefinitivaAsync();
        var resposta = await _http.GetAsync(RotaQualquer);
        Confere(HttpStatusCode.NotFound, resposta);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Health_e_publico() => Confere(HttpStatusCode.OK, await _http.GetAsync("/health"));

    [Fact]
    public async Task Documentacao_da_api_nao_existe_fora_do_desenvolvimento()
    {
        foreach (var rota in new[] { "/openapi/v1.json", "/docs" })
        {
            var resposta = await _http.GetAsync(rota);
            Assert.DoesNotContain("api/acesso", await resposta.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Entra_sem_diferenciar_maiusculas_no_usuario()
    {
        var resposta = await _http.EntrarAsync(ApiFactory.SenhaInicial, " Psicologa.TESTE ");
        Assert.Equal(new AcessoResponse(ApiFactory.Usuario, true), await resposta.Content.ReadFromJsonAsync<AcessoResponse>());
        Confere(HttpStatusCode.OK, await _http.GetAsync(Eu));
    }

    [Theory]
    [InlineData(ApiFactory.Usuario, "senha-errada")]
    [InlineData("outra.pessoa", ApiFactory.SenhaInicial)]
    public async Task Usuario_ou_senha_errados_sao_recusados(string usuario, string senha)
    {
        Confere(HttpStatusCode.Unauthorized, await _http.EntrarAsync(senha, usuario));
        Confere(HttpStatusCode.Unauthorized, await _http.GetAsync(Eu));
    }

    [Fact]
    public async Task Campos_vazios_respondem_400_com_o_erro_em_portugues()
    {
        var resposta = await _http.GravarAsync("/api/acesso/entrar", new EntrarRequest());
        Confere(HttpStatusCode.BadRequest, resposta);
        Assert.Contains("Informe a senha.", await resposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sexta_tentativa_no_mesmo_minuto_e_bloqueada()
    {
        using var api = _api.WithWebHostBuilder(b => b.UseSetting("Acesso:TentativasPorMinuto", "5"));
        using var http = api.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        for (var i = 0; i < 5; i++)
            Confere(HttpStatusCode.Unauthorized, await http.EntrarAsync("senha-errada"));
        Confere(HttpStatusCode.TooManyRequests, await http.EntrarAsync(ApiFactory.SenhaInicial));
    }

    [Fact]
    public async Task Com_a_senha_inicial_so_a_troca_de_senha_e_permitida()
    {
        await _http.EntrarAsync(ApiFactory.SenhaInicial);
        Confere(HttpStatusCode.OK, await _http.GetAsync(Eu));
        Confere(HttpStatusCode.Forbidden, await _http.GetAsync(RotaQualquer));

        Confere(HttpStatusCode.OK, await _http.TrocarSenhaAsync(ApiFactory.SenhaInicial, ApiFactory.SenhaDefinitiva));
        Assert.False((await _http.GetFromJsonAsync<AcessoResponse>(Eu))!.DeveTrocarSenha);
        Confere(HttpStatusCode.NotFound, await _http.GetAsync(RotaQualquer)); // passou da autorização
    }

    [Fact]
    public async Task Trocar_a_senha_encerra_os_outros_acessos_e_invalida_a_antiga()
    {
        using var celular = _api.NovoAparelho();
        await celular.EntrarAsync(ApiFactory.SenhaInicial);
        Confere(HttpStatusCode.OK, await celular.GetAsync(Eu));

        await EntrarComSenhaDefinitivaAsync();

        Confere(HttpStatusCode.OK, await _http.GetAsync(Eu)); // quem trocou continua dentro
        Confere(HttpStatusCode.Unauthorized, await celular.GetAsync(Eu));
        Confere(HttpStatusCode.Unauthorized, await celular.EntrarAsync(ApiFactory.SenhaInicial));
        Confere(HttpStatusCode.OK, await celular.EntrarAsync(ApiFactory.SenhaDefinitiva));
    }

    [Theory]
    [InlineData("senha-errada", ApiFactory.SenhaDefinitiva)]
    [InlineData(ApiFactory.SenhaInicial, "curta")]
    [InlineData(ApiFactory.SenhaInicial, ApiFactory.SenhaInicial)]
    public async Task Troca_de_senha_invalida_nao_muda_nada(string atual, string nova)
    {
        await _http.EntrarAsync(ApiFactory.SenhaInicial);
        Confere(HttpStatusCode.BadRequest, await _http.TrocarSenhaAsync(atual, nova));
        Confere(HttpStatusCode.OK, await _http.EntrarAsync(ApiFactory.SenhaInicial));
    }

    [Fact]
    public async Task Sair_encerra_o_acesso()
    {
        await EntrarComSenhaDefinitivaAsync();
        Confere(HttpStatusCode.NoContent, await _http.GravarAsync("/api/acesso/sair"));
        Confere(HttpStatusCode.Unauthorized, await _http.GetAsync(Eu));
    }

    [Fact]
    public async Task Acesso_vence_com_15_minutos_sem_uso_e_o_uso_renova_o_prazo()
    {
        await EntrarComSenhaDefinitivaAsync();
        foreach (var minutos in new[] { 5, 14, 14 })
        {
            _api.Relogio.Advance(TimeSpan.FromMinutes(minutos));
            Confere(HttpStatusCode.OK, await _http.GetAsync(Eu));
        }
        _api.Relogio.Advance(ConfiguracaoDeAcesso.TempoOcioso + TimeSpan.FromMinutes(1));
        Confere(HttpStatusCode.Unauthorized, await _http.GetAsync(Eu));
    }

    [Fact]
    public async Task Gravar_sem_o_token_antifalsificacao_e_recusado()
    {
        var semToken = await _http.PostAsJsonAsync("/api/acesso/entrar",
            new EntrarRequest { Usuario = ApiFactory.Usuario, Senha = ApiFactory.SenhaInicial });
        Confere(HttpStatusCode.BadRequest, semToken);
        Confere(HttpStatusCode.Unauthorized, await _http.GetAsync(Eu));

        await EntrarComSenhaDefinitivaAsync();
        Confere(HttpStatusCode.BadRequest, await _http.PostAsync("/api/acesso/sair", null));
        Confere(HttpStatusCode.OK, await _http.GetAsync(Eu));
    }

    [Fact]
    public async Task Cookies_sao_protegidos_e_respostas_nao_ficam_em_cache()
    {
        var token = await _http.GetAsync("/api/acesso/token");
        var resposta = await _http.EntrarAsync(ApiFactory.SenhaInicial);
        var cookies = token.Headers.GetValues("Set-Cookie").Concat(resposta.Headers.GetValues("Set-Cookie")).ToList();
        foreach (var nome in new[] { ConfiguracaoDeAcesso.CookieDeAcesso, ConfiguracaoDeAcesso.CookieCsrf })
        {
            // __Host-: o navegador só aceita com Secure, Path=/ e sem Domain
            Assert.StartsWith("__Host-", nome);
            var cookie = cookies.First(c => c.StartsWith(nome + "=")).ToLowerInvariant();
            foreach (var atributo in new[] { "httponly", "secure", "samesite=strict", "path=/" })
                Assert.Contains(atributo, cookie);
            Assert.DoesNotContain("domain=", cookie);
        }
        Assert.DoesNotContain(cookies, c => c.StartsWith("consultorio-"));

        foreach (var r in new[] { resposta, await _http.GetAsync(Eu), await _http.GetAsync(RotaQualquer) })
            Assert.Equal("no-store", r.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Sem_https_a_api_recusa_o_pedido()
    {
        using var http = _api.CreateClient(new() { BaseAddress = new Uri("http://localhost") });
        Confere(HttpStatusCode.BadRequest, await http.GetAsync("/api/acesso/token"));
    }

    [Fact]
    public async Task Login_continua_valido_depois_de_reiniciar_e_a_senha_inicial_nao_volta()
    {
        await EntrarComSenhaDefinitivaAsync();
        var entrada = await _http.EntrarAsync(ApiFactory.SenhaDefinitiva);
        var cookie = entrada.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(ConfiguracaoDeAcesso.CookieDeAcesso + "=")).Split(';')[0];

        using var reiniciada = new ApiFactory(_api.Pasta);
        using var http = reiniciada.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var pedido = new HttpRequestMessage(HttpMethod.Get, Eu);
        pedido.Headers.Add("Cookie", cookie);
        Confere(HttpStatusCode.OK, await http.SendAsync(pedido));

        using var outro = reiniciada.NovoAparelho();
        Confere(HttpStatusCode.Unauthorized, await outro.EntrarAsync(ApiFactory.SenhaInicial));
    }

    [Fact]
    public async Task Senha_fica_no_banco_so_como_hash()
    {
        using var escopo = _api.Services.CreateScope();
        var usuaria = await escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>().Usuarias.SingleAsync();
        Assert.DoesNotContain(ApiFactory.SenhaInicial, usuaria.SenhaHash);
        Assert.True(usuaria.SenhaHash.Length > 50);
    }

    [Fact]
    public async Task Redefinir_senha_gera_uma_provisoria_e_encerra_os_acessos()
    {
        await EntrarComSenhaDefinitivaAsync();

        var saida = new StringWriter();
        Assert.Equal(0, await ComandoRedefinirSenha.ExecutarAsync(_api.Services, saida));
        const string rotulo = "Senha provisória: ";
        var provisoria = saida.ToString().Split('\n').Single(l => l.StartsWith(rotulo))[rotulo.Length..].Trim();

        Confere(HttpStatusCode.Unauthorized, await _http.GetAsync(Eu));
        Confere(HttpStatusCode.Unauthorized, await _http.EntrarAsync(ApiFactory.SenhaDefinitiva));
        var acesso = await (await _http.EntrarAsync(provisoria)).Content.ReadFromJsonAsync<AcessoResponse>();
        Assert.True(acesso!.DeveTrocarSenha);
    }
}

using System.Net;
using System.Security.Cryptography;
using System.Text;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConsultorioFinanceiro.Tests;

public sealed class SenhaTests : IDisposable
{
    private readonly ApiFactory _api = new();
    private readonly HttpClient _http;

    public SenhaTests() => _http = _api.NovoAparelho();

    public void Dispose() => _api.Dispose();

    private static void Confere(HttpStatusCode esperado, HttpResponseMessage resposta) => Assert.Equal(esperado, resposta.StatusCode);

    private async Task<Usuaria> UsuariaAsync()
    {
        using var escopo = _api.Services.CreateScope();
        return await escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>().Usuarias.AsNoTracking().SingleAsync();
    }

    [Theory]
    [InlineData(14, HttpStatusCode.BadRequest)]
    [InlineData(15, HttpStatusCode.OK)]
    [InlineData(128, HttpStatusCode.OK)]
    [InlineData(129, HttpStatusCode.BadRequest)]
    public async Task Nova_senha_tem_de_15_a_128_caracteres(int tamanho, HttpStatusCode esperado)
    {
        await _http.EntrarAsync(ApiFactory.SenhaInicial);
        Confere(esperado, await _http.TrocarSenhaAsync(ApiFactory.SenhaInicial, new string('a', tamanho)));
    }

    [Fact]
    public async Task Sem_regras_de_composicao_so_letras_minusculas_servem()
    {
        await _http.EntrarAsync(ApiFactory.SenhaInicial);
        Confere(HttpStatusCode.OK, await _http.TrocarSenhaAsync(ApiFactory.SenhaInicial, "cavalo bateria grampo correto"));
    }

    [Fact]
    public async Task Senha_vazada_e_recusada_com_explicacao_e_a_antiga_continua()
    {
        await _http.EntrarAsync(ApiFactory.SenhaInicial);
        var resposta = await _http.TrocarSenhaAsync(ApiFactory.SenhaInicial, VazadasDeTeste.SenhaVazada);
        Confere(HttpStatusCode.BadRequest, resposta);
        Assert.Contains("vazamentos", await resposta.Content.ReadAsStringAsync());
        Assert.Contains(VazadasDeTeste.SenhaVazada, _api.Vazadas.Consultadas);
        Assert.True((await UsuariaAsync()).DeveTrocarSenha);
    }

    [Fact]
    public async Task Senha_fica_em_argon2id_com_os_parametros_da_owasp()
    {
        var hash = (await UsuariaAsync()).SenhaHash;
        Assert.StartsWith($"$argon2id$v=19$m={HashDeSenha.MemoriaKiB},t={HashDeSenha.Passagens},p=1$", hash);
        Assert.True(HashDeSenha.MemoriaKiB >= 19_456 && HashDeSenha.Passagens >= 2);
        Assert.DoesNotContain(ApiFactory.SenhaInicial, hash);
    }

    [Fact]
    public async Task Hash_antigo_em_pbkdf2_e_refeito_em_argon2id_no_login()
    {
        using (var escopo = _api.Services.CreateScope())
        {
            var db = escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>();
            var usuaria = await db.Usuarias.SingleAsync();
            usuaria.SenhaHash = new PasswordHasher<Usuaria>().HashPassword(usuaria, ApiFactory.SenhaInicial);
            await db.SaveChangesAsync();
        }
        Assert.StartsWith("AQAAAA", (await UsuariaAsync()).SenhaHash); // formato V3 do ASP.NET

        Confere(HttpStatusCode.OK, await _http.EntrarAsync(ApiFactory.SenhaInicial));
        Assert.StartsWith("$argon2id$", (await UsuariaAsync()).SenhaHash);
        using var outro = _api.NovoAparelho();
        Confere(HttpStatusCode.OK, await outro.EntrarAsync(ApiFactory.SenhaInicial));
    }

    [Fact]
    public void Hash_adulterado_nao_e_aceito_nem_pede_memoria_absurda()
    {
        var hasher = new HashDeSenha();
        var hash = hasher.HashPassword(null!, "uma senha longa de teste");
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(null!, hash, "uma senha longa de teste"));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(null!, hash, "uma senha longa de testE"));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(null!, hash.Replace("m=19456", "m=4000000"), "uma senha longa de teste"));

        // parâmetros mais fracos que os atuais (t=1): aceita e pede para refazer
        var sal = RandomNumberGenerator.GetBytes(16);
        var fraco = NSec.Cryptography.PasswordBasedKeyDerivationAlgorithm.Argon2id(new NSec.Cryptography.Argon2Parameters
            { DegreeOfParallelism = 1, MemorySize = HashDeSenha.MemoriaKiB, NumberOfPasses = 1 })
            .DeriveBytes(Encoding.UTF8.GetBytes("uma senha longa de teste"), sal, 32);
        var antigo = $"$argon2id$v=19$m={HashDeSenha.MemoriaKiB},t=1,p=1${Convert.ToBase64String(sal).TrimEnd('=')}${Convert.ToBase64String(fraco).TrimEnd('=')}";
        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, hasher.VerifyHashedPassword(null!, antigo, "uma senha longa de teste"));
    }

    [Fact]
    public void Senha_inicial_curta_impede_o_sistema_de_subir()
    {
        using var api = new ApiFactory();
        using var curta = api.WithWebHostBuilder(b => b.UseSetting("Acesso:SenhaInicial", "so-14-caracter"));
        var erro = Assert.ThrowsAny<Exception>(() => curta.CreateClient());
        Assert.Contains("15", erro.ToString());
    }

    // ---- consulta ao Have I Been Pwned (sem internet: o HTTP é simulado) ----

    private sealed class HttpSimulado(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Pedidos { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage pedido, CancellationToken ct)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(responder(pedido));
        }
    }

    private static (string Prefixo, string Resto) Sha1(string senha)
    {
        var hex = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(senha)));
        return (hex[..5], hex[5..]);
    }

    private static VerificadorHaveIBeenPwned Verificador(HttpMessageHandler http) =>
        new(new HttpClient(http) { BaseAddress = VerificadorHaveIBeenPwned.Endereco }, NullLogger<VerificadorHaveIBeenPwned>.Instance);

    [Fact]
    public async Task Consulta_de_vazadas_envia_so_5_caracteres_do_hash_e_pede_enchimento()
    {
        const string senha = "uma senha qualquer bem longa";
        var (prefixo, resto) = Sha1(senha);
        var http = new HttpSimulado(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent($"0018A45C4D1DEF81644B54AB7F969B88D65:3\r\n{resto}:12\r\n"),
        });

        Assert.True(await Verificador(http).EstaVazadaAsync(senha, default));
        var pedido = Assert.Single(http.Pedidos);
        Assert.Equal($"https://api.pwnedpasswords.com/range/{prefixo}", pedido.RequestUri!.ToString());
        Assert.Equal("true", pedido.Headers.GetValues("Add-Padding").Single());
    }

    [Fact]
    public async Task Linhas_de_enchimento_com_contagem_zero_nao_contam_como_vazada()
    {
        const string senha = "outra senha qualquer bem longa";
        var (_, resto) = Sha1(senha);
        var http = new HttpSimulado(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{resto}:0\r\n") });
        Assert.False(await Verificador(http).EstaVazadaAsync(senha, default));
    }

    [Fact]
    public async Task Se_a_consulta_falhar_a_senha_e_aceita()
    {
        var foraDoAr = new HttpSimulado(_ => throw new HttpRequestException("sem rede"));
        Assert.False(await Verificador(foraDoAr).EstaVazadaAsync("uma senha qualquer bem longa", default));

        var erro = new HttpSimulado(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        Assert.False(await Verificador(erro).EstaVazadaAsync("uma senha qualquer bem longa", default));
    }
}

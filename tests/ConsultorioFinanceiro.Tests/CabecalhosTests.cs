using System.Net;
using System.Text.RegularExpressions;

namespace ConsultorioFinanceiro.Tests;

public sealed partial class CabecalhosTests : IDisposable
{
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    // HSTS não é enviado para "localhost"; um nome de verdade mostra o cabeçalho
    private HttpClient Cliente() => _api.CreateClient(new() { BaseAddress = new Uri("https://consultorio.exemplo") });

    [Theory]
    [InlineData("/")]
    [InlineData("/conta")]
    [InlineData("/api/acesso/token")]
    [InlineData("/_framework/blazor.webassembly.js")]
    [InlineData("/js/passkeys.js")]
    public async Task Toda_resposta_tem_os_cabecalhos_de_seguranca(string rota)
    {
        var resposta = await Cliente().GetAsync(rota);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);

        var csp = Assert.Single(resposta.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("script-src 'self' 'wasm-unsafe-eval';", csp);
        Assert.Contains("style-src 'self';", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.Contains("base-uri 'self'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("upgrade-insecure-requests", csp);
        Assert.DoesNotContain("unsafe-inline", csp);
        Assert.DoesNotContain("'unsafe-eval'", csp);
        Assert.DoesNotContain("*", csp);

        Assert.Equal("nosniff", resposta.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", resposta.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", resposta.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("same-origin", resposta.Headers.GetValues("Cross-Origin-Opener-Policy").Single());
        var permissoes = resposta.Headers.GetValues("Permissions-Policy").Single();
        Assert.Contains("camera=()", permissoes);
        Assert.Contains("publickey-credentials-get=(self)", permissoes);
        var hsts = resposta.Headers.GetValues("Strict-Transport-Security").Single();
        Assert.Contains("max-age=31536000", hsts);
    }

    [Fact]
    public async Task Pagina_do_site_nao_tem_script_inline_nem_estilo_inline()
    {
        var html = await Cliente().GetStringAsync("/");
        foreach (Match script in Script().Matches(html))
            Assert.Contains("src=", script.Value);
        Assert.DoesNotContain(" style=", html);
        Assert.DoesNotContain("importmap", html);
        Assert.DoesNotContain("onclick=", html);
    }

    [Fact]
    public void Componentes_nao_usam_atributo_style_que_a_csp_bloquearia()
    {
        var web = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "ConsultorioFinanceiro.Web"));
        var arquivos = Directory.EnumerateFiles(web, "*.razor", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(web, "wwwroot"), "*.html", SearchOption.AllDirectories))
            .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .ToList();
        Assert.NotEmpty(arquivos);
        foreach (var arquivo in arquivos)
        {
            var texto = File.ReadAllText(arquivo);
            Assert.False(texto.Contains(" style=", StringComparison.OrdinalIgnoreCase), $"style inline em {arquivo}");
            Assert.False(Regex.IsMatch(texto, @"<script(?![^>]*\bsrc=)[^>]*>", RegexOptions.IgnoreCase), $"script inline em {arquivo}");
        }
    }

    [Fact]
    public async Task Graficos_do_painel_funcionam_com_a_csp_estrita()
    {
        // a largura das colunas vem de classes do CSS, não de atributo style (que a CSP bloquearia)
        var css = await Cliente().GetStringAsync("/css/app.css");
        for (var n = 1; n <= 12; n++)
            Assert.Contains($".colunas-{n} {{ --colunas: {n}; }}", css);
        // nada de outro endereço: style-src, font-src e img-src só aceitam o próprio site
        Assert.DoesNotContain("@import", css);
        Assert.DoesNotMatch(@"url\(\s*['""]?(https?:)?//", css);
    }

    [Fact]
    public async Task Cors_fechado_outro_site_nao_recebe_permissao()
    {
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/acesso/entrar");
        preflight.Headers.Add("Origin", "https://site-malicioso.exemplo");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        var resposta = await Cliente().SendAsync(preflight);
        Assert.False(resposta.Headers.Contains("Access-Control-Allow-Origin"));

        using var leitura = new HttpRequestMessage(HttpMethod.Get, "/api/acesso/token");
        leitura.Headers.Add("Origin", "https://site-malicioso.exemplo");
        Assert.False((await Cliente().SendAsync(leitura)).Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Erro_interno_nao_mostra_detalhe()
    {
        var resposta = await Cliente().GetAsync("/api/acesso/eu");
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Exception", corpo);
        Assert.DoesNotContain("at ConsultorioFinanceiro", corpo);
    }

    [GeneratedRegex("<script[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Script();
}

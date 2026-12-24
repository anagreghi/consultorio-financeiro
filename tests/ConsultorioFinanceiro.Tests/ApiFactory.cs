using System.Net.Http.Json;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ConsultorioFinanceiro.Tests;

/// <summary>Sobe a API em memória com pasta de dados própria e relógio controlado. Só dados fictícios.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string Usuario = "psicologa.teste";
    public const string SenhaInicial = "senha-inicial-de-teste";
    public const string SenhaDefinitiva = "senha-definitiva-de-teste";

    // no futuro, para que o cliente HTTP (que usa o relógio real) não descarte o cookie como vencido
    public static readonly DateTimeOffset Inicio = new(2040, 1, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly bool _apagarAoFim;

    public ApiFactory() : this(null) { }

    /// <param name="pasta">Pasta de outra instância, para simular um reinício. Quem a criou é quem a apaga.</param>
    public ApiFactory(string? pasta)
    {
        _apagarAoFim = pasta is null;
        Pasta = pasta ?? Path.Combine(Path.GetTempPath(), $"consultorio-teste-{Guid.NewGuid():N}");
    }

    public string Pasta { get; }
    public FakeTimeProvider Relogio { get; } = new(Inicio);

    /// <summary>Um aparelho: guarda os próprios cookies e acessa por HTTPS.</summary>
    public HttpClient NovoAparelho() => CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Dados:Pasta", Pasta);
        builder.UseSetting("Acesso:UsuarioInicial", Usuario);
        builder.UseSetting("Acesso:SenhaInicial", SenhaInicial);
        builder.UseSetting("Acesso:TentativasPorMinuto", "1000");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Relogio);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing || !_apagarAoFim)
            return;
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(Pasta))
            Directory.Delete(Pasta, recursive: true);
    }
}

internal static class Aparelho
{
    /// <summary>Grava como o site faz: busca o token antifalsificação e o envia no cabeçalho.</summary>
    public static async Task<HttpResponseMessage> EnviarAsync(this HttpClient http, HttpMethod metodo, string rota, object? corpo = null)
    {
        var token = await http.GetFromJsonAsync<TokenResponse>("/api/acesso/token");
        using var pedido = new HttpRequestMessage(metodo, rota) { Content = corpo is null ? null : JsonContent.Create(corpo) };
        pedido.Headers.Add(TokenResponse.Cabecalho, token!.Token);
        return await http.SendAsync(pedido);
    }

    public static Task<HttpResponseMessage> GravarAsync(this HttpClient http, string rota, object? corpo = null) =>
        http.EnviarAsync(HttpMethod.Post, rota, corpo);

    /// <summary>Entra e troca a senha provisória, para testar o resto do sistema.</summary>
    public static async Task<HttpClient> DentroAsync(this HttpClient http)
    {
        (await http.EntrarAsync(ApiFactory.SenhaInicial)).EnsureSuccessStatusCode();
        (await http.TrocarSenhaAsync(ApiFactory.SenhaInicial, ApiFactory.SenhaDefinitiva)).EnsureSuccessStatusCode();
        return http;
    }

    public static Task<HttpResponseMessage> EntrarAsync(this HttpClient http, string senha, string usuario = ApiFactory.Usuario) =>
        http.GravarAsync("/api/acesso/entrar", new EntrarRequest { Usuario = usuario, Senha = senha });

    public static Task<HttpResponseMessage> TrocarSenhaAsync(this HttpClient http, string atual, string nova) =>
        http.GravarAsync("/api/acesso/senha", new TrocarSenhaRequest { SenhaAtual = atual, NovaSenha = nova });
}

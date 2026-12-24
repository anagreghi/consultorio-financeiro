using System.Threading.RateLimiting;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Endpoints;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

var pasta = new PastaDeDados(Path.Combine(builder.Environment.ContentRootPath,
    builder.Configuration["Dados:Pasta"] is { Length: > 0 } configurada ? configurada : "dados"));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Calendario>();
builder.Services.AddDbContext<FinanceiroDbContext>(o => o.UseSqlite(pasta.ConexaoDoBanco));

// as chaves que protegem o cookie ficam no disco persistente: reiniciar não derruba o login
builder.Services.AddDataProtection()
    .SetApplicationName("consultorio-financeiro")
    .PersistKeysToFileSystem(new DirectoryInfo(pasta.Chaves));
builder.AdicionarAcesso();

builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks().AddDbContextCheck<FinanceiroDbContext>();

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // dificulta adivinhar a senha
    o.AddPolicy(AcessoEndpoints.LimiteSenha, ctx => RateLimitPartition.GetFixedWindowLimiter(
        IpDoVisitante(ctx),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("Acesso:TentativasPorMinuto", 5),
            Window = TimeSpan.FromMinutes(1),
        }));

    // atrás de um proxy todos chegam com o IP dele; Proxy:HeaderIp diz em que header vem o IP do visitante.
    // Só configure um header que o próprio proxy sobrescreva, senão o visitante pode forjá-lo.
    string IpDoVisitante(HttpContext ctx) =>
        builder.Configuration["Proxy:HeaderIp"] is { Length: > 0 } header && ctx.Request.Headers[header].FirstOrDefault() is { Length: > 0 } ip
            ? ip
            : ctx.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
});

var app = builder.Build();

await using (var escopo = app.Services.CreateAsyncScope())
{
    await escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>().Database.MigrateAsync();
}

if (args.Contains(ComandoRedefinirSenha.Nome))
    return await ComandoRedefinirSenha.ExecutarAsync(app.Services, Console.Out);

await using (var escopo = app.Services.CreateAsyncScope())
{
    var temUsuaria = await escopo.ServiceProvider.GetRequiredService<ServicoDeAcesso>()
        .CriarPrimeiraAsync(app.Configuration["Acesso:UsuarioInicial"], app.Configuration["Acesso:SenhaInicial"]);
    if (!temUsuaria)
        app.Logger.LogWarning("Nenhuma usuária cadastrada: defina Acesso__UsuarioInicial e Acesso__SenhaInicial para o primeiro acesso.");
}

// a hospedagem recebe o HTTPS e repassa HTTP; só confie no aviso dela quando houver mesmo um proxy na frente
if (app.Configuration.GetValue<bool>("Proxy:Ativo"))
{
    var opcoes = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedProto };
    opcoes.KnownIPNetworks.Clear();
    opcoes.KnownProxies.Clear();
    app.UseForwardedHeaders(opcoes);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
    app.UseHsts();

app.Use(async (ctx, proximo) =>
{
    var headers = ctx.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "no-referrer";

    if (ctx.Request.Path.StartsWithSegments("/api"))
    {
        // depois de tudo, porque o login por cookie também escreve este header
        ctx.Response.OnStarting(() =>
        {
            headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });
        if (!ctx.Request.IsHttps && !app.Environment.IsDevelopment())
        {
            await TypedResults.Problem("Acesse o sistema por HTTPS.", statusCode: StatusCodes.Status400BadRequest).ExecuteAsync(ctx);
            return;
        }
    }
    await proximo(ctx);
});

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UsarProtecaoCsrf();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference("/docs").AllowAnonymous();
}

app.MapHealthChecks("/health").AllowAnonymous();
app.MapAcesso();
app.MapPacientes();
app.MapValores();
app.MapSessoes();
app.MapCobrancas();
app.MapRecebimentos();
app.MapAvaliacoes();
app.MapPainel();
app.MapFallback("/api/{**rota}", () => TypedResults.Problem("Rota não encontrada.", statusCode: StatusCodes.Status404NotFound));

// o site: arquivos públicos, sem dados, porque a tela de entrada depende deles
app.MapStaticAssets().AllowAnonymous();
app.MapFallbackToFile("index.html", new StaticFileOptions
{
    // o navegador confere a cada acesso se há versão nova
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
}).AllowAnonymous();

await app.RunAsync();
return 0;

public partial class Program;

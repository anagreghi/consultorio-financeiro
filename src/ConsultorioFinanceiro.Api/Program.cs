using System.Threading.RateLimiting;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Endpoints;
using ConsultorioFinanceiro.Api.Planilhas;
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
builder.Services.AddScoped<Importador>();

builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks().AddDbContextCheck<FinanceiroDbContext>();

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // dificulta adivinhar a senha; além deste limite por IP, cada conta bloqueia sozinha depois de 10 erros
    o.AddPolicy(AcessoEndpoints.LimiteSenha, ctx => RateLimitPartition.GetFixedWindowLimiter(
        Visitante.Ip(ctx),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("Acesso:TentativasPorMinuto", 5),
            Window = TimeSpan.FromMinutes(1),
        }));
});

// HSTS: um ano; o navegador passa a recusar HTTP para este endereço
builder.Services.AddHsts(o => o.MaxAge = TimeSpan.FromDays(365));

var app = builder.Build();

await using (var escopo = app.Services.CreateAsyncScope())
{
    await escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>().Database.MigrateAsync();
}

if (args.Contains(ComandoRedefinirSenha.Nome))
    return await ComandoRedefinirSenha.ExecutarAsync(app.Services, Console.Out);
if (args.Contains(ComandoVerificarRegistro.Nome))
    return await ComandoVerificarRegistro.ExecutarAsync(app.Services, Console.Out);

await using (var escopo = app.Services.CreateAsyncScope())
{
    var temUsuaria = await escopo.ServiceProvider.GetRequiredService<ServicoDeAcesso>()
        .CriarPrimeiraAsync(app.Configuration["Acesso:UsuarioInicial"], app.Configuration["Acesso:SenhaInicial"]);
    if (!temUsuaria)
        app.Logger.LogWarning("Nenhuma usuária cadastrada: defina Acesso__UsuarioInicial e Acesso__SenhaInicial para o primeiro acesso.");

    var verificacao = await escopo.ServiceProvider.GetRequiredService<RegistroDeSeguranca>().VerificarAsync();
    if (!verificacao.Integro)
        app.Logger.LogCritical("O registro de segurança foi alterado ou tem buraco a partir do evento {Sequencia}.", verificacao.PrimeiraFalha);
}
if (app.Services.GetRequiredService<ProvedorFido2>().Fido is null)
    app.Logger.LogWarning("Passkeys desligadas: defina Passkeys__RpId e Passkeys__Origens__0 para usá-las.");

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

app.UsarCabecalhosDeSeguranca();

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
app.MapPlanilhas();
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

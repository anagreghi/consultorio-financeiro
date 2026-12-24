using System.Security.Claims;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>Cookie de login, prazos da sessão, exigência de login por padrão e proteção contra CSRF.</summary>
public static class ConfiguracaoDeAcesso
{
    /// <summary>Rotas que funcionam também com a senha provisória: ver quem entrou, trocar a senha e sair.</summary>
    public const string SoLogin = "so-login";

    /// <summary>
    /// Prefixo <c>__Host-</c>: o navegador só aceita o cookie vindo de HTTPS, sem <c>Domain</c> e com <c>Path=/</c>,
    /// então um subdomínio não consegue sobrescrevê-lo.
    /// </summary>
    public const string CookieDeAcesso = "__Host-consultorio-acesso";
    public const string CookieCsrf = "__Host-consultorio-csrf";

    /// <summary>Sem uso por este tempo, o acesso termina.</summary>
    public static readonly TimeSpan TempoOcioso = TimeSpan.FromMinutes(15);

    /// <summary>Mesmo em uso, o acesso termina este tempo depois da entrada.</summary>
    public static readonly TimeSpan DuracaoMaxima = TimeSpan.FromHours(12);

    /// <summary>Ações sensíveis exigem senha ou passkey confirmadas há no máximo este tempo.</summary>
    public static readonly TimeSpan JanelaDeReautenticacao = TimeSpan.FromMinutes(10);

    public static void AdicionarAcesso(this WebApplicationBuilder builder)
    {
        var desenvolvimento = builder.Environment.IsDevelopment();
        // em desenvolvimento o endereço é http://localhost e o prefixo __Host- exigiria HTTPS;
        // fora dele os cookies só trafegam por HTTPS e levam o prefixo
        var seguranca = desenvolvimento ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        string Nome(string cookie) => desenvolvimento ? cookie.Replace("__Host-", "") : cookie;

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<ServicoDeAcesso>();
        builder.Services.AddScoped<ServicoDePasskeys>();
        builder.Services.AddScoped<RegistroDeSeguranca>();
        builder.Services.AddSingleton<TentativasDeDesconhecidos>();
        builder.Services.AddSingleton<IPasswordHasher<Usuaria>, HashDeSenha>();
        builder.Services.AddSingleton(new ProvedorFido2(
            builder.Configuration.GetSection("Passkeys").Get<OpcoesDePasskeys>() ?? new(), desenvolvimento));
        builder.Services.AddHttpClient<IVerificadorDeSenhaVazada, VerificadorHaveIBeenPwned>(http =>
        {
            http.BaseAddress = VerificadorHaveIBeenPwned.Endereco;
            http.Timeout = VerificadorHaveIBeenPwned.Espera;
            http.DefaultRequestHeaders.UserAgent.ParseAdd("consultorio-financeiro");
        });

        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
        {
            o.Cookie.Name = Nome(CookieDeAcesso);
            o.Cookie.Path = "/";
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = seguranca;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.ExpireTimeSpan = TempoOcioso;
            o.SlidingExpiration = true;

            // o padrão só renova depois da metade do prazo; aqui o uso renova a cada minuto
            o.Events.OnCheckSlidingExpiration = ctx =>
            {
                ctx.ShouldRenew = ctx.ElapsedTime > TimeSpan.FromMinutes(1);
                return Task.CompletedTask;
            };
            o.Events.OnValidatePrincipal = async ctx =>
            {
                var http = ctx.HttpContext;
                var agora = http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
                var emitido = ServicoDeAcesso.Horario(ctx.Principal!, ServicoDeAcesso.ClaimEmitidoEm);
                var usuaria = await http.RequestServices.GetRequiredService<ServicoDeAcesso>().BuscarAsync(ctx.Principal!, http.RequestAborted);
                // selo diferente: senha trocada ou "encerrar todas as sessões"; sem emissão ou passou de 12 horas: vencido
                if (usuaria is null || usuaria.Selo != ctx.Principal!.FindFirst(ServicoDeAcesso.ClaimSelo)?.Value
                    || emitido is null || agora - emitido > DuracaoMaxima || emitido > agora + TimeSpan.FromMinutes(5))
                {
                    ctx.RejectPrincipal();
                    await http.SignOutAsync();
                }
            };
            // é uma API: responde o código, nunca redireciona para uma página
            o.Events.OnRedirectToLogin = ctx => Responder(ctx.HttpContext, StatusCodes.Status401Unauthorized,
                "Entre com sua passkey ou senha.");
            o.Events.OnRedirectToAccessDenied = ctx => Responder(ctx.HttpContext, StatusCodes.Status403Forbidden,
                "Troque a senha provisória para continuar.");
        });

        // rota nova já nasce protegida: quem quiser ser pública precisa dizer AllowAnonymous
        var completa = new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
            .RequireClaim(ServicoDeAcesso.ClaimSenhaDefinitiva).Build();
        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(completa)
            .SetDefaultPolicy(completa)
            .AddPolicy(SoLogin, p => p.RequireAuthenticatedUser());

        builder.Services.AddAntiforgery(o =>
        {
            o.HeaderName = TokenResponse.Cabecalho;
            o.Cookie.Name = Nome(CookieCsrf);
            o.Cookie.Path = "/";
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = seguranca;
            o.Cookie.SameSite = SameSiteMode.Strict;
        });
    }

    /// <summary>
    /// Confere o token antifalsificação em toda rota da API que grava. No .NET 10 isso não é automático
    /// para JSON. Fica depois da autorização: sem login, a resposta continua sendo 401.
    /// </summary>
    public static void UsarProtecaoCsrf(this WebApplication app) => app.Use(async (ctx, proximo) =>
    {
        var soLeitura = HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method)
            || HttpMethods.IsOptions(ctx.Request.Method);
        if (!soLeitura && !await ctx.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(ctx))
        {
            await Responder(ctx, StatusCodes.Status400BadRequest, "Não foi possível confirmar a origem do pedido. Recarregue a página.");
            return;
        }
        await proximo(ctx);
    });

    /// <summary>
    /// Exige que a usuária tenha confirmado a identidade (senha ou passkey) nos últimos 10 minutos. Use em toda ação
    /// sensível: trocar senha, cadastrar ou remover passkey, exportar, excluir, mudar dados bancários.
    /// Sem confirmação recente, responde 403 com o tipo <see cref="TiposDeProblema.ReautenticacaoNecessaria"/>.
    /// </summary>
    public static TBuilder ExigirAutenticacaoRecente<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(AutenticacaoRecenteExigida.Instancia).AddEndpointFilter(async (ctx, proximo) =>
        {
            var http = ctx.HttpContext;
            var agora = http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            var autenticado = ServicoDeAcesso.Horario(http.User, ServicoDeAcesso.ClaimAutenticadoEm);
            if (autenticado is null || agora - autenticado > JanelaDeReautenticacao)
                return TypedResults.Problem("Por segurança, confirme sua identidade para continuar.",
                    statusCode: StatusCodes.Status403Forbidden, title: "Confirmação de identidade necessária",
                    type: TiposDeProblema.ReautenticacaoNecessaria);
            return await proximo(ctx);
        });

    /// <summary>
    /// Exclusão de registro: exige identidade confirmada há pouco e, se der certo, grava no registro de segurança o que
    /// foi excluído (só o tipo e os números da rota, nunca nome ou dado do paciente).
    /// </summary>
    public static RouteHandlerBuilder Exclusao(this RouteHandlerBuilder builder, string oQue) =>
        builder.ExigirAutenticacaoRecente().AddEndpointFilter(async (ctx, proximo) =>
        {
            var resultado = await proximo(ctx);
            var efetivo = resultado is INestedHttpResult aninhado ? aninhado.Result : resultado;
            if (efetivo is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 })
            {
                var http = ctx.HttpContext;
                var numeros = http.Request.RouteValues.Select(r => $"{r.Key}={r.Value}");
                int? usuaria = int.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
                await http.RequestServices.GetRequiredService<RegistroDeSeguranca>().RegistrarAsync(
                    TiposDeEvento.Exclusao, usuaria, $"{oQue} {string.Join(' ', numeros)}", http.RequestAborted);
            }
            return resultado;
        });

    private static Task Responder(HttpContext http, int status, string detalhe) =>
        TypedResults.Problem(detalhe, statusCode: status).ExecuteAsync(http);
}

/// <summary>Marca as rotas que passam por <see cref="ConfiguracaoDeAcesso.ExigirAutenticacaoRecente"/>.</summary>
public sealed class AutenticacaoRecenteExigida
{
    public static readonly AutenticacaoRecenteExigida Instancia = new();

    private AutenticacaoRecenteExigida() { }
}

using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>Cookie de login, exigência de login por padrão e proteção contra CSRF.</summary>
public static class ConfiguracaoDeAcesso
{
    /// <summary>Rotas que funcionam também com a senha provisória: ver quem entrou, trocar a senha e sair.</summary>
    public const string SoLogin = "so-login";

    public static readonly TimeSpan Validade = TimeSpan.FromHours(8);

    public static void AdicionarAcesso(this WebApplicationBuilder builder)
    {
        // em desenvolvimento o endereço é http://localhost; fora dele os cookies só trafegam por HTTPS
        var seguranca = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

        builder.Services.AddScoped<ServicoDeAcesso>();
        builder.Services.AddSingleton<IPasswordHasher<Usuaria>, PasswordHasher<Usuaria>>();

        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
        {
            o.Cookie.Name = "consultorio-acesso";
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = seguranca;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.ExpireTimeSpan = Validade;
            o.SlidingExpiration = true;

            // o padrão só renova depois da metade do prazo, e o acesso poderia vencer com 4 horas sem uso
            o.Events.OnCheckSlidingExpiration = ctx =>
            {
                ctx.ShouldRenew = ctx.ElapsedTime > TimeSpan.FromMinutes(5);
                return Task.CompletedTask;
            };
            o.Events.OnValidatePrincipal = async ctx =>
            {
                var servico = ctx.HttpContext.RequestServices.GetRequiredService<ServicoDeAcesso>();
                var usuaria = await servico.BuscarAsync(ctx.Principal!, ctx.HttpContext.RequestAborted);
                if (usuaria is null || usuaria.Selo != ctx.Principal!.FindFirst(ServicoDeAcesso.ClaimSelo)?.Value)
                {
                    ctx.RejectPrincipal();
                    await ctx.HttpContext.SignOutAsync();
                }
            };
            // é uma API: responde o código, nunca redireciona para uma página
            o.Events.OnRedirectToLogin = ctx => Responder(ctx.HttpContext, StatusCodes.Status401Unauthorized,
                "Entre com seu usuário e senha.");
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
            o.Cookie.Name = "consultorio-csrf";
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

    private static Task Responder(HttpContext http, int status, string detalhe) =>
        TypedResults.Problem(detalhe, statusCode: status).ExecuteAsync(http);
}

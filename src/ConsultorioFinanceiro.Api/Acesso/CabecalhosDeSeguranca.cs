namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>Cabeçalhos de segurança em todas as respostas, do site e da API.</summary>
public static class CabecalhosDeSeguranca
{
    /// <summary>
    /// CSP do site (Blazor WebAssembly): nenhum script inline nem de outro endereço. <c>'wasm-unsafe-eval'</c> é o
    /// mínimo que o navegador exige para compilar o WebAssembly do .NET; não libera <c>eval</c> de JavaScript.
    /// </summary>
    public const string Csp =
        "default-src 'self'; " +
        "script-src 'self' 'wasm-unsafe-eval'; " +
        "style-src 'self'; " +
        "img-src 'self' data:; " +
        "font-src 'self'; " +
        "connect-src 'self'; " +
        "manifest-src 'self'; " +
        "worker-src 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'";

    /// <summary>Desliga recursos do navegador que o sistema não usa; passkeys só neste endereço.</summary>
    public const string PermissoesDoNavegador =
        "accelerometer=(), camera=(), display-capture=(), geolocation=(), gyroscope=(), magnetometer=(), " +
        "microphone=(), midi=(), payment=(), usb=(), serial=(), hid=(), bluetooth=(), browsing-topics=(), " +
        "publickey-credentials-create=(self), publickey-credentials-get=(self)";

    public static void UsarCabecalhosDeSeguranca(this WebApplication app)
    {
        var upgrade = app.Environment.IsDevelopment() ? "" : "; upgrade-insecure-requests";
        app.Use(async (ctx, proximo) =>
        {
            var headers = ctx.Response.Headers;
            headers.ContentSecurityPolicy = Csp + upgrade;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY"; // navegadores antigos, que não conhecem frame-ancestors
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = PermissoesDoNavegador;
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            headers["X-Permitted-Cross-Domain-Policies"] = "none";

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
    }
}

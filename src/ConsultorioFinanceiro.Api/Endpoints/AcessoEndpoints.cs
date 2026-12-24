using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ConsultorioFinanceiro.Api.Endpoints;

public static class AcessoEndpoints
{
    public const string LimiteSenha = "senha";

    public static void MapAcesso(this IEndpointRouteBuilder app)
    {
        var acesso = app.MapGroup("/api/acesso").WithTags("Acesso");

        acesso.MapGet("/token", (IAntiforgery csrf, HttpContext http) =>
                TypedResults.Ok(new TokenResponse(csrf.GetAndStoreTokens(http).RequestToken!)))
            .AllowAnonymous()
            .WithSummary("Token antifalsificação, exigido em toda chamada que grava");

        acesso.MapPost("/entrar", Entrar)
            .AllowAnonymous()
            .RequireRateLimiting(LimiteSenha)
            .WithSummary("Entra com usuário e senha e recebe o cookie de acesso");

        acesso.MapGet("/eu", Eu)
            .RequireAuthorization(ConfiguracaoDeAcesso.SoLogin)
            .WithSummary("Quem entrou");

        acesso.MapPost("/senha", TrocarSenha)
            .RequireAuthorization(ConfiguracaoDeAcesso.SoLogin)
            .RequireRateLimiting(LimiteSenha)
            .WithSummary("Troca a senha e encerra os outros acessos");

        acesso.MapPost("/sair", (Delegate)Sair)
            .RequireAuthorization(ConfiguracaoDeAcesso.SoLogin)
            .WithSummary("Encerra o acesso neste aparelho");
    }

    private static async Task<Results<Ok<AcessoResponse>, ProblemHttpResult>> Entrar(
        EntrarRequest pedido, ServicoDeAcesso acesso, HttpContext http, CancellationToken ct)
    {
        if (await acesso.ConferirAsync(pedido.Usuario!, pedido.Senha!, ct) is not { } usuaria)
            return TypedResults.Problem("Usuário ou senha incorretos.", statusCode: StatusCodes.Status401Unauthorized);
        await GravarCookieAsync(http, usuaria);
        return TypedResults.Ok(Resposta(usuaria));
    }

    private static async Task<Results<Ok<AcessoResponse>, UnauthorizedHttpResult>> Eu(
        ServicoDeAcesso acesso, HttpContext http, CancellationToken ct) =>
        await acesso.BuscarAsync(http.User, ct) is { } usuaria
            ? TypedResults.Ok(Resposta(usuaria))
            : TypedResults.Unauthorized();

    private static async Task<Results<Ok<AcessoResponse>, ValidationProblem, UnauthorizedHttpResult>> TrocarSenha(
        TrocarSenhaRequest pedido, ServicoDeAcesso acesso, HttpContext http, CancellationToken ct)
    {
        if (await acesso.BuscarAsync(http.User, ct) is not { } usuaria)
            return TypedResults.Unauthorized();
        if (pedido.NovaSenha == pedido.SenhaAtual)
            return Invalido(nameof(pedido.NovaSenha), "A nova senha precisa ser diferente da atual.");
        if (!await acesso.TrocarSenhaAsync(usuaria, pedido.SenhaAtual!, pedido.NovaSenha!, ct))
            return Invalido(nameof(pedido.SenhaAtual), "A senha atual está incorreta.");

        await GravarCookieAsync(http, usuaria); // este aparelho continua dentro
        return TypedResults.Ok(Resposta(usuaria));

        static ValidationProblem Invalido(string campo, string erro) =>
            TypedResults.ValidationProblem(new Dictionary<string, string[]> { [campo] = [erro] });
    }

    private static async Task<NoContent> Sair(HttpContext http)
    {
        await http.SignOutAsync();
        return TypedResults.NoContent();
    }

    // persistente: fechar o navegador do celular não derruba o acesso antes do prazo
    private static Task GravarCookieAsync(HttpContext http, Usuaria usuaria) =>
        http.SignInAsync(ServicoDeAcesso.Identidade(usuaria), new AuthenticationProperties { IsPersistent = true });

    private static AcessoResponse Resposta(Usuaria usuaria) => new(usuaria.Usuario, usuaria.DeveTrocarSenha);
}

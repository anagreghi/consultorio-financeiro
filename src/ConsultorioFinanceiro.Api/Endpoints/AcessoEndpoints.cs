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

    private const string Incorretos = "Usuário ou senha incorretos.";
    private const string Bloqueado =
        "Muitas tentativas erradas. Por segurança, a entrada com senha está bloqueada por 15 minutos. Se tiver passkey, entre com ela.";
    private const string SemPasskeys = "O login com passkey ainda não foi configurado neste servidor. Entre com a senha.";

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

        acesso.MapPost("/reautenticar", Reautenticar)
            .RequireAuthorization(ConfiguracaoDeAcesso.SoLogin)
            .RequireRateLimiting(LimiteSenha)
            .WithSummary("Confirma a identidade com a senha antes de uma ação sensível");

        acesso.MapPost("/senha", TrocarSenha)
            .RequireAuthorization(ConfiguracaoDeAcesso.SoLogin)
            .RequireRateLimiting(LimiteSenha)
            .ExigirAutenticacaoRecente()
            .WithSummary("Troca a senha e encerra os outros acessos");

        acesso.MapPost("/sair", (Delegate)Sair)
            .RequireAuthorization(ConfiguracaoDeAcesso.SoLogin)
            .WithSummary("Encerra o acesso neste aparelho");

        acesso.MapPost("/sair-de-todos", SairDeTodos)
            .RequireAuthorization(ConfiguracaoDeAcesso.SoLogin)
            .WithSummary("Encerra o acesso em todos os aparelhos, inclusive neste");

        // ---- passkeys ----
        var passkey = acesso.MapGroup("/passkey");

        passkey.MapPost("/entrar/opcoes", OpcoesDeEntrada)
            .AllowAnonymous()
            .WithSummary("Desafio para entrar com passkey, sem digitar o usuário");

        passkey.MapPost("/entrar", EntrarComPasskey)
            .AllowAnonymous()
            .RequireRateLimiting(LimiteSenha)
            .WithSummary("Entra com a resposta da passkey e recebe o cookie de acesso");

        passkey.MapPost("/reautenticar/opcoes", OpcoesDeReautenticacao)
            .RequireAuthorization(ConfiguracaoDeAcesso.SoLogin)
            .WithSummary("Desafio para confirmar a identidade com uma passkey já cadastrada");

        passkey.MapPost("/reautenticar", ReautenticarComPasskey)
            .RequireAuthorization(ConfiguracaoDeAcesso.SoLogin)
            .RequireRateLimiting(LimiteSenha)
            .WithSummary("Confirma a identidade com a passkey antes de uma ação sensível");

        var passkeys = acesso.MapGroup("/passkeys");

        passkeys.MapGet("", ListarPasskeys)
            .WithSummary("Passkeys cadastradas");

        passkeys.MapPost("/opcoes", OpcoesDeCadastro)
            .ExigirAutenticacaoRecente()
            .WithSummary("Desafio para cadastrar uma passkey");

        passkeys.MapPost("", CadastrarPasskey)
            .ExigirAutenticacaoRecente()
            .WithSummary("Cadastra a passkey criada pelo navegador");

        passkeys.MapDelete("/{id:int}", RemoverPasskey)
            .ExigirAutenticacaoRecente()
            .WithSummary("Remove uma passkey");
    }

    private static async Task<Results<Ok<AcessoResponse>, ProblemHttpResult>> Entrar(
        EntrarRequest pedido, ServicoDeAcesso acesso, HttpContext http, TimeProvider relogio, CancellationToken ct)
    {
        var (resultado, usuaria) = await acesso.EntrarAsync(pedido.Usuario!, pedido.Senha!, ct);
        if (resultado != ResultadoDaSenha.Ok)
            return TypedResults.Problem(resultado == ResultadoDaSenha.Bloqueada ? Bloqueado : Incorretos,
                statusCode: StatusCodes.Status401Unauthorized);
        var agora = relogio.GetUtcNow();
        await GravarCookieAsync(http, usuaria!, agora, agora);
        return TypedResults.Ok(Resposta(usuaria!));
    }

    private static async Task<Results<Ok<AcessoResponse>, UnauthorizedHttpResult>> Eu(
        ServicoDeAcesso acesso, HttpContext http, CancellationToken ct) =>
        await acesso.BuscarAsync(http.User, ct) is { } usuaria
            ? TypedResults.Ok(Resposta(usuaria))
            : TypedResults.Unauthorized();

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult, UnauthorizedHttpResult>> Reautenticar(
        ReautenticarRequest pedido, ServicoDeAcesso acesso, HttpContext http, TimeProvider relogio, CancellationToken ct)
    {
        if (await acesso.BuscarAsync(http.User, ct) is not { } usuaria)
            return TypedResults.Unauthorized();
        switch (await acesso.ReautenticarAsync(usuaria, pedido.Senha!, ct))
        {
            case ResultadoDaSenha.Incorreta:
                return Invalido(nameof(pedido.Senha), "Senha incorreta.");
            case ResultadoDaSenha.Bloqueada:
                return TypedResults.Problem(Bloqueado, statusCode: StatusCodes.Status403Forbidden);
        }
        await RenovarAutenticacaoAsync(http, usuaria, relogio);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<AcessoResponse>, ValidationProblem, ProblemHttpResult, UnauthorizedHttpResult>> TrocarSenha(
        TrocarSenhaRequest pedido, ServicoDeAcesso acesso, HttpContext http, TimeProvider relogio, CancellationToken ct)
    {
        if (await acesso.BuscarAsync(http.User, ct) is not { } usuaria)
            return TypedResults.Unauthorized();
        if (pedido.NovaSenha == pedido.SenhaAtual)
            return Invalido(nameof(pedido.NovaSenha), "A nova senha precisa ser diferente da atual.");
        switch (await acesso.TrocarSenhaAsync(usuaria, pedido.SenhaAtual!, pedido.NovaSenha!, ct))
        {
            case ResultadoDaTroca.SenhaAtualIncorreta:
                return Invalido(nameof(pedido.SenhaAtual), "A senha atual está incorreta.");
            case ResultadoDaTroca.Bloqueada:
                return TypedResults.Problem(Bloqueado, statusCode: StatusCodes.Status403Forbidden);
            case ResultadoDaTroca.Vazada:
                return Invalido(nameof(pedido.NovaSenha),
                    "Esta senha já apareceu em vazamentos de dados na internet e pode ser adivinhada. Escolha outra.");
        }

        await RenovarAutenticacaoAsync(http, usuaria, relogio); // este aparelho continua dentro, com o selo novo
        return TypedResults.Ok(Resposta(usuaria));
    }

    private static async Task<NoContent> Sair(HttpContext http, ServicoDeAcesso acesso, RegistroDeSeguranca registro, CancellationToken ct)
    {
        var usuaria = await acesso.BuscarAsync(http.User, ct);
        await http.SignOutAsync();
        await registro.RegistrarAsync(TiposDeEvento.Saida, usuaria?.Id, ct: ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult>> SairDeTodos(
        HttpContext http, ServicoDeAcesso acesso, CancellationToken ct)
    {
        if (await acesso.BuscarAsync(http.User, ct) is not { } usuaria)
            return TypedResults.Unauthorized();
        await acesso.EncerrarTodasAsSessoesAsync(usuaria, ct);
        await http.SignOutAsync();
        return TypedResults.NoContent();
    }

    // ---- passkeys ----

    private static Results<Ok<PasskeyOpcoesResponse>, ProblemHttpResult> OpcoesDeEntrada(ServicoDePasskeys passkeys) =>
        passkeys.Disponivel
            ? TypedResults.Ok(passkeys.OpcoesDeEntrada())
            : TypedResults.Problem(SemPasskeys, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static async Task<Results<Ok<AcessoResponse>, ProblemHttpResult>> EntrarComPasskey(
        PasskeyRespostaRequest pedido, ServicoDePasskeys passkeys, HttpContext http, TimeProvider relogio, CancellationToken ct)
    {
        if (!passkeys.Disponivel)
            return TypedResults.Problem(SemPasskeys, statusCode: StatusCodes.Status503ServiceUnavailable);
        if (await passkeys.EntrarAsync(pedido, ct) is not { } usuaria)
            return TypedResults.Problem("Não foi possível entrar com esta passkey. Tente de novo ou entre com a senha.",
                statusCode: StatusCodes.Status401Unauthorized);
        var agora = relogio.GetUtcNow();
        await GravarCookieAsync(http, usuaria, agora, agora);
        return TypedResults.Ok(Resposta(usuaria));
    }

    private static async Task<Results<Ok<PasskeyOpcoesResponse>, ProblemHttpResult, UnauthorizedHttpResult>> OpcoesDeReautenticacao(
        ServicoDePasskeys passkeys, ServicoDeAcesso acesso, HttpContext http, CancellationToken ct)
    {
        if (!passkeys.Disponivel)
            return TypedResults.Problem(SemPasskeys, statusCode: StatusCodes.Status503ServiceUnavailable);
        if (await acesso.BuscarAsync(http.User, ct) is not { } usuaria)
            return TypedResults.Unauthorized();
        return await passkeys.OpcoesDeReautenticacaoAsync(usuaria, ct) is { } opcoes
            ? TypedResults.Ok(opcoes)
            : TypedResults.Problem("Você ainda não tem passkey. Confirme com a senha.", statusCode: StatusCodes.Status409Conflict);
    }

    private static async Task<Results<NoContent, ProblemHttpResult, UnauthorizedHttpResult>> ReautenticarComPasskey(
        PasskeyRespostaRequest pedido, ServicoDePasskeys passkeys, ServicoDeAcesso acesso, HttpContext http, TimeProvider relogio, CancellationToken ct)
    {
        if (!passkeys.Disponivel)
            return TypedResults.Problem(SemPasskeys, statusCode: StatusCodes.Status503ServiceUnavailable);
        if (await acesso.BuscarAsync(http.User, ct) is not { } usuaria)
            return TypedResults.Unauthorized();
        if (!await passkeys.ReautenticarAsync(usuaria, pedido, ct))
            return TypedResults.Problem("A passkey não foi confirmada. Tente de novo ou use a senha.", statusCode: StatusCodes.Status400BadRequest);
        await RenovarAutenticacaoAsync(http, usuaria, relogio);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<List<PasskeyResponse>>, UnauthorizedHttpResult>> ListarPasskeys(
        ServicoDePasskeys passkeys, ServicoDeAcesso acesso, HttpContext http, CancellationToken ct) =>
        await acesso.BuscarAsync(http.User, ct) is { } usuaria
            ? TypedResults.Ok(await passkeys.ListarAsync(usuaria, ct))
            : TypedResults.Unauthorized();

    private static async Task<Results<Ok<PasskeyOpcoesResponse>, ProblemHttpResult, UnauthorizedHttpResult>> OpcoesDeCadastro(
        ServicoDePasskeys passkeys, ServicoDeAcesso acesso, HttpContext http, CancellationToken ct)
    {
        if (!passkeys.Disponivel)
            return TypedResults.Problem(SemPasskeys, statusCode: StatusCodes.Status503ServiceUnavailable);
        if (await acesso.BuscarAsync(http.User, ct) is not { } usuaria)
            return TypedResults.Unauthorized();
        return await passkeys.OpcoesDeCadastroAsync(usuaria, ct) is { } opcoes
            ? TypedResults.Ok(opcoes)
            : TypedResults.Problem("Você já tem o número máximo de passkeys. Remova uma antes.", statusCode: StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Created<PasskeyResponse>, ProblemHttpResult, UnauthorizedHttpResult>> CadastrarPasskey(
        PasskeyCadastrarRequest pedido, ServicoDePasskeys passkeys, ServicoDeAcesso acesso, HttpContext http, CancellationToken ct)
    {
        if (!passkeys.Disponivel)
            return TypedResults.Problem(SemPasskeys, statusCode: StatusCodes.Status503ServiceUnavailable);
        if (await acesso.BuscarAsync(http.User, ct) is not { } usuaria)
            return TypedResults.Unauthorized();
        var (criada, erro) = await passkeys.CadastrarAsync(usuaria, pedido, ct);
        return criada is not null
            ? TypedResults.Created($"/api/acesso/passkeys/{criada.Id}", criada)
            : TypedResults.Problem(erro, statusCode: StatusCodes.Status400BadRequest);
    }

    private static async Task<Results<NoContent, NotFound, UnauthorizedHttpResult>> RemoverPasskey(
        int id, ServicoDePasskeys passkeys, ServicoDeAcesso acesso, HttpContext http, CancellationToken ct)
    {
        if (await acesso.BuscarAsync(http.User, ct) is not { } usuaria)
            return TypedResults.Unauthorized();
        return await passkeys.RemoverAsync(usuaria, id, ct) ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    // ---- cookie ----

    // persistente, mas curto: vence com 15 minutos sem uso e, em qualquer caso, 12 horas depois da entrada
    private static Task GravarCookieAsync(HttpContext http, Usuaria usuaria, DateTimeOffset emitidoEm, DateTimeOffset autenticadoEm) =>
        http.SignInAsync(ServicoDeAcesso.Identidade(usuaria, emitidoEm, autenticadoEm), new AuthenticationProperties { IsPersistent = true });

    /// <summary>Regrava o cookie marcando a identidade como confirmada agora, sem estender o prazo de 12 horas.</summary>
    private static Task RenovarAutenticacaoAsync(HttpContext http, Usuaria usuaria, TimeProvider relogio)
    {
        var agora = relogio.GetUtcNow();
        var emitido = ServicoDeAcesso.Horario(http.User, ServicoDeAcesso.ClaimEmitidoEm) ?? agora;
        return GravarCookieAsync(http, usuaria, emitido, agora);
    }

    private static ValidationProblem Invalido(string campo, string erro) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [campo] = [erro] });

    private static AcessoResponse Resposta(Usuaria usuaria) => new(usuaria.Usuario, usuaria.DeveTrocarSenha);
}

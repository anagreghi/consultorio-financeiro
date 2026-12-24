using Microsoft.AspNetCore.Http.HttpResults;

namespace ConsultorioFinanceiro.Api.Endpoints;

internal static class Respostas
{
    public static ValidationProblem Invalido(string campo, string erro) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [campo] = [erro] });

    public static ProblemHttpResult Conflito(string detalhe) =>
        TypedResults.Problem(detalhe, statusCode: StatusCodes.Status409Conflict);

    public static ProblemHttpResult NaoEncontrado(string detalhe) =>
        TypedResults.Problem(detalhe, statusCode: StatusCodes.Status404NotFound);
}

using System.Security.Claims;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Planilhas;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ConsultorioFinanceiro.Api.Endpoints;

public static class PlanilhasEndpoints
{
    private const string TipoXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void MapPlanilhas(this IEndpointRouteBuilder app)
    {
        var planilhas = app.MapGroup("/api/planilhas").WithTags("Planilhas do Excel");
        planilhas.MapPost("/exportar", Exportar).ExigirAutenticacaoRecente()
            .WithSummary("Planilha com pacientes, sessões, cobranças e recebimentos, de um ano ou de todos");
        planilhas.MapPost("/ler", Ler).WithSummary("Abas e colunas do arquivo, com sugestão do que cada uma é");
        planilhas.MapPost("/previa", Previa).WithSummary("Confere linha por linha, sem gravar nada");
        planilhas.MapPost("/importar", Importar).WithSummary("Confere de novo e grava tudo, ou nada se houver algum erro");
    }

    private static async Task<FileContentHttpResult> Exportar(
        ExportarRequest pedido, FinanceiroDbContext db, Calendario calendario, RegistroDeSeguranca registro, ClaimsPrincipal usuaria, CancellationToken ct)
    {
        var arquivo = await Exportador.ExportarAsync(db, calendario.Hoje, pedido.Ano, ct);
        await registro.RegistrarAsync(TiposDeEvento.Exportacao, Id(usuaria), $"excel {pedido.Ano?.ToString() ?? "todos os anos"}", ct);
        return TypedResults.File(arquivo, TipoXlsx, $"consultorio-{pedido.Ano?.ToString() ?? "completo"}.xlsx");
    }

    private static Results<Ok<PlanilhaResponse>, ValidationProblem> Ler(PlanilhaRequest pedido)
    {
        try
        {
            return TypedResults.Ok(Importador.Ler(pedido));
        }
        catch (PlanilhaInvalidaException e)
        {
            return Respostas.Invalido(nameof(pedido.Arquivo), e.Message);
        }
    }

    private static async Task<Results<Ok<PreviaResponse>, ValidationProblem>> Previa(
        PreviaRequest pedido, Importador importador, CancellationToken ct)
    {
        try
        {
            var (linhas, ignoradas) = await importador.ConferirAsync(pedido, ct);
            var novas = linhas.Select(l => l.Sessao).OfType<Importador.SessaoImportada>().ToList();
            var porSituacao = linhas.Select(l => l.Previa).ToLookup(l => l.Situacao);
            return TypedResults.Ok(new PreviaResponse(
                porSituacao[SituacaoDaLinha.Nova].Count(), porSituacao[SituacaoDaLinha.Repetida].Count(), porSituacao[SituacaoDaLinha.ComErro].Count(), ignoradas,
                novas.Sum(s => s.Sessao.BrutoCentavos), novas.Sum(s => s.Sessao.LiquidoCentavos), novas.Sum(s => s.Recebido),
                [.. porSituacao.SelectMany(g => g.Take(PreviaResponse.MaximoPorSituacao))]));
        }
        catch (PlanilhaInvalidaException e)
        {
            return Respostas.Invalido(nameof(pedido.Arquivo), e.Message);
        }
    }

    private static async Task<Results<Ok<ImportacaoResponse>, ValidationProblem, ProblemHttpResult>> Importar(
        ImportarRequest pedido, Importador importador, FinanceiroDbContext db, RegistroDeSeguranca registro, ClaimsPrincipal usuaria, CancellationToken ct)
    {
        try
        {
            // a transação começa antes da conferência: dois toques seguidos no botão não gravam duas vezes
            await using var transacao = await db.Database.BeginTransactionAsync(ct);
            var (linhas, _) = await importador.ConferirAsync(pedido, ct);
            var novas = linhas.FindAll(l => l.Previa.Situacao == SituacaoDaLinha.Nova);
            if (linhas.Exists(l => l.Previa.Situacao == SituacaoDaLinha.ComErro) || novas.Count != pedido.NovosNaPrevia)
                return Respostas.Conflito("Algo mudou desde a prévia e nada foi gravado. Confira a prévia de novo.");
            var recebimentos = await importador.GravarAsync(novas, ct);
            await transacao.CommitAsync(ct);
            await registro.RegistrarAsync(TiposDeEvento.Importacao, Id(usuaria),
                $"{pedido.Tipo.ToString().ToLowerInvariant()} registros={novas.Count} recebimentos={recebimentos}", ct);
            return TypedResults.Ok(new ImportacaoResponse(novas.Count, recebimentos));
        }
        catch (PlanilhaInvalidaException e)
        {
            return Respostas.Invalido(nameof(pedido.Arquivo), e.Message);
        }
    }

    private static int? Id(ClaimsPrincipal usuaria) =>
        int.TryParse(usuaria.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}

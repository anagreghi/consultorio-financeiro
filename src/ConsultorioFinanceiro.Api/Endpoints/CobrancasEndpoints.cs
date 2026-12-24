using System.Linq.Expressions;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Endpoints;

public static class CobrancasEndpoints
{
    public const int PorPagina = 30;
    public static readonly DateOnly PrimeiraData = new(2000, 1, 1);

    // a situação é completada por LerAsync, com a regra de RegrasDeCobranca
    private static readonly Expression<Func<Cobranca, CobrancaResponse>> Resposta = c => new CobrancaResponse(
        c.Id, c.PacienteId, c.Paciente!.Nome, c.Modalidade,
        c.SessaoId, c.Sessao == null ? null : c.Sessao.Data,
        c.AvaliacaoId, c.Parcela, c.Avaliacao == null ? 0 : c.Avaliacao.Parcelas.Count(p => p.Parcela > 0),
        c.Competencia, c.Vencimento, c.ValorCentavos, c.Alocacoes.Sum(a => a.ValorCentavos), default);

    public static void MapCobrancas(this IEndpointRouteBuilder app)
    {
        var cobrancas = app.MapGroup("/api/cobrancas").WithTags("Cobranças");
        cobrancas.MapPost("/buscar", Buscar).WithSummary("O que há a receber, por competência, situação e filtros, com totais");
        cobrancas.MapPost("/abertas", Abertas).WithSummary("Cobranças em aberto e crédito de um paciente ou convênio");
        cobrancas.MapGet("/{id:int}", Ver).WithSummary("Uma cobrança e os pagamentos aplicados nela");
        cobrancas.MapPut("/{id:int}/vencimento", MudarVencimento).WithSummary("Muda o vencimento de uma cobrança");
    }

    /// <summary>Lê as cobranças já com a situação calculada para hoje.</summary>
    internal static async Task<List<CobrancaResponse>> LerAsync(this IQueryable<Cobranca> consulta, DateOnly hoje, CancellationToken ct) =>
        (await consulta.AsNoTracking().Select(Resposta).ToListAsync(ct)).ConvertAll(c => c with
        {
            Situacao = RegrasDeCobranca.Situacao(c.ValorCentavos, c.RecebidoCentavos, c.Vencimento, hoje),
        });

    /// <summary>As cobranças que o pagador pode quitar: as do convênio, ou as do paciente fora de convênio.</summary>
    internal static IQueryable<Cobranca> Do(this IQueryable<Cobranca> cobrancas, PagadorRequest pagador) =>
        pagador.Convenio is { } convenio
            ? cobrancas.Where(c => c.Modalidade == convenio)
            : cobrancas.Where(c => c.PacienteId == pagador.PacienteId
                && c.Modalidade != Modalidade.Cabefi && c.Modalidade != Modalidade.Hospitalar);

    private static IQueryable<Cobranca> EmAberto(this IQueryable<Cobranca> cobrancas) =>
        cobrancas.Where(c => c.Alocacoes.Sum(a => a.ValorCentavos) < c.ValorCentavos);

    private static async Task<Ok<BuscaDeCobrancasResponse>> Buscar(
        BuscarCobrancasRequest pedido, FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        var hoje = calendario.Hoje;
        IQueryable<Cobranca> consulta = db.Cobrancas;
        if (pedido.Competencia is { } mes)
        {
            var competencia = RegrasDeCobranca.Competencia(mes);
            consulta = consulta.Where(c => c.Competencia == competencia);
        }
        if (pedido.PacienteId is { } paciente)
            consulta = consulta.Where(c => c.PacienteId == paciente);
        if (pedido.Modalidade is { } modalidade)
            consulta = consulta.Where(c => c.Modalidade == modalidade);
        consulta = pedido.Situacao switch
        {
            FiltroDeCobranca.EmAberto => consulta.EmAberto(),
            FiltroDeCobranca.EmAtraso => consulta.EmAberto().Where(c => c.Vencimento < hoje),
            FiltroDeCobranca.Parciais => consulta.EmAberto().Where(c => c.Alocacoes.Any()),
            FiltroDeCobranca.Pagas => consulta.Where(c => c.Alocacoes.Sum(a => a.ValorCentavos) >= c.ValorCentavos),
            _ => consulta,
        };

        var totais = await consulta
            .Select(c => new { c.ValorCentavos, c.Vencimento, Recebido = c.Alocacoes.Sum(a => a.ValorCentavos) })
            .GroupBy(_ => 1).Select(g => new
            {
                Total = g.Count(),
                Valor = g.Sum(c => c.ValorCentavos),
                Recebido = g.Sum(c => c.Recebido),
                Atraso = g.Sum(c => c.Vencimento < hoje ? c.ValorCentavos - c.Recebido : 0),
            }).SingleOrDefaultAsync(ct);
        var itens = await consulta.OrderBy(c => c.Vencimento).ThenBy(c => c.Id)
            .Skip((pedido.Pagina - 1) * PorPagina).Take(PorPagina).LerAsync(hoje, ct);

        var total = totais?.Total ?? 0;
        return TypedResults.Ok(new BuscaDeCobrancasResponse(
            new(itens, total, pedido.Pagina, Math.Max(1, (total + PorPagina - 1) / PorPagina)),
            (totais?.Valor ?? 0) - (totais?.Recebido ?? 0), totais?.Atraso ?? 0, totais?.Recebido ?? 0));
    }

    private static async Task<Ok<CobrancasAbertasResponse>> Abertas(
        PagadorRequest pagador, FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        var abertas = db.Cobrancas.Do(pagador).EmAberto();
        var total = await abertas.CountAsync(ct);
        var itens = await abertas.OrderBy(c => c.Vencimento).ThenBy(c => c.Competencia).ThenBy(c => c.Id)
            .Take(UsarCreditoRequest.MaximoDeCobrancas).LerAsync(calendario.Hoje, ct);
        var credito = await db.Recebimentos.Do(pagador)
            .Select(r => r.ValorCentavos - r.Alocacoes.Sum(a => a.ValorCentavos)).SumAsync(ct);
        return TypedResults.Ok(new CobrancasAbertasResponse(itens, total, credito));
    }

    private static async Task<Results<Ok<CobrancaDetalheResponse>, ProblemHttpResult>> Ver(
        int id, FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        if ((await db.Cobrancas.Where(c => c.Id == id).LerAsync(calendario.Hoje, ct)).SingleOrDefault() is not { } cobranca)
            return NaoEncontrada();
        var pagamentos = await db.Alocacoes.Where(a => a.CobrancaId == id)
            .OrderBy(a => a.Recebimento!.Data).ThenBy(a => a.Id)
            .Select(a => new PagamentoResponse(a.RecebimentoId, a.Recebimento!.Data, a.ValorCentavos)).ToListAsync(ct);
        return TypedResults.Ok(new CobrancaDetalheResponse(cobranca, pagamentos));
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> MudarVencimento(
        int id, VencimentoRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (pedido.Vencimento < PrimeiraData)
            return Respostas.Invalido(nameof(pedido.Vencimento), "Confira o ano da data.");
        if (await db.Cobrancas.FindAsync([id], ct) is not { } cobranca)
            return NaoEncontrada();
        cobranca.Vencimento = pedido.Vencimento!.Value;
        if (cobranca.AvaliacaoId is not null) // a parcela pertence ao mês em que vence; a sessão, ao mês em que ocorreu
            cobranca.Competencia = RegrasDeCobranca.Competencia(cobranca.Vencimento);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static ProblemHttpResult NaoEncontrada() => Respostas.NaoEncontrado("Cobrança não encontrada.");
}

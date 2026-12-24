using System.ComponentModel.DataAnnotations;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Endpoints;

public static class PainelEndpoints
{
    public static void MapPainel(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/painel", Ver).WithTags("Painel")
            .WithSummary("Produção, recebimentos e previsão de um mês ou ano, com o histórico mensal e anual");

    private static async Task<Ok<PainelResponse>> Ver(
        [Range(2000, 2100, ErrorMessage = "Confira o ano.")] int ano,
        [Range(1, 12, ErrorMessage = "O mês vai de 1 a 12.")] int? mes,
        [EnumDataType(typeof(Modalidade), ErrorMessage = "Escolha a modalidade.")] Modalidade? modalidade,
        FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        var hoje = calendario.Hoje;
        List<SomaDoMes> somas =
        [
            .. await ProduzidoEmSessoesAsync(db, modalidade, ct),
            .. await ProduzidoEmAvaliacoesAsync(db, modalidade, ct),
            .. await RecebidoEmCobrancasAsync(db, modalidade, ct),
            .. await RecebidoComoCreditoAsync(db, modalidade, ct),
        ];
        return TypedResults.Ok(Painel.Montar(hoje, ano, mes, somas, await SaldosAsync(db, modalidade, hoje, ct)));
    }

    private static Task<List<SomaDoMes>> ProduzidoEmSessoesAsync(FinanceiroDbContext db, Modalidade? modalidade, CancellationToken ct) =>
        db.Sessoes.Where(s => modalidade == null || s.Modalidade == modalidade)
            .GroupBy(s => new { s.Data.Year, s.Data.Month, s.Modalidade })
            .Select(g => new SomaDoMes(g.Key.Year, g.Key.Month, g.Key.Modalidade,
                g.Count(s => s.Situacao == SituacaoDaSessao.Presenca), g.Sum(s => s.BrutoCentavos), g.Sum(s => s.LiquidoCentavos), 0))
            .ToListAsync(ct);

    /// <summary>A sessão de avaliação não tem valor: cada parcela entra na produção do mês em que vence.</summary>
    private static Task<List<SomaDoMes>> ProduzidoEmAvaliacoesAsync(FinanceiroDbContext db, Modalidade? modalidade, CancellationToken ct) =>
        db.Cobrancas.Where(c => c.AvaliacaoId != null && (modalidade == null || c.Modalidade == modalidade))
            .GroupBy(c => new { c.Competencia.Year, c.Competencia.Month, c.Modalidade })
            .Select(g => new SomaDoMes(g.Key.Year, g.Key.Month, g.Key.Modalidade,
                0, g.Sum(c => c.ValorCentavos), g.Sum(c => c.ValorCentavos), 0))
            .ToListAsync(ct);

    private static Task<List<SomaDoMes>> RecebidoEmCobrancasAsync(FinanceiroDbContext db, Modalidade? modalidade, CancellationToken ct) =>
        db.Alocacoes.Where(a => modalidade == null || a.Cobranca!.Modalidade == modalidade)
            .Select(a => new { a.Recebimento!.Data, a.Cobranca!.Modalidade, a.ValorCentavos })
            .GroupBy(a => new { a.Data.Year, a.Data.Month, a.Modalidade })
            .Select(g => new SomaDoMes(g.Key.Year, g.Key.Month, g.Key.Modalidade, 0, 0, 0, g.Sum(a => a.ValorCentavos)))
            .ToListAsync(ct);

    /// <summary>O que entrou e ainda não quitou nada conta na modalidade de quem pagou.</summary>
    private static Task<List<SomaDoMes>> RecebidoComoCreditoAsync(FinanceiroDbContext db, Modalidade? modalidade, CancellationToken ct) =>
        db.Recebimentos
            .Select(r => new
            {
                r.Data,
                Modalidade = r.Convenio ?? r.Paciente!.Modalidade,
                Credito = r.ValorCentavos - r.Alocacoes.Sum(a => a.ValorCentavos),
            })
            .Where(r => r.Credito > 0 && (modalidade == null || r.Modalidade == modalidade))
            .GroupBy(r => new { r.Data.Year, r.Data.Month, r.Modalidade })
            .Select(g => new SomaDoMes(g.Key.Year, g.Key.Month, g.Key.Modalidade, 0, 0, 0, g.Sum(r => r.Credito)))
            .ToListAsync(ct);

    private static Task<List<SaldoDoMes>> SaldosAsync(FinanceiroDbContext db, Modalidade? modalidade, DateOnly hoje, CancellationToken ct) =>
        db.Cobrancas.Where(c => modalidade == null || c.Modalidade == modalidade)
            .Select(c => new
            {
                c.Vencimento,
                EmAtraso = c.Vencimento < hoje,
                Saldo = c.ValorCentavos - c.Alocacoes.Sum(a => a.ValorCentavos),
            })
            .Where(c => c.Saldo > 0)
            .GroupBy(c => new { c.Vencimento.Year, c.Vencimento.Month, c.EmAtraso })
            .Select(g => new SaldoDoMes(g.Key.Year, g.Key.Month, g.Key.EmAtraso, g.Sum(c => c.Saldo)))
            .ToListAsync(ct);
}

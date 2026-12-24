using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>Totais que o banco já somou, por mês e modalidade. O que a consulta não traz fica zerado.</summary>
public sealed record SomaDoMes(int Ano, int Mes, Modalidade Modalidade, int Atendimentos, long Bruto, long Liquido, long Recebido);

/// <summary>Saldo a receber somado pelo mês do vencimento.</summary>
public sealed record SaldoDoMes(int Ano, int Mes, bool EmAtraso, long Saldo);

/// <summary>Junta as somas do banco nos quadros do painel, sem conhecer banco nem tela.</summary>
public static class Painel
{
    public const int MesesDePrevisao = 6;

    /// <param name="mes">Sem valor, o período é o ano inteiro.</param>
    public static PainelResponse Montar(DateOnly hoje, int ano, int? mes, IReadOnlyCollection<SomaDoMes> somas, IReadOnlyCollection<SaldoDoMes> saldos)
    {
        var doAno = somas.Where(s => s.Ano == ano).ToList();
        var doPeriodo = doAno.FindAll(s => mes is null || s.Mes == mes);
        var primeiroAno = somas.Select(s => s.Ano).Append(hoje.Year).Min();
        var ultimoAno = somas.Select(s => s.Ano).Append(hoje.Year).Max();

        return new(
            Somar(doPeriodo),
            [.. Enum.GetValues<Modalidade>()
                .Select(m => new FaturamentoDaModalidade(m, Somar(doPeriodo.Where(s => s.Modalidade == m))))],
            MontarAReceber(hoje, saldos),
            [.. Enumerable.Range(1, 12).Select(m => new LinhaDoHistorico(new(ano, m, 1), Somar(doAno.Where(s => s.Mes == m))))],
            [.. Enumerable.Range(primeiroAno, ultimoAno - primeiroAno + 1)
                .Select(a => new LinhaDoHistorico(new(a, 1, 1), Somar(somas.Where(s => s.Ano == a))))]);
    }

    private static AReceber MontarAReceber(DateOnly hoje, IReadOnlyCollection<SaldoDoMes> saldos)
    {
        var noPrazo = saldos.Where(s => !s.EmAtraso).ToList();
        var pendente = noPrazo.Sum(s => s.Saldo);
        var previsao = Enumerable.Range(0, MesesDePrevisao)
            .Select(i => RegrasDeCobranca.Competencia(hoje).AddMonths(i))
            .Select(m => new PrevisaoDoMes(m, noPrazo.Where(s => s.Ano == m.Year && s.Mes == m.Month).Sum(s => s.Saldo)))
            .ToList();
        return new(pendente, saldos.Where(s => s.EmAtraso).Sum(s => s.Saldo), previsao, pendente - previsao.Sum(p => p.ValorCentavos));
    }

    private static TotaisDoPeriodo Somar(IEnumerable<SomaDoMes> somas) => somas.Aggregate(new TotaisDoPeriodo(0, 0, 0, 0),
        (t, s) => new(t.Atendimentos + s.Atendimentos, t.BrutoCentavos + s.Bruto, t.LiquidoCentavos + s.Liquido, t.RecebidoCentavos + s.Recebido));
}

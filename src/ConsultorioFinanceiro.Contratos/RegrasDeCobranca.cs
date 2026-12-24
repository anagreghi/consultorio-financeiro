namespace ConsultorioFinanceiro.Contratos;

/// <summary>
/// Mês de competência, vencimento padrão e situação do que há a receber. O vencimento padrão é uma suposição até a
/// cliente confirmar, por isso fica todo aqui.
/// </summary>
public static class RegrasDeCobranca
{
    /// <summary>O mês a que o valor pertence, representado pelo dia 1.</summary>
    public static DateOnly Competencia(DateOnly data) => new(data.Year, data.Month, 1);

    /// <summary>
    /// Regra geral: o atendimento de um mês é pago no mês seguinte, no dia combinado ou, sem ele, no último dia.
    /// Quem paga por sessão, por semana ou por quinzena tem prazo contado do atendimento.
    /// </summary>
    /// <param name="dia">Dia combinado, de 1 a 31. Em mês mais curto, vale o último dia.</param>
    public static DateOnly Vencimento(DateOnly atendimento, Periodicidade? periodicidade, int? dia) => periodicidade switch
    {
        Periodicidade.PorSessao => atendimento,
        Periodicidade.Semanal => atendimento.AddDays(7),
        Periodicidade.Quinzenal => atendimento.AddDays(15),
        _ => NoDia(Competencia(atendimento).AddMonths(1), dia ?? 31),
    };

    /// <summary>Quem vence hoje ainda está em dia.</summary>
    public static SituacaoDaCobranca Situacao(long valor, long recebido, DateOnly vencimento, DateOnly hoje) =>
        recebido >= valor ? SituacaoDaCobranca.Paga
        : vencimento < hoje ? SituacaoDaCobranca.EmAtraso
        : recebido > 0 ? SituacaoDaCobranca.Parcial
        : SituacaoDaCobranca.Pendente;

    private static DateOnly NoDia(DateOnly mes, int dia) =>
        new(mes.Year, mes.Month, Math.Min(dia, DateTime.DaysInMonth(mes.Year, mes.Month)));
}

public static class Rateio
{
    /// <summary>Aplica o valor recebido nos saldos, na ordem, até acabar. O que faltar fica pendente.</summary>
    public static List<long> Distribuir(long valor, IEnumerable<long> saldos)
    {
        var partes = new List<long>();
        foreach (var saldo in saldos)
        {
            var parte = Math.Min(Math.Max(valor, 0), saldo);
            partes.Add(parte);
            valor -= parte;
        }
        return partes;
    }

    /// <summary>
    /// Divide em parcelas iguais e mensais. Os centavos que sobram ficam na primeira, para a soma fechar.
    /// </summary>
    public static List<ParcelaRequest> Parcelar(long valor, int parcelas, DateOnly primeiroVencimento)
    {
        var parte = valor / parcelas;
        return [.. Enumerable.Range(0, parcelas).Select(i => new ParcelaRequest
        {
            ValorCentavos = i == 0 ? valor - parte * (parcelas - 1) : parte,
            Vencimento = primeiroVencimento.AddMonths(i),
        })];
    }
}

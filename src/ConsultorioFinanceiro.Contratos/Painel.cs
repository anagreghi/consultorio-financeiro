namespace ConsultorioFinanceiro.Contratos;

/// <summary>O que foi produzido e o que entrou em um período.</summary>
/// <param name="Atendimentos">Só presenças. Falta cobrada gera valor, mas não conta como atendimento.</param>
/// <param name="RecebidoCentavos">Pela data em que o dinheiro entrou, seja qual for o mês do atendimento.</param>
public sealed record TotaisDoPeriodo(int Atendimentos, long BrutoCentavos, long LiquidoCentavos, long RecebidoCentavos);

/// <param name="Inicio">Dia 1 do mês, ou 1º de janeiro quando a linha é de um ano.</param>
public sealed record LinhaDoHistorico(DateOnly Inicio, TotaisDoPeriodo Totais);

public sealed record FaturamentoDaModalidade(Modalidade Modalidade, TotaisDoPeriodo Totais);

public sealed record PrevisaoDoMes(DateOnly Mes, long ValorCentavos);

/// <summary>Quanto falta receber, visto de hoje. Não depende do período escolhido.</summary>
/// <param name="PendenteCentavos">Ainda no prazo. Somado ao atraso, dá tudo o que falta receber.</param>
/// <param name="Previsao">O pendente pelo mês de vencimento: o mês atual e os seguintes.</param>
/// <param name="DepoisCentavos">O pendente que vence depois do último mês da previsão.</param>
public sealed record AReceber(long PendenteCentavos, long EmAtrasoCentavos, IReadOnlyList<PrevisaoDoMes> Previsao, long DepoisCentavos);

/// <param name="Meses">Os doze meses do ano escolhido.</param>
/// <param name="Anos">Todos os anos entre o primeiro e o último com registro.</param>
public sealed record PainelResponse(
    TotaisDoPeriodo Periodo, IReadOnlyList<FaturamentoDaModalidade> Modalidades, AReceber AReceber,
    IReadOnlyList<LinhaDoHistorico> Meses, IReadOnlyList<LinhaDoHistorico> Anos);

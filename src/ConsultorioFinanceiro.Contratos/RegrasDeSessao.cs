namespace ConsultorioFinanceiro.Contratos;

/// <summary>
/// O que cada situação gera de valor e de guia. São suposições até a cliente confirmar, por isso ficam todas aqui.
/// </summary>
public static class RegrasDeSessao
{
    /// <summary>
    /// Presença gera valor. Falta cobrada gera o valor cheio, menos no convênio, que não paga falta.
    /// Falta abonada e cancelamento não geram valor.
    /// </summary>
    public static bool GeraValor(Modalidade modalidade, SituacaoDaSessao situacao) => situacao switch
    {
        SituacaoDaSessao.Presenca => TemValorPorSessao(modalidade),
        SituacaoDaSessao.FaltaCobrada => TemValorPorSessao(modalidade) && !modalidade.EhConvenio(),
        _ => false,
    };

    /// <summary>A avaliação é cobrada por entrada e parcelas; somar também as sessões contaria o valor duas vezes.</summary>
    public static bool TemValorPorSessao(Modalidade modalidade) => modalidade != Modalidade.AvaliacaoNeuropsicologica;

    /// <param name="valor">Valor cheio da sessão, em centavos.</param>
    /// <param name="percentual">Desconto do convênio, em centésimos.</param>
    public static ValorCalculado Calcular(Modalidade modalidade, SituacaoDaSessao situacao, long valor, long percentual) =>
        GeraValor(modalidade, situacao) ? CalculoDeValor.Calcular(valor, percentual) : default;

    /// <summary>As situações de guia possíveis. Vazio quando a sessão não tem guia.</summary>
    public static IReadOnlyList<SituacaoDaGuia> GuiasPossiveis(Modalidade modalidade, SituacaoDaSessao situacao) =>
        !modalidade.EhConvenio() ? [] : situacao switch
        {
            SituacaoDaSessao.Presenca => [SituacaoDaGuia.AEntregar, SituacaoDaGuia.Entregue, SituacaoDaGuia.Faturada],
            SituacaoDaSessao.FaltaCobrada or SituacaoDaSessao.FaltaAbonada => [SituacaoDaGuia.RetidaPorFalta],
            _ => [],
        };

    /// <summary>Mantém a guia atual se ela ainda fizer sentido; senão, volta para o estado inicial da situação.</summary>
    public static SituacaoDaGuia? AjustarGuia(Modalidade modalidade, SituacaoDaSessao situacao, SituacaoDaGuia? atual)
    {
        var possiveis = GuiasPossiveis(modalidade, situacao);
        return possiveis.Count == 0 ? null : atual is { } guia && possiveis.Contains(guia) ? guia : possiveis[0];
    }
}

public static class Vigencia
{
    /// <summary>O item que vale na data: o de início mais recente que já começou.</summary>
    public static T? Em<T>(DateOnly data, IEnumerable<T> itens, Func<T, DateOnly> inicio) where T : class =>
        itens.Where(i => inicio(i) <= data).MaxBy(inicio);
}

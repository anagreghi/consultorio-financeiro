using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Web.Services;

public static class TabelasDeValor
{
    /// <summary>Valor do convênio na data, para mostrar antes de salvar. Quem decide e grava é a API.</summary>
    public static ValorCalculado? ValorEm(this IEnumerable<TabelaDeValorResponse> tabelas, Modalidade modalidade, TipoDeAtendimento? tipo, DateOnly? data) =>
        data is { } dia
        && tabelas.FirstOrDefault(t => t.Modalidade == modalidade && t.Tipo == tipo) is { } tabela
        && Vigencia.Em(dia, tabela.Historico, v => v.VigenteDesde) is { } valor
            ? new(valor.BrutoCentavos, valor.Percentual, valor.DescontoCentavos, valor.LiquidoCentavos)
            : null;
}

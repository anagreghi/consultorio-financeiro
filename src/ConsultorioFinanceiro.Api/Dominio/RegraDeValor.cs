using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>Valor de um tipo de atendimento a partir de uma data. O reajuste cria outra regra; esta não é editada.</summary>
public sealed class RegraDeValor
{
    public int Id { get; set; }
    public Modalidade Modalidade { get; set; }
    public TipoDeAtendimento Tipo { get; set; }
    public long BrutoCentavos { get; set; }

    /// <summary>Em centésimos: 8% = 800.</summary>
    public long Percentual { get; set; }

    public DateOnly VigenteDesde { get; set; }
}

using System.ComponentModel.DataAnnotations;

namespace ConsultorioFinanceiro.Contratos;

public sealed class NovoValorRequest : IValidatableObject
{
    [Required(ErrorMessage = "Escolha o convênio.")]
    [EnumDataType(typeof(Modalidade))]
    public Modalidade? Modalidade { get; set; }

    [Required(ErrorMessage = "Escolha o tipo de atendimento.")]
    [EnumDataType(typeof(TipoDeAtendimento))]
    public TipoDeAtendimento? Tipo { get; set; }

    /// <summary>Em centavos.</summary>
    [Required(ErrorMessage = "Informe o valor bruto.")]
    [Range(1, PacienteRequest.ValorMaximo, ErrorMessage = "Informe um valor maior que zero, até R$ 1.000.000,00.")]
    public long? BrutoCentavos { get; set; }

    /// <summary>Em centésimos: 8% = 800.</summary>
    [Required(ErrorMessage = "Informe o desconto. Use 0 se não houver.")]
    [Range(0, CalculoDeValor.PercentualMaximo, ErrorMessage = "O desconto vai de 0% a 100%.")]
    public long? Percentual { get; set; }

    [Required(ErrorMessage = "Informe a data de início.")]
    public DateOnly? VigenteDesde { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        if (!RegrasDeModalidade.TiposDe(Modalidade!.Value).Contains(Tipo!.Value))
            yield return new("Este tipo de atendimento não existe neste convênio.", [nameof(Tipo)]);
    }
}

public sealed record ValorResponse(int Id, long BrutoCentavos, long Percentual, long DescontoCentavos, long LiquidoCentavos, DateOnly VigenteDesde);

/// <param name="VigenteId">O valor que vale hoje.</param>
/// <param name="Historico">Do mais novo para o mais antigo, incluindo reajustes com início no futuro.</param>
public sealed record TabelaDeValorResponse(Modalidade Modalidade, TipoDeAtendimento Tipo, int VigenteId, IReadOnlyList<ValorResponse> Historico);

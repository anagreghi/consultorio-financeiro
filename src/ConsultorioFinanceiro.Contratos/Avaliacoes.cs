using System.ComponentModel.DataAnnotations;

namespace ConsultorioFinanceiro.Contratos;

public sealed class ParcelaRequest
{
    /// <summary>Na alteração, a parcela já existente. Sem valor, é uma parcela nova.</summary>
    public int? Id { get; set; }

    [Required(ErrorMessage = "Informe o valor de cada parcela.")]
    [Range(1, PacienteRequest.ValorMaximo, ErrorMessage = "O valor de cada parcela precisa ser maior que zero.")]
    public long? ValorCentavos { get; set; }

    [Required(ErrorMessage = "Informe o vencimento de cada parcela.")]
    public DateOnly? Vencimento { get; set; }
}

public sealed class AvaliacaoRequest : IValidatableObject
{
    public const int MaximoDeParcelas = 36;

    [Required(ErrorMessage = "Escolha o paciente.")]
    public int? PacienteId { get; set; }

    [Required(ErrorMessage = "Informe o valor contratado.")]
    [Range(1, PacienteRequest.ValorMaximo, ErrorMessage = "Informe um valor entre R$ 0,01 e R$ 1.000.000,00.")]
    public long? ValorCentavos { get; set; }

    public ParcelaRequest? Entrada { get; set; }

    [MaxLength(MaximoDeParcelas, ErrorMessage = "São no máximo 36 parcelas.")]
    public List<ParcelaRequest> Parcelas { get; set; } = [];

    /// <summary>Entrada, se houver, e parcelas, na ordem.</summary>
    public IEnumerable<ParcelaRequest> Todas() => Entrada is null ? Parcelas : Parcelas.Prepend(Entrada);

    public IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        if (ValorCentavos is { } valor && Todas().Sum(p => p.ValorCentavos ?? 0) != valor)
            yield return new("A soma da entrada e das parcelas precisa ser igual ao valor contratado.", [nameof(Parcelas)]);
    }
}

public sealed record AvaliacaoResponse(int Id, int PacienteId, long ValorCentavos, IReadOnlyList<CobrancaResponse> Parcelas)
{
    public long RecebidoCentavos => Parcelas.Sum(p => p.RecebidoCentavos);
    public long SaldoCentavos => ValorCentavos - RecebidoCentavos;
}

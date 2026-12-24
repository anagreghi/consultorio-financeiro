using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ConsultorioFinanceiro.Contratos;

[JsonConverter(typeof(JsonStringEnumConverter<FormaDePagamento>))]
public enum FormaDePagamento
{
    Pix,
    Dinheiro,
    Cartao,
    Transferencia,
}

[JsonConverter(typeof(JsonStringEnumConverter<Periodicidade>))]
public enum Periodicidade
{
    PorSessao,
    Semanal,
    Quinzenal,
    Mensal,
}

public sealed class PacienteRequest : IValidatableObject
{
    public const long ValorMaximo = 1_000_000_00;

    [Required(ErrorMessage = "Informe o nome.")]
    [StringLength(120, ErrorMessage = "O nome tem no máximo 120 caracteres.")]
    public string? Nome { get; set; }

    [StringLength(120, ErrorMessage = "O contato tem no máximo 120 caracteres.")]
    public string? Contato { get; set; }

    [Required(ErrorMessage = "Escolha a modalidade.")]
    [EnumDataType(typeof(Modalidade), ErrorMessage = "Escolha a modalidade.")]
    public Modalidade? Modalidade { get; set; }

    /// <summary>Em centavos. Não se aplica aos convênios, que usam a tabela de valores.</summary>
    [Range(0, ValorMaximo, ErrorMessage = "Informe um valor entre R$ 0,00 e R$ 1.000.000,00.")]
    public long? ValorCentavos { get; set; }

    [EnumDataType(typeof(FormaDePagamento), ErrorMessage = "Escolha a forma de pagamento.")]
    public FormaDePagamento? Forma { get; set; }

    [EnumDataType(typeof(Periodicidade), ErrorMessage = "Escolha a periodicidade.")]
    public Periodicidade? Periodicidade { get; set; }

    [Range(1, 31, ErrorMessage = "O dia de vencimento vai de 1 a 31.")]
    public int? DiaVencimento { get; set; }

    public bool ContratoAssinado { get; set; }
    public DateOnly? ContratoData { get; set; }

    [StringLength(1000, ErrorMessage = "As observações têm no máximo 1000 caracteres.")]
    public string? Observacoes { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        // o valor da avaliação é contratado à parte, com entrada e parcelas
        if (Modalidade is Contratos.Modalidade.Particular or Contratos.Modalidade.Social && ValorCentavos is null)
            yield return new("Informe o valor do atendimento.", [nameof(ValorCentavos)]);
    }
}

public sealed record PacienteResponse(
    int Id, string Nome, string? Contato, Modalidade Modalidade, long? ValorCentavos,
    FormaDePagamento? Forma, Periodicidade? Periodicidade, int? DiaVencimento,
    bool ContratoAssinado, DateOnly? ContratoData, string? Observacoes, bool Ativo);

/// <summary>Vai no corpo do pedido, e não no endereço, para que o nome não apareça em URLs nem em logs.</summary>
public sealed class BuscarPacientesRequest
{
    [StringLength(120, ErrorMessage = "A busca tem no máximo 120 caracteres.")]
    public string? Nome { get; set; }

    [EnumDataType(typeof(Modalidade))]
    public Modalidade? Modalidade { get; set; }

    /// <summary>Sem valor, traz ativos e inativos.</summary>
    public bool? Ativo { get; set; }

    [Range(1, 100_000)]
    public int Pagina { get; set; } = 1;
}

public sealed record PacienteResumo(int Id, string Nome, Modalidade Modalidade, long? ValorCentavos, bool ContratoAssinado, bool Ativo);

public sealed record PaginaResponse<T>(IReadOnlyList<T> Itens, int Total, int Pagina, int TotalDePaginas);

public sealed record SituacaoRequest(bool Ativo);

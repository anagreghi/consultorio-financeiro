using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ConsultorioFinanceiro.Contratos;

/// <summary>Sempre calculada a partir do valor, do que foi recebido e do vencimento; nunca gravada.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SituacaoDaCobranca>))]
public enum SituacaoDaCobranca
{
    Pendente,
    Parcial,
    EmAtraso,
    Paga,
}

[JsonConverter(typeof(JsonStringEnumConverter<FiltroDeCobranca>))]
public enum FiltroDeCobranca
{
    EmAberto,
    EmAtraso,
    Parciais,
    Pagas,
}

/// <param name="SessaoData">Quando a cobrança nasceu de uma sessão.</param>
/// <param name="Parcela">Quando nasceu de uma avaliação: 0 é a entrada.</param>
public sealed record CobrancaResponse(
    int Id, int PacienteId, string Paciente, Modalidade Modalidade,
    int? SessaoId, DateOnly? SessaoData, int? AvaliacaoId, int? Parcela, int Parcelas,
    DateOnly Competencia, DateOnly Vencimento, long ValorCentavos, long RecebidoCentavos,
    SituacaoDaCobranca Situacao)
{
    public long SaldoCentavos => ValorCentavos - RecebidoCentavos;
}

/// <summary>Uma parte de um recebimento aplicada na cobrança.</summary>
public sealed record PagamentoResponse(int RecebimentoId, DateOnly Data, long ValorCentavos);

public sealed record CobrancaDetalheResponse(CobrancaResponse Cobranca, IReadOnlyList<PagamentoResponse> Pagamentos);

public sealed class BuscarCobrancasRequest
{
    /// <summary>Qualquer dia do mês de competência. Sem valor, traz todos.</summary>
    public DateOnly? Competencia { get; set; }

    public int? PacienteId { get; set; }

    [EnumDataType(typeof(Modalidade))]
    public Modalidade? Modalidade { get; set; }

    [EnumDataType(typeof(FiltroDeCobranca))]
    public FiltroDeCobranca? Situacao { get; set; }

    [Range(1, 100_000)]
    public int Pagina { get; set; } = 1;
}

public sealed record BuscaDeCobrancasResponse(
    PaginaResponse<CobrancaResponse> Pagina, long SaldoCentavos, long EmAtrasoCentavos, long RecebidoCentavos);

public sealed class VencimentoRequest
{
    [Required(ErrorMessage = "Informe o vencimento.")]
    public DateOnly? Vencimento { get; set; }
}

/// <summary>Quem paga: um paciente ou um convênio, nunca os dois.</summary>
public class PagadorRequest : IValidatableObject
{
    public int? PacienteId { get; set; }

    [EnumDataType(typeof(Modalidade))]
    public Modalidade? Convenio { get; set; }

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        if (PacienteId is null == Convenio is null || Convenio?.EhConvenio() == false)
            yield return new("Escolha quem pagou: um paciente ou um convênio.", [nameof(PacienteId)]);
    }
}

/// <param name="Total">Pode ser maior que a lista, que traz as de vencimento mais antigo.</param>
public sealed record CobrancasAbertasResponse(IReadOnlyList<CobrancaResponse> Cobrancas, int Total, long CreditoCentavos);

public sealed class AlocacaoRequest
{
    public int CobrancaId { get; set; }

    [Range(1, PacienteRequest.ValorMaximo, ErrorMessage = "O valor aplicado em cada cobrança precisa ser maior que zero.")]
    public long ValorCentavos { get; set; }
}

/// <summary>Usa o crédito que o pagador já tem.</summary>
public class UsarCreditoRequest : PagadorRequest
{
    public const int MaximoDeCobrancas = 500;

    [MaxLength(MaximoDeCobrancas, ErrorMessage = "Selecione no máximo 500 cobranças por vez.")]
    public List<AlocacaoRequest> Alocacoes { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        foreach (var erro in base.Validate(contexto))
            yield return erro;
        if (Alocacoes.DistinctBy(a => a.CobrancaId).Count() != Alocacoes.Count)
            yield return new("A mesma cobrança aparece duas vezes.", [nameof(Alocacoes)]);
    }
}

/// <summary>Sem cobranças, ou com sobra, o restante vira crédito de quem pagou.</summary>
public sealed class RecebimentoRequest : UsarCreditoRequest
{
    [Required(ErrorMessage = "Informe a data do recebimento.")]
    public DateOnly? Data { get; set; }

    [Required(ErrorMessage = "Informe o valor recebido.")]
    [Range(1, PacienteRequest.ValorMaximo, ErrorMessage = "Informe um valor entre R$ 0,01 e R$ 1.000.000,00.")]
    public long? ValorCentavos { get; set; }

    [EnumDataType(typeof(FormaDePagamento), ErrorMessage = "Escolha a forma de pagamento.")]
    public FormaDePagamento? Forma { get; set; }
}

public sealed record RecebimentoResponse(
    int Id, DateOnly Data, long ValorCentavos, FormaDePagamento? Forma,
    int? PacienteId, string? Paciente, Modalidade? Convenio, long AplicadoCentavos, int Cobrancas)
{
    public long CreditoCentavos => ValorCentavos - AplicadoCentavos;
}

public sealed record AlocacaoResponse(int Id, long ValorCentavos, CobrancaResponse Cobranca);

public sealed record RecebimentoDetalheResponse(RecebimentoResponse Recebimento, IReadOnlyList<AlocacaoResponse> Alocacoes);

public sealed class BuscarRecebimentosRequest
{
    /// <summary>Qualquer dia do mês em que o dinheiro entrou. Sem valor, traz todos.</summary>
    public DateOnly? Mes { get; set; }

    public int? PacienteId { get; set; }

    [EnumDataType(typeof(Modalidade))]
    public Modalidade? Convenio { get; set; }

    [Range(1, 100_000)]
    public int Pagina { get; set; } = 1;
}

public sealed record BuscaDeRecebimentosResponse(
    PaginaResponse<RecebimentoResponse> Pagina, long RecebidoCentavos, long CreditoCentavos);

public sealed class DiaDeVencimentoRequest
{
    /// <summary>Sem valor, vale o último dia do mês seguinte.</summary>
    [Range(1, 31, ErrorMessage = "O dia de vencimento vai de 1 a 31.")]
    public int? Dia { get; set; }
}

public sealed record VencimentoDoConvenioResponse(Modalidade Convenio, int? Dia);

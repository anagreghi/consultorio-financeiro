using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ConsultorioFinanceiro.Contratos;

[JsonConverter(typeof(JsonStringEnumConverter<SituacaoDaSessao>))]
public enum SituacaoDaSessao
{
    Presenca,
    FaltaCobrada,
    FaltaAbonada,
    Cancelamento,
}

[JsonConverter(typeof(JsonStringEnumConverter<SituacaoDaGuia>))]
public enum SituacaoDaGuia
{
    AEntregar,
    RetidaPorFalta,
    Entregue,
    Faturada,
}

public sealed class SessaoRequest
{
    [Required(ErrorMessage = "Escolha o paciente.")]
    public int? PacienteId { get; set; }

    [Required(ErrorMessage = "Informe a data.")]
    public DateOnly? Data { get; set; }

    [Required(ErrorMessage = "Escolha a situação.")]
    [EnumDataType(typeof(SituacaoDaSessao), ErrorMessage = "Escolha a situação.")]
    public SituacaoDaSessao? Situacao { get; set; }

    /// <summary>Só nos convênios.</summary>
    [EnumDataType(typeof(TipoDeAtendimento), ErrorMessage = "Escolha o tipo de atendimento.")]
    public TipoDeAtendimento? Tipo { get; set; }

    /// <summary>
    /// Em centavos. Só no particular e no social; sem ele, vale o do cadastro (ou, na correção, o já registrado).
    /// No convênio o valor vem sempre da tabela.
    /// </summary>
    [Range(0, PacienteRequest.ValorMaximo, ErrorMessage = "Informe um valor entre R$ 0,00 e R$ 1.000.000,00.")]
    public long? ValorCentavos { get; set; }
}

/// <param name="ValorCentavos">Valor cheio no momento do registro, mesmo que a situação não gere cobrança.</param>
/// <param name="RecebidoCentavos">Com algum valor, a sessão só muda depois de desfazer o pagamento.</param>
public sealed record SessaoResponse(
    int Id, int PacienteId, string Paciente, DateOnly Data, Modalidade Modalidade, TipoDeAtendimento? Tipo,
    SituacaoDaSessao Situacao, SituacaoDaGuia? Guia, long ValorCentavos, long Percentual,
    long BrutoCentavos, long DescontoCentavos, long LiquidoCentavos, int? CobrancaId, long RecebidoCentavos);

public sealed record GuiaRequest([property: EnumDataType(typeof(SituacaoDaGuia))] SituacaoDaGuia Guia);

public sealed class BuscarSessoesRequest
{
    /// <summary>Qualquer dia do mês desejado. Sem valor, traz todos os meses.</summary>
    public DateOnly? Mes { get; set; }

    public int? PacienteId { get; set; }

    [EnumDataType(typeof(Modalidade))]
    public Modalidade? Modalidade { get; set; }

    [EnumDataType(typeof(SituacaoDaSessao))]
    public SituacaoDaSessao? Situacao { get; set; }

    [EnumDataType(typeof(SituacaoDaGuia))]
    public SituacaoDaGuia? Guia { get; set; }

    [Range(1, 100_000)]
    public int Pagina { get; set; } = 1;
}

/// <param name="Atendimentos">Só presenças: falta e cancelamento não contam como atendimento realizado.</param>
public sealed record BuscaDeSessoesResponse(
    PaginaResponse<SessaoResponse> Pagina, int Atendimentos, long BrutoCentavos, long LiquidoCentavos);

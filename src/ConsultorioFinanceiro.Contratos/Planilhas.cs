using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ConsultorioFinanceiro.Contratos;

[JsonConverter(typeof(JsonStringEnumConverter<TipoDeImportacao>))]
public enum TipoDeImportacao
{
    Pacientes,
    Sessoes,
}

/// <summary>O que uma coluna da planilha pode conter.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CampoDaPlanilha>))]
public enum CampoDaPlanilha
{
    Paciente,
    Data,
    Modalidade,
    Tipo,
    Situacao,
    Guia,
    Valor,
    RecebidoEm,
    ValorRecebido,
    Forma,
    Contato,
    Periodicidade,
    DiaVencimento,
    ContratoAssinado,
    ContratoData,
    Ativo,
    Observacoes,
}

/// <param name="Nomes">O nome mostrado na tela, igual ao da exportação, e outros títulos comuns para a mesma coluna.</param>
public sealed record DefinicaoDeCampo(CampoDaPlanilha Campo, bool Obrigatorio, string Ajuda, params string[] Nomes)
{
    public string Nome => Nomes[0];
}

/// <summary>As colunas de cada importação, na ordem em que aparecem na tela.</summary>
public static class CamposDaImportacao
{
    private static readonly DefinicaoDeCampo[] Pacientes =
    [
        new(CampoDaPlanilha.Paciente, true, "", "Paciente", "Nome", "Nome completo", "Cliente"),
        new(CampoDaPlanilha.Modalidade, true, "Particular, avaliação, CABEFI, Hospitalar ou social.", "Modalidade", "Convênio", "Plano", "Categoria"),
        new(CampoDaPlanilha.Valor, false, "Obrigatório no particular e no social.", "Valor do atendimento", "Valor", "Valor da sessão", "Valor bruto", "Preço"),
        new(CampoDaPlanilha.Contato, false, "", "Contato", "Telefone", "Celular", "WhatsApp", "E-mail", "Email"),
        new(CampoDaPlanilha.Forma, false, "Pix, dinheiro, cartão ou transferência.", "Forma de pagamento", "Forma", "Pagamento"),
        new(CampoDaPlanilha.Periodicidade, false, "Por sessão, semanal, quinzenal ou mensal.", "Periodicidade", "Frequência do pagamento", "Frequência"),
        new(CampoDaPlanilha.DiaVencimento, false, "Um número de 1 a 31.", "Dia de vencimento", "Vencimento", "Dia do pagamento"),
        new(CampoDaPlanilha.ContratoAssinado, false, "Sim ou não.", "Contrato assinado", "Contrato"),
        new(CampoDaPlanilha.ContratoData, false, "", "Data do contrato", "Assinado em"),
        new(CampoDaPlanilha.Ativo, false, "Ativo ou inativo. Sem a coluna, entra como ativo.", "Situação do cadastro", "Situação", "Status"),
        new(CampoDaPlanilha.Observacoes, false, "Só administrativas, nunca clínicas.", "Observações", "Obs", "Observação"),
    ];

    private static readonly DefinicaoDeCampo[] Sessoes =
    [
        new(CampoDaPlanilha.Paciente, true, "Precisa já estar cadastrado, com o mesmo nome.", "Paciente", "Nome", "Nome completo", "Cliente"),
        new(CampoDaPlanilha.Data, true, "", "Data", "Data da sessão", "Data do atendimento", "Dia"),
        new(CampoDaPlanilha.Modalidade, false, "Sem a coluna, vale a do cadastro.", "Modalidade", "Convênio", "Plano", "Categoria"),
        new(CampoDaPlanilha.Tipo, false, "Nos convênios: inicial, regular, guia simples ou guia dupla. Também é lido da modalidade.", "Tipo de atendimento", "Tipo", "Atendimento"),
        new(CampoDaPlanilha.Situacao, false, "Presença, falta cobrada, falta abonada ou cancelamento. Vazia, vale presença.", "Situação", "Status", "Presença", "Comparecimento"),
        new(CampoDaPlanilha.Guia, false, "A entregar, entregue, faturada ou retida.", "Guia", "Situação da guia"),
        new(CampoDaPlanilha.Valor, false, "Antes do desconto. Vazio, vale o do cadastro ou o da tabela do convênio.", "Valor bruto", "Valor", "Valor da sessão", "Valor do atendimento", "Preço"),
        new(CampoDaPlanilha.RecebidoEm, false, "Com a data, a sessão entra como paga.", "Recebido em", "Data do recebimento", "Data do pagamento", "Pago em"),
        new(CampoDaPlanilha.ValorRecebido, false, "Vazio, vale o valor líquido inteiro.", "Valor recebido", "Valor pago", "Recebido", "Pago"),
        new(CampoDaPlanilha.Forma, false, "Pix, dinheiro, cartão ou transferência.", "Forma de pagamento", "Forma"),
    ];

    public static IReadOnlyList<DefinicaoDeCampo> De(TipoDeImportacao tipo) => tipo == TipoDeImportacao.Pacientes ? Pacientes : Sessoes;
}

/// <summary>
/// O arquivo vai junto em cada etapa e não fica guardado no servidor: a importação só grava os registros.
/// </summary>
public class PlanilhaRequest
{
    public const int TamanhoMaximo = 5 * 1024 * 1024;
    public const int MaximoDeLinhas = 20_000;

    [Required(ErrorMessage = "Escolha o arquivo.")]
    [MaxLength(TamanhoMaximo, ErrorMessage = "O arquivo pode ter até 5 MB.")]
    public byte[]? Arquivo { get; set; }

    [EnumDataType(typeof(TipoDeImportacao))]
    public TipoDeImportacao Tipo { get; set; }

    /// <summary>Sem valor, a primeira aba com conteúdo.</summary>
    [StringLength(100)]
    public string? Aba { get; set; }

    /// <summary>A linha com os títulos das colunas, contada como no Excel. Sem valor, o sistema procura.</summary>
    [Range(1, 1_048_576, ErrorMessage = "Confira a linha dos títulos.")]
    public int? LinhaDosTitulos { get; set; }
}

/// <param name="Numero">Posição na planilha, começando em 1.</param>
/// <param name="Exemplo">O primeiro valor preenchido.</param>
public sealed record ColunaDaPlanilha(int Numero, string Titulo, string Exemplo);

/// <param name="Sugestoes">A coluna que parece corresponder a cada campo, pelo título.</param>
public sealed record PlanilhaResponse(
    IReadOnlyList<string> Abas, string Aba, int LinhaDosTitulos, int Linhas,
    IReadOnlyList<ColunaDaPlanilha> Colunas, IReadOnlyDictionary<CampoDaPlanilha, int> Sugestoes);

public class PreviaRequest : PlanilhaRequest, IValidatableObject
{
    /// <summary>Em que coluna está cada campo. Os que faltam ficam de fora.</summary>
    public Dictionary<CampoDaPlanilha, int> Colunas { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext contexto) =>
        LinhaDosTitulos is null ? [new("Informe a linha dos títulos.", [nameof(LinhaDosTitulos)])]
        : CamposDaImportacao.De(Tipo).Where(c => c.Obrigatorio && !Colunas.ContainsKey(c.Campo))
            .Select(c => new ValidationResult($"Escolha a coluna de “{c.Nome}”.", [nameof(Colunas)]));
}

public sealed class ImportarRequest : PreviaRequest
{
    /// <summary>Quantos registros a prévia mostrou. Se o número mudou, a prévia precisa ser vista de novo.</summary>
    [Range(1, MaximoDeLinhas, ErrorMessage = "Não há registros novos para importar.")]
    public int NovosNaPrevia { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<SituacaoDaLinha>))]
public enum SituacaoDaLinha
{
    Nova,
    Repetida,
    ComErro,
}

/// <param name="Linha">Número da linha como aparece no Excel.</param>
/// <param name="Avisos">Os erros, ou por que a linha não será importada de novo.</param>
public sealed record LinhaDaPrevia(int Linha, SituacaoDaLinha Situacao, string Titulo, string Detalhe, IReadOnlyList<string> Avisos);

/// <param name="Ignoradas">Linhas sem nenhum dos campos obrigatórios, como as de total.</param>
/// <param name="Linhas">Até <see cref="MaximoPorSituacao"/> de cada situação; os totais contam todas.</param>
public sealed record PreviaResponse(
    int Novas, int Repetidas, int ComErro, int Ignoradas, long BrutoCentavos, long LiquidoCentavos, long RecebidoCentavos,
    IReadOnlyList<LinhaDaPrevia> Linhas)
{
    public const int MaximoPorSituacao = 300;
}

public sealed record ImportacaoResponse(int Registros, int Recebimentos);

public sealed class ExportarRequest
{
    /// <summary>Sem valor, exporta todos os anos.</summary>
    [Range(2000, 2100, ErrorMessage = "Confira o ano.")]
    public int? Ano { get; set; }
}

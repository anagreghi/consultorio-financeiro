using System.Text.RegularExpressions;
using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Web.Services;

/// <summary>
/// Moeda, data e nomes em português, sem depender dos dados de cultura do navegador
/// (o app usa globalização invariante para baixar menos arquivos).
/// </summary>
public static partial class Formatos
{
    private static readonly string[] DiasCurtos = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"];
    private static readonly string[] Meses =
        ["janeiro", "fevereiro", "março", "abril", "maio", "junho",
         "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    /// <summary>Ex.: 150050 vira "R$ 1.500,50".</summary>
    public static string Moeda(long centavos) => (centavos < 0 ? "-R$ " : "R$ ") + Centesimos(Math.Abs(centavos));

    /// <summary>Ex.: 800 vira "8%" e 850 vira "8,5%".</summary>
    public static string Percentual(long centesimos) => PercentualSemSinal(centesimos) + "%";

    public static string PercentualSemSinal(long centesimos) => Centesimos(centesimos).TrimEnd('0').TrimEnd(',');

    public static string Data(DateOnly data) => $"{data.Day:00}/{data.Month:00}/{data.Year:0000}";

    /// <summary>Ex.: "janeiro de 2040".</summary>
    public static string Mes(DateOnly data) => $"{Meses[data.Month - 1]} de {data.Year}";

    /// <summary>Ex.: "jan".</summary>
    public static string MesCurto(DateOnly data) => Meses[data.Month - 1][..3];

    /// <summary>Ex.: "ter, 10/01".</summary>
    public static string DiaCurto(DateOnly data) => $"{DiasCurtos[(int)data.DayOfWeek]}, {data.Day:00}/{data.Month:00}";

    /// <summary>Ex.: 150050 vira "1.500,50".</summary>
    public static string Centesimos(long valor)
    {
        var inteiro = (valor / 100).ToString();
        for (var i = inteiro.Length - 3; i > 0; i -= 3)
            inteiro = inteiro.Insert(i, ".");
        return $"{inteiro},{valor % 100:00}";
    }

    /// <summary>Lê "1.500,50", "1500,5", "R$ 1500" ou "1500.50" como 150050. Null se não for um valor.</summary>
    public static long? LerCentesimos(string? texto)
    {
        var limpo = (texto ?? "").Replace("R$", "").Replace("%", "").Trim();
        var partes = ComVirgula().Match(limpo);
        if (!partes.Success)
            partes = ComPonto().Match(limpo); // teclado do celular em inglês
        if (!partes.Success)
            return null;
        var inteiro = partes.Groups["inteiro"].Value.Replace(".", "");
        return inteiro.Length > 10 ? null : long.Parse(inteiro) * 100 + int.Parse(partes.Groups["resto"].Value.PadRight(2, '0'));
    }

    public static string Nome(Modalidade modalidade) => modalidade switch
    {
        Modalidade.Particular => "Particular",
        Modalidade.AvaliacaoNeuropsicologica => "Avaliação neuropsicológica",
        Modalidade.Cabefi => "CABEFI",
        Modalidade.Hospitalar => "Hospitalar",
        Modalidade.Social => "Atendimento social",
        _ => modalidade.ToString(),
    };

    public static string Nome(TipoDeAtendimento tipo) => tipo switch
    {
        TipoDeAtendimento.Inicial => "Atendimento inicial",
        TipoDeAtendimento.Regular => "Atendimento regular",
        TipoDeAtendimento.GuiaSimples => "Guia simples",
        TipoDeAtendimento.GuiaDupla => "Guia dupla",
        _ => tipo.ToString(),
    };

    public static string Nome(SituacaoDaSessao situacao) => situacao switch
    {
        SituacaoDaSessao.Presenca => "Presença",
        SituacaoDaSessao.FaltaCobrada => "Falta cobrada",
        SituacaoDaSessao.FaltaAbonada => "Falta abonada",
        SituacaoDaSessao.Cancelamento => "Cancelamento",
        _ => situacao.ToString(),
    };

    public static string Nome(SituacaoDaGuia guia) => guia switch
    {
        SituacaoDaGuia.AEntregar => "A entregar",
        SituacaoDaGuia.RetidaPorFalta => "Retida por falta",
        SituacaoDaGuia.Entregue => "Entregue",
        SituacaoDaGuia.Faturada => "Faturada",
        _ => guia.ToString(),
    };

    public static string Nome(FormaDePagamento forma) => forma switch
    {
        FormaDePagamento.Pix => "Pix",
        FormaDePagamento.Dinheiro => "Dinheiro",
        FormaDePagamento.Cartao => "Cartão",
        FormaDePagamento.Transferencia => "Transferência",
        _ => forma.ToString(),
    };

    public static string Nome(SituacaoDaCobranca situacao) => situacao switch
    {
        SituacaoDaCobranca.Pendente => "Pendente",
        SituacaoDaCobranca.Parcial => "Paga em parte",
        SituacaoDaCobranca.EmAtraso => "Em atraso",
        SituacaoDaCobranca.Paga => "Paga",
        _ => situacao.ToString(),
    };

    /// <summary>Ex.: "Sessão de 10/01/2040" ou "Parcela 2 de 3".</summary>
    public static string Origem(CobrancaResponse c) => c switch
    {
        { SessaoData: { } data } => $"Sessão de {Data(data)}",
        { Parcela: 0 } => "Entrada da avaliação",
        _ => $"Parcela {c.Parcela} de {c.Parcelas}",
    };

    public static string Pagador(RecebimentoResponse r) => r.Convenio is { } convenio ? Nome(convenio) : r.Paciente ?? "";

    public static string Cobrancas(int quantas) => quantas switch
    {
        0 => "nenhuma cobrança",
        1 => "1 cobrança",
        _ => $"{quantas} cobranças",
    };

    /// <summary>Abre o recebimento com a cobrança já marcada. Só números de registro vão no endereço.</summary>
    public static string EnderecoParaReceber(CobrancaResponse c) =>
        (c.Modalidade.EhConvenio() ? $"recebimentos/novo?convenio={c.Modalidade}" : $"recebimentos/novo?paciente={c.PacienteId}") + $"&cobranca={c.Id}";

    public static string Nome(Periodicidade periodicidade) => periodicidade switch
    {
        Periodicidade.PorSessao => "Por sessão",
        Periodicidade.Semanal => "Semanal",
        Periodicidade.Quinzenal => "Quinzenal",
        Periodicidade.Mensal => "Mensal",
        _ => periodicidade.ToString(),
    };

    [GeneratedRegex(@"^(?<inteiro>\d{1,3}(\.\d{3})+|\d+)(,(?<resto>\d{1,2}))?$")]
    private static partial Regex ComVirgula();

    [GeneratedRegex(@"^(?<inteiro>\d+)\.(?<resto>\d{1,2})$")]
    private static partial Regex ComPonto();
}

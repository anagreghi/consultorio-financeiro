using System.Text.Json.Serialization;

namespace ConsultorioFinanceiro.Contratos;

[JsonConverter(typeof(JsonStringEnumConverter<Modalidade>))]
public enum Modalidade
{
    Particular,
    AvaliacaoNeuropsicologica,
    Cabefi,
    Hospitalar,
    Social,
}

/// <summary>Tipos de atendimento dos convênios. "Inicial" é um tipo dentro do CABEFI, não uma modalidade.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TipoDeAtendimento>))]
public enum TipoDeAtendimento
{
    Inicial,
    Regular,
    GuiaSimples,
    GuiaDupla,
}

public static class RegrasDeModalidade
{
    /// <summary>No convênio o valor vem da tabela de valores; nas outras modalidades, do cadastro do paciente.</summary>
    public static bool EhConvenio(this Modalidade modalidade) => TiposDe(modalidade).Count > 0;

    public static IReadOnlyList<TipoDeAtendimento> TiposDe(Modalidade modalidade) => modalidade switch
    {
        Modalidade.Cabefi => [TipoDeAtendimento.Inicial, TipoDeAtendimento.Regular],
        Modalidade.Hospitalar => [TipoDeAtendimento.GuiaSimples, TipoDeAtendimento.GuiaDupla],
        _ => [],
    };
}

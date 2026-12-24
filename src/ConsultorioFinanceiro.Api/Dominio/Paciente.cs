using System.Globalization;
using System.Text;
using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Api.Dominio;

public sealed class Paciente
{
    public int Id { get; set; }
    public required string Nome { get; set; }

    /// <summary>Nome sem acentos e em minúsculas: o SQLite não ignora acentos na busca nem na ordenação.</summary>
    public required string NomeBusca { get; set; }

    public string? Contato { get; set; }
    public Modalidade Modalidade { get; set; }
    public long? ValorCentavos { get; set; }
    public FormaDePagamento? Forma { get; set; }
    public Periodicidade? Periodicidade { get; set; }
    public int? DiaVencimento { get; set; }
    public bool ContratoAssinado { get; set; }
    public DateOnly? ContratoData { get; set; }
    public string? Observacoes { get; set; }
    public bool Ativo { get; set; } = true;

    public static string ParaBusca(string texto) => string.Concat(texto.Trim().Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();
}

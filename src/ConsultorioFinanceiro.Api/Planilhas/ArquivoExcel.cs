using System.IO.Compression;
using ClosedXML.Excel;
using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Api.Planilhas;

/// <summary>O arquivo não pode ser lido; a mensagem já está pronta para a tela.</summary>
public sealed class PlanilhaInvalidaException(string mensagem, Exception? causa = null) : Exception(mensagem, causa);

/// <param name="Numero">Como aparece no Excel.</param>
/// <param name="Celulas">Texto, decimal ou data, pela posição da coluna. Só as preenchidas.</param>
public sealed record LinhaLida(int Numero, IReadOnlyDictionary<int, object> Celulas);

public sealed record AbaLida(IReadOnlyList<string> Abas, string Nome, IReadOnlyList<LinhaLida> Linhas);

/// <summary>Converte o .xlsx em valores simples. É o único lugar da importação que conhece o ClosedXML.</summary>
public static class ArquivoExcel
{
    // um .xlsx é um zip: um arquivo pequeno pode se expandir até esgotar a memória
    private const long MaximoExpandido = 150 * 1024 * 1024;

    /// <param name="aba">Sem valor, a primeira com conteúdo.</param>
    public static AbaLida Ler(byte[] arquivo, string? aba)
    {
        using var livro = Abrir(arquivo);
        var visiveis = livro.Worksheets.Where(a => a.Visibility == XLWorksheetVisibility.Visible).ToList();
        var escolhida = aba is null
            ? visiveis.Find(a => a.FirstCellUsed() is not null)
            : visiveis.Find(a => a.Name == aba) ?? throw new PlanilhaInvalidaException("Esta aba não existe no arquivo.");
        if (escolhida is null)
            throw new PlanilhaInvalidaException("A planilha está vazia.");

        var linhas = new List<LinhaLida>();
        foreach (var linha in escolhida.RowsUsed())
        {
            var celulas = new Dictionary<int, object>();
            foreach (var celula in linha.CellsUsed())
                if (Valor(celula) is { } valor)
                    celulas[celula.Address.ColumnNumber] = valor;
            if (celulas.Count == 0)
                continue;
            linhas.Add(new(linha.RowNumber(), celulas));
            // a folga cobre títulos e cabeçalho; o limite exato é conferido nas linhas de dados
            if (linhas.Count > PlanilhaRequest.MaximoDeLinhas + 100)
                throw new PlanilhaInvalidaException(LinhasDemais);
        }
        return new(visiveis.ConvertAll(a => a.Name), escolhida.Name, linhas);
    }

    public const string LinhasDemais = "A planilha tem mais de 20.000 linhas. Divida-a em arquivos menores.";

    private static XLWorkbook Abrir(byte[] arquivo)
    {
        try
        {
            using (var zip = new ZipArchive(new MemoryStream(arquivo), ZipArchiveMode.Read))
                if (zip.Entries.Sum(e => e.Length) > MaximoExpandido)
                    throw new PlanilhaInvalidaException("O arquivo é grande demais. Divida-o em arquivos menores.");
            return new XLWorkbook(new MemoryStream(arquivo));
        }
        catch (Exception e) when (e is not (PlanilhaInvalidaException or OutOfMemoryException))
        {
            // um arquivo corrompido ou de outro formato falha de muitas formas dentro da biblioteca
            throw new PlanilhaInvalidaException("Não foi possível ler o arquivo. Use uma planilha .xlsx sem senha. Se for .xls ou .csv, abra no Excel e salve como .xlsx.", e);
        }
    }

    private static object? Valor(IXLCell celula)
    {
        // na fórmula vale o último resultado que o Excel gravou, sem recalcular
        var valor = celula.HasFormula ? celula.CachedValue : celula.Value;
        return valor.Type switch
        {
            XLDataType.Text => string.IsNullOrWhiteSpace(valor.GetText()) ? null : valor.GetText().Trim(),
            XLDataType.Number => Numero(valor.GetNumber()),
            XLDataType.DateTime => DateOnly.FromDateTime(valor.GetDateTime()),
            XLDataType.Boolean => valor.GetBoolean() ? "Sim" : "Não",
            XLDataType.Error => "#ERRO",
            _ => null,
        };
    }

    /// <summary>O Excel guarda números como double; daqui em diante, só decimal e centavos inteiros.</summary>
    private static object Numero(double numero) => Math.Abs(numero) < 1e15 ? (decimal)numero : "#ERRO";
}

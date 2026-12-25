using ClosedXML.Excel;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Endpoints;
using ConsultorioFinanceiro.Contratos;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Planilhas;

/// <summary>Monta a planilha com pacientes, sessões, cobranças e recebimentos.</summary>
public static class Exportador
{
    private const string Moeda = "\"R$\" #,##0.00";
    private const string Data = "dd/mm/yyyy";

    private sealed record Coluna<T>(string Titulo, double Largura, Func<T, XLCellValue> Valor, string? Formato = null);

    /// <param name="ano">
    /// Sessões pela data, cobranças pela competência e recebimentos pelo dia em que o dinheiro entrou. Sem valor, tudo.
    /// </param>
    public static async Task<byte[]> ExportarAsync(FinanceiroDbContext db, DateOnly hoje, int? ano, CancellationToken ct)
    {
        var inicio = new DateOnly(ano ?? 1, 1, 1);
        var fim = new DateOnly(ano ?? 9999, 12, 31);

        var pacientes = await db.Pacientes.AsNoTracking().OrderBy(p => p.NomeBusca).ThenBy(p => p.Id).ToListAsync(ct);
        var sessoes = await db.Sessoes.AsNoTracking().Where(s => s.Data >= inicio && s.Data <= fim).OrderBy(s => s.Data).ThenBy(s => s.Id)
            .Select(s => new
            {
                s.Data,
                Paciente = s.Paciente!.Nome,
                s.Modalidade,
                s.Tipo,
                s.Situacao,
                s.Guia,
                s.BrutoCentavos,
                s.Percentual,
                s.DescontoCentavos,
                s.LiquidoCentavos,
                Recebido = s.Cobranca!.Alocacoes.Sum(a => a.ValorCentavos),
                RecebidoEm = s.Cobranca.Alocacoes.Max(a => (DateOnly?)a.Recebimento!.Data),
            }).ToListAsync(ct);
        var cobrancas = await db.Cobrancas.Where(c => c.Competencia >= inicio && c.Competencia <= fim)
            .OrderBy(c => c.Competencia).ThenBy(c => c.Vencimento).ThenBy(c => c.Id).LerAsync(hoje, ct);
        var recebimentos = await db.Recebimentos.AsNoTracking().Where(r => r.Data >= inicio && r.Data <= fim).OrderBy(r => r.Data).ThenBy(r => r.Id)
            .Select(r => new
            {
                r.Data,
                Paciente = r.Paciente!.Nome,
                r.Convenio,
                r.ValorCentavos,
                r.Forma,
                Aplicado = r.Alocacoes.Sum(a => a.ValorCentavos),
                Cobrancas = r.Alocacoes.Count,
            }).ToListAsync(ct);

        using var livro = new XLWorkbook();
        Preencher(livro, "Pacientes", pacientes,
            new("Paciente", 32, p => p.Nome),
            new("Modalidade", 26, p => Formatos.Nome(p.Modalidade)),
            new("Valor do atendimento", 20, p => EmReais(p.ValorCentavos), Moeda),
            new("Contato", 26, p => p.Contato),
            new("Forma de pagamento", 20, p => p.Forma is { } forma ? Formatos.Nome(forma) : null),
            new("Periodicidade", 15, p => p.Periodicidade is { } periodicidade ? Formatos.Nome(periodicidade) : null),
            new("Dia de vencimento", 18, p => p.DiaVencimento),
            new("Contrato assinado", 18, p => p.ContratoAssinado ? "Sim" : "Não"),
            new("Data do contrato", 17, p => Dia(p.ContratoData), Data),
            new("Situação do cadastro", 21, p => p.Ativo ? "Ativo" : "Inativo"),
            new("Observações", 50, p => p.Observacoes));
        Preencher(livro, "Sessões", sessoes,
            new("Data", 12, s => Dia(s.Data), Data),
            new("Paciente", 32, s => s.Paciente),
            new("Modalidade", 26, s => Formatos.Nome(s.Modalidade)),
            new("Tipo de atendimento", 21, s => s.Tipo is { } tipo ? Formatos.Nome(tipo) : null),
            new("Situação", 16, s => Formatos.Nome(s.Situacao)),
            new("Guia", 16, s => s.Guia is { } guia ? Formatos.Nome(guia) : null),
            new("Valor bruto", 14, s => EmReais(s.BrutoCentavos), Moeda),
            new("Desconto (%)", 14, s => s.Percentual / 100m, "0.##"),
            new("Desconto", 14, s => EmReais(s.DescontoCentavos), Moeda),
            new("Valor líquido", 14, s => EmReais(s.LiquidoCentavos), Moeda),
            new("Recebido em", 14, s => Dia(s.RecebidoEm), Data),
            new("Valor recebido", 15, s => EmReais(s.Recebido), Moeda));
        Preencher(livro, "Cobranças", cobrancas,
            new("Competência", 14, c => Dia(c.Competencia), "mm/yyyy"),
            new("Vencimento", 13, c => Dia(c.Vencimento), Data),
            new("Paciente", 32, c => c.Paciente),
            new("Modalidade", 26, c => Formatos.Nome(c.Modalidade)),
            new("Origem", 26, c => Formatos.Origem(c)),
            new("Valor", 14, c => EmReais(c.ValorCentavos), Moeda),
            new("Recebido", 14, c => EmReais(c.RecebidoCentavos), Moeda),
            new("Saldo", 14, c => EmReais(c.SaldoCentavos), Moeda),
            new("Situação", 16, c => Formatos.Nome(c.Situacao)));
        Preencher(livro, "Recebimentos", recebimentos,
            new("Recebido em", 14, r => Dia(r.Data), Data),
            new("Quem pagou", 32, r => r.Convenio is { } convenio ? Formatos.Nome(convenio) : r.Paciente),
            new("Forma de pagamento", 20, r => r.Forma is { } forma ? Formatos.Nome(forma) : null),
            new("Valor", 14, r => EmReais(r.ValorCentavos), Moeda),
            new("Aplicado em cobranças", 22, r => EmReais(r.Aplicado), Moeda),
            new("Crédito", 14, r => EmReais(r.ValorCentavos - r.Aplicado), Moeda),
            new("Cobranças pagas", 17, r => r.Cobrancas));

        using var arquivo = new MemoryStream();
        livro.SaveAs(arquivo);
        return arquivo.ToArray();
    }

    private static void Preencher<T>(XLWorkbook livro, string nome, IReadOnlyList<T> itens, params Coluna<T>[] colunas)
    {
        var aba = livro.AddWorksheet(nome);
        for (var c = 0; c < colunas.Length; c++)
        {
            var coluna = aba.Column(c + 1);
            coluna.Width = colunas[c].Largura; // fixa: medir o texto dependeria das fontes do servidor
            if (colunas[c].Formato is { } formato)
                coluna.Style.NumberFormat.Format = formato;
            aba.Cell(1, c + 1).Value = colunas[c].Titulo;
            // texto entra como texto: um nome que comece com "=" não vira fórmula
            for (var i = 0; i < itens.Count; i++)
                aba.Cell(i + 2, c + 1).Value = colunas[c].Valor(itens[i]);
        }
        var titulos = aba.Range(1, 1, 1, colunas.Length);
        titulos.Style.Font.Bold = true;
        titulos.Style.Fill.BackgroundColor = XLColor.FromHtml("#e6efe8");
        titulos.SetAutoFilter();
        aba.SheetView.FreezeRows(1);
    }

    private static XLCellValue EmReais(long? centavos) => centavos is { } valor ? valor / 100m : Blank.Value;

    private static XLCellValue Dia(DateOnly? data) => data is { } dia ? dia.ToDateTime(TimeOnly.MinValue) : Blank.Value;
}

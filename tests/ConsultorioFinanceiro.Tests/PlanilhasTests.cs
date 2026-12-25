using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConsultorioFinanceiro.Tests;

/// <summary>Importação e exportação do Excel, só com dados fictícios. Hoje, no relógio dos testes, é 10/01/2040.</summary>
public sealed class PlanilhasTests : IAsyncLifetime
{
    private static readonly object?[] TitulosDePacientes = ["Nome", "Modalidade", "Valor", "Telefone", "Dia do pagamento", "Contrato"];
    private static readonly object?[] TitulosDeSessoes = ["Data", "Paciente", "Convênio", "Situação", "Valor", "Pago em", "Valor pago", "Forma"];

    private readonly ApiFactory _api = new();
    private HttpClient _http = null!;

    public async Task InitializeAsync() => _http = await _api.NovoAparelho().DentroAsync();

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    // ---- apoio ----

    private static byte[] Planilha(params object?[][] linhas)
    {
        using var livro = new XLWorkbook();
        var aba = livro.AddWorksheet("Dados");
        for (var l = 0; l < linhas.Length; l++)
            for (var c = 0; c < linhas[l].Length; c++)
                aba.Cell(l + 1, c + 1).Value = XLCellValue.FromObject(linhas[l][c]);
        return Bytes(livro);
    }

    private static byte[] Bytes(XLWorkbook livro)
    {
        using var memoria = new MemoryStream();
        livro.SaveAs(memoria);
        return memoria.ToArray();
    }

    private static DateTime Dia(int ano, int mes, int dia) => new(ano, mes, dia);

    private static async Task<T> CorpoAsync<T>(HttpResponseMessage resposta)
    {
        Assert.True(resposta.IsSuccessStatusCode, await resposta.Content.ReadAsStringAsync());
        return (await resposta.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<PlanilhaResponse> LerAsync(HttpClient http, TipoDeImportacao tipo, byte[] arquivo, string? aba = null) =>
        await CorpoAsync<PlanilhaResponse>(await http.GravarAsync("/api/planilhas/ler", new PlanilhaRequest { Arquivo = arquivo, Tipo = tipo, Aba = aba }));

    /// <summary>Lê o arquivo e aceita as colunas sugeridas, como na tela.</summary>
    private static async Task<ImportarRequest> PrepararAsync(HttpClient http, TipoDeImportacao tipo, byte[] arquivo, string? aba = null)
    {
        var planilha = await LerAsync(http, tipo, arquivo, aba);
        return new() { Arquivo = arquivo, Tipo = tipo, Aba = planilha.Aba, LinhaDosTitulos = planilha.LinhaDosTitulos, Colunas = new(planilha.Sugestoes), NovosNaPrevia = 1 };
    }

    private static async Task<PreviaResponse> PreviaAsync(HttpClient http, PreviaRequest pedido) =>
        await CorpoAsync<PreviaResponse>(await http.GravarAsync("/api/planilhas/previa", pedido));

    private async Task<PreviaResponse> PreviaAsync(TipoDeImportacao tipo, params object?[][] linhas) =>
        await PreviaAsync(_http, await PrepararAsync(_http, tipo, Planilha(linhas)));

    private static async Task<ImportacaoResponse> ImportarAsync(HttpClient http, TipoDeImportacao tipo, byte[] arquivo, string? aba = null)
    {
        var pedido = await PrepararAsync(http, tipo, arquivo, aba);
        var previa = await PreviaAsync(http, pedido);
        Assert.True(previa.ComErro == 0, string.Join("; ", previa.Linhas.SelectMany(l => l.Avisos)));
        pedido.NovosNaPrevia = previa.Novas;
        return await CorpoAsync<ImportacaoResponse>(await http.GravarAsync("/api/planilhas/importar", pedido));
    }

    private Task<ImportacaoResponse> ImportarPacientesAsync() => ImportarAsync(_http, TipoDeImportacao.Pacientes, Planilha(
        TitulosDePacientes,
        ["Marina Fictícia", "Particular", 200m, "(11) 90000-0001", 10, "sim"],
        ["Célia Inventada", "CABEFI", null, null, null, "não"],
        ["Otávio Exemplo", "Convênio Hospitalar", null, null, null, null],
        ["Tomás Imaginário", "Avaliação neuropsicológica", null, null, null, null]));

    private async Task<T> NoBancoAsync<T>(Func<FinanceiroDbContext, Task<T>> consulta)
    {
        await using var escopo = _api.Services.CreateAsyncScope();
        return await consulta(escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>());
    }

    private Task<int[]> ContagemAsync() => NoBancoAsync(async db => new[]
    {
        await db.Pacientes.CountAsync(), await db.Sessoes.CountAsync(), await db.Cobrancas.CountAsync(),
        await db.Recebimentos.CountAsync(), await db.Alocacoes.CountAsync(),
    });

    private static List<string> Erros(PreviaResponse previa, int linha) =>
        [.. previa.Linhas.Single(l => l.Linha == linha && l.Situacao == SituacaoDaLinha.ComErro).Avisos];

    // ---- leitura ----

    [Fact]
    public async Task Acha_a_linha_dos_titulos_e_sugere_as_colunas_mesmo_com_enfeites_no_topo()
    {
        var planilha = await LerAsync(_http, TipoDeImportacao.Sessoes, Planilha(
            ["CONTROLE DE ATENDIMENTOS"], [], ["Janeiro de 2040"],
            ["Data da sessão", "Nome do paciente", "Convênio", "Valor (R$)", "Data do pagamento", "Assunto"],
            [Dia(2040, 1, 5), "Marina Fictícia", "Particular", 200m]));

        Assert.Equal(4, planilha.LinhaDosTitulos);
        Assert.Equal(1, planilha.Linhas);
        Assert.Equal(1, planilha.Sugestoes[CampoDaPlanilha.Data]);
        Assert.Equal(2, planilha.Sugestoes[CampoDaPlanilha.Paciente]);
        Assert.Equal(3, planilha.Sugestoes[CampoDaPlanilha.Modalidade]);
        Assert.Equal(4, planilha.Sugestoes[CampoDaPlanilha.Valor]);
        Assert.Equal(5, planilha.Sugestoes[CampoDaPlanilha.RecebidoEm]);
        Assert.DoesNotContain(6, planilha.Sugestoes.Values);
        Assert.Equal("05/01/2040", planilha.Colunas[0].Exemplo);
    }

    [Fact]
    public async Task Arquivo_que_nao_e_planilha_e_recusado_com_mensagem_clara()
    {
        var resposta = await _http.GravarAsync("/api/planilhas/ler", new PlanilhaRequest { Arquivo = "nome;valor"u8.ToArray() });
        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.Contains(".xlsx", await resposta.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("não compareceu", null)]
    [InlineData("Falta", null)]
    [InlineData("FALTA  Cobrada", SituacaoDaSessao.FaltaCobrada)]
    [InlineData("Falta justificada", SituacaoDaSessao.FaltaAbonada)]
    [InlineData("Presente", SituacaoDaSessao.Presenca)]
    [InlineData("Cancelado", SituacaoDaSessao.Cancelamento)]
    public void Le_a_situacao_sem_adivinhar(string texto, SituacaoDaSessao? esperada) =>
        Assert.Equal(esperada, LeituraDePlanilha.LerSituacao(texto));

    [Fact]
    public void Le_datas_e_valores_como_sao_digitados()
    {
        Assert.Equal(new DateOnly(2040, 1, 5), LeituraDePlanilha.Data("5/1/2040"));
        Assert.Equal(new DateOnly(2026, 1, 5), LeituraDePlanilha.Data("05/01/26"));
        Assert.Null(LeituraDePlanilha.Data("31/02/2040"));
        Assert.Null(LeituraDePlanilha.Data(51145m));
        Assert.Equal(53_50, LeituraDePlanilha.Centavos(53.5m));
        Assert.Equal(49_22, LeituraDePlanilha.Centavos(49.215m));
        Assert.Equal(1500_50, LeituraDePlanilha.Centavos("R$ 1.500,50"));
        Assert.Null(LeituraDePlanilha.Centavos(-10m));
    }

    // ---- importação ----

    [Fact]
    public async Task Importar_a_mesma_planilha_duas_vezes_nao_duplica_registros()
    {
        await ImportarPacientesAsync();
        var sessoes = Planilha(TitulosDeSessoes,
            [Dia(2039, 12, 5), "Marina Fictícia", "Particular", "Presença", 200m, Dia(2040, 1, 5), null, "Pix"],
            [Dia(2039, 12, 6), "Célia Inventada", "CABEFI regular", "Presença", null, null, null, null]);
        Assert.Equal(new ImportacaoResponse(2, 1), await ImportarAsync(_http, TipoDeImportacao.Sessoes, sessoes));
        var antes = await ContagemAsync();
        Assert.Equal([4, 2, 2, 1, 1], antes);

        var pedido = await PrepararAsync(_http, TipoDeImportacao.Sessoes, sessoes);
        var previa = await PreviaAsync(_http, pedido);
        Assert.Equal((0, 2, 0), (previa.Novas, previa.Repetidas, previa.ComErro));
        pedido.NovosNaPrevia = 2; // insistir com o número da primeira prévia também não grava
        Assert.Equal(HttpStatusCode.Conflict, (await _http.GravarAsync("/api/planilhas/importar", pedido)).StatusCode);
        Assert.Equal(antes, await ContagemAsync());

        var pacientes = await PreviaAsync(TipoDeImportacao.Pacientes, TitulosDePacientes, ["  marina   FICTICIA ", "Particular", 999m]);
        Assert.Equal((0, 1), (pacientes.Novas, pacientes.Repetidas));
    }

    [Fact]
    public async Task Com_um_erro_nada_e_gravado()
    {
        await ImportarPacientesAsync();
        var antes = await ContagemAsync();
        var pedido = await PrepararAsync(_http, TipoDeImportacao.Sessoes, Planilha(TitulosDeSessoes,
            [Dia(2040, 1, 5), "Marina Fictícia", null, "Presença", 200m],
            [Dia(2040, 1, 6), "Pessoa Desconhecida", null, "Presença", 200m]));
        var previa = await PreviaAsync(_http, pedido);
        Assert.Equal((1, 1), (previa.Novas, previa.ComErro));

        Assert.Equal(HttpStatusCode.Conflict, (await _http.GravarAsync("/api/planilhas/importar", pedido)).StatusCode);
        Assert.Equal(antes, await ContagemAsync());
    }

    [Fact]
    public async Task Aponta_os_erros_pelo_numero_da_linha()
    {
        await ImportarPacientesAsync();
        var previa = await PreviaAsync(TipoDeImportacao.Sessoes, TitulosDeSessoes,
            ["32/01/2040", "Marina Fictícia", null, "Presença", "duzentos"],
            [Dia(2040, 1, 11), "Marina Fictícia", null, "Presença", 200m],
            [Dia(2040, 1, 5), "Célia Inventada", "CABEFI", "Presença"],
            [Dia(2040, 1, 5), "Marina Fictícia", null, "Falta", 200m],
            [Dia(2040, 1, 6), "Marina Fictícia", null, "Presença", 200m, Dia(2040, 1, 7), 250m],
            [Dia(2040, 1, 7), "Marina Fictícia", null, "Falta abonada", 0m, Dia(2040, 1, 7)],
            [Dia(2040, 1, 8), "Marina Fictícia", null, "Presença", 200m, null, 100m],
            [Dia(2040, 1, 8), "Tomás Imaginário", null, "Presença", null, Dia(2040, 1, 8)]);

        Assert.Equal(8, previa.ComErro);
        Assert.Equal(2, Erros(previa, 2).Count); // data e valor, de uma vez
        Assert.Contains("futuro", Assert.Single(Erros(previa, 3)));
        Assert.Contains("atendimento inicial ou atendimento regular", Assert.Single(Erros(previa, 4)));
        Assert.Contains("falta abonada", Assert.Single(Erros(previa, 5)));
        Assert.Contains("passa do líquido", Assert.Single(Erros(previa, 6)));
        Assert.Contains("não gera valor", Assert.Single(Erros(previa, 7)));
        Assert.Contains("Informe a data", Assert.Single(Erros(previa, 8)));
        Assert.Contains("entrada e parcelas", Assert.Single(Erros(previa, 9)));
    }

    [Fact]
    public async Task Sessoes_entram_com_valores_cobrancas_e_depositos_agrupados()
    {
        await ImportarPacientesAsync();
        var resultado = await ImportarAsync(_http, TipoDeImportacao.Sessoes, Planilha(TitulosDeSessoes,
            [Dia(2039, 11, 5), "Célia Inventada", "Atendimento inicial CABEFI", "Presença", null, Dia(2039, 12, 30), null, "Transferência"],
            [Dia(2039, 11, 12), "Célia Inventada", "CABEFI regular", "Presença", 53.5m, Dia(2039, 12, 30), 40m, "Transferência"],
            [Dia(2039, 11, 19), "Célia Inventada", "CABEFI regular", "Falta cobrada", 0m],
            [Dia(2039, 11, 20), "Otávio Exemplo", "Hospitalar - guia dupla", null, 60m],
            [Dia(2039, 12, 5), "Marina Fictícia", null, "Presença", null],
            [Dia(2039, 12, 6), "Tomás Imaginário", null, "Presença", null],
            [null, "TOTAL", null, null, 999m]));
        Assert.Equal(new ImportacaoResponse(6, 1), resultado); // o depósito do CABEFI entra uma vez só

        var sessoes = await NoBancoAsync(db => db.Sessoes.AsNoTracking().Include(s => s.Cobranca!.Alocacoes).OrderBy(s => s.Data).ToListAsync());
        Assert.Equal([98_44, 49_22, 0, 54_00, 200_00, 0], sessoes.Select(s => s.LiquidoCentavos));
        Assert.Equal([98_44, 40_00], sessoes.Take(2).Select(s => s.Cobranca!.Recebido));
        Assert.Equal((53_50, SituacaoDaGuia.RetidaPorFalta), (sessoes[2].ValorCentavos, sessoes[2].Guia));
        Assert.Null(sessoes[2].Cobranca);
        Assert.Equal(new DateOnly(2040, 1, 10), sessoes[4].Cobranca!.Vencimento); // dia 10, combinado no cadastro

        var deposito = await NoBancoAsync(db => db.Recebimentos.AsNoTracking().SingleAsync());
        Assert.Equal((138_44, Modalidade.Cabefi, FormaDePagamento.Transferencia), (deposito.ValorCentavos, deposito.Convenio, deposito.Forma));

        var painel = await _http.GetFromJsonAsync<PainelResponse>("/api/painel?ano=2039&mes=12");
        Assert.Equal(new TotaisDoPeriodo(2, 200_00, 200_00, 138_44), painel!.Periodo);
    }

    [Fact]
    public async Task Linha_de_total_fica_de_fora_e_valor_diferente_da_tabela_e_avisado()
    {
        await ImportarPacientesAsync();
        var previa = await PreviaAsync(TipoDeImportacao.Sessoes, TitulosDeSessoes,
            [Dia(2039, 11, 12), "Célia Inventada", "CABEFI regular", "Presença", 50m],
            [Dia(2039, 11, 12), "Célia Inventada", "CABEFI regular", "Presença", 50m],
            [null, "Total:", null, null, 100m]);
        Assert.Equal((1, 1, 0, 1), (previa.Novas, previa.Repetidas, previa.ComErro, previa.Ignoradas));
        Assert.Equal((50_00, 46_00), (previa.BrutoCentavos, previa.LiquidoCentavos));
        Assert.Contains("R$ 53,50", Assert.Single(previa.Linhas.Single(l => l.Situacao == SituacaoDaLinha.Nova).Avisos));
    }

    [Fact]
    public async Task Coluna_obrigatoria_sem_escolha_e_recusada()
    {
        var pedido = await PrepararAsync(_http, TipoDeImportacao.Sessoes, Planilha(TitulosDeSessoes, [Dia(2040, 1, 5), "Marina"]));
        pedido.Colunas.Remove(CampoDaPlanilha.Data);
        var resposta = await _http.GravarAsync("/api/planilhas/previa", pedido);
        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.Contains(nameof(PreviaRequest.Colunas), await resposta.Content.ReadAsStringAsync());
    }

    // ---- exportação ----

    private static async Task<byte[]> ExportarAsync(HttpClient http, int? ano = null)
    {
        var resposta = await http.GravarAsync("/api/planilhas/exportar", new ExportarRequest { Ano = ano });
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.True(resposta.Headers.CacheControl!.NoStore);
        return await resposta.Content.ReadAsByteArrayAsync();
    }

    [Fact]
    public async Task O_arquivo_exportado_pode_ser_importado_em_outro_sistema_com_os_mesmos_totais()
    {
        await ImportarPacientesAsync();
        await ImportarAsync(_http, TipoDeImportacao.Sessoes, Planilha(TitulosDeSessoes,
            [Dia(2039, 12, 5), "Marina Fictícia", null, "Presença", 180m, Dia(2040, 1, 5), 80m, "Pix"],
            [Dia(2039, 12, 6), "Célia Inventada", "CABEFI inicial", "Presença", null, Dia(2040, 1, 5)],
            [Dia(2039, 12, 7), "Marina Fictícia", null, "Falta cobrada", null],
            [Dia(2039, 12, 8), "Tomás Imaginário", null, "Presença", null]));
        var arquivo = await ExportarAsync(_http);

        using var outra = new ApiFactory();
        var http = await outra.NovoAparelho().DentroAsync();
        Assert.Equal(4, (await ImportarAsync(http, TipoDeImportacao.Pacientes, arquivo, "Pacientes")).Registros);
        Assert.Equal(4, (await ImportarAsync(http, TipoDeImportacao.Sessoes, arquivo, "Sessões")).Registros);

        const string rota = "/api/painel?ano=2039";
        var (original, copia) = (await _http.GetFromJsonAsync<PainelResponse>(rota), await http.GetFromJsonAsync<PainelResponse>(rota));
        Assert.Equal(original!.Periodo, copia!.Periodo);
        Assert.Equal(original.Meses, copia.Meses);
        Assert.Equal((original.AReceber.PendenteCentavos, original.AReceber.EmAtrasoCentavos), (copia.AReceber.PendenteCentavos, copia.AReceber.EmAtrasoCentavos));
    }

    [Fact]
    public async Task Exporta_o_ano_escolhido_e_texto_nunca_vira_formula()
    {
        await _http.GravarAsync("/api/pacientes", new PacienteRequest { Nome = "=1+1", Modalidade = Modalidade.Particular, ValorCentavos = 150_50 });
        await ImportarAsync(_http, TipoDeImportacao.Sessoes, Planilha(TitulosDeSessoes,
            [Dia(2039, 12, 5), "=1+1", null, "Presença", null], [Dia(2040, 1, 5), "=1+1", null, "Presença", null]));

        using var livro = new XLWorkbook(new MemoryStream(await ExportarAsync(_http, 2039)));
        Assert.Equal(["Pacientes", "Sessões", "Cobranças", "Recebimentos"], livro.Worksheets.Select(a => a.Name));
        var sessoes = livro.Worksheet("Sessões");
        Assert.Equal(2, sessoes.LastRowUsed()!.RowNumber());
        Assert.Equal(Dia(2039, 12, 5), sessoes.Cell("A2").GetDateTime());
        Assert.False(sessoes.Cell("B2").HasFormula);
        Assert.Equal("=1+1", sessoes.Cell("B2").GetText());
        Assert.Equal(150.5, sessoes.Cell("G2").GetDouble());
        Assert.True(sessoes.Cell("D2").IsEmpty()); // particular não tem tipo de atendimento
    }

    [Fact]
    public async Task Exportar_pede_identidade_confirmada_e_as_duas_acoes_ficam_no_registro_sem_nomes()
    {
        await ImportarPacientesAsync();
        _api.Relogio.Advance(ConfiguracaoDeAcesso.JanelaDeReautenticacao + TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Forbidden, (await _http.GravarAsync("/api/planilhas/exportar", new ExportarRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _http.ReautenticarAsync(ApiFactory.SenhaDefinitiva)).StatusCode);
        await ExportarAsync(_http, 2040);

        var eventos = await NoBancoAsync(db => db.EventosDeSeguranca
            .Where(e => e.Tipo == TiposDeEvento.Importacao || e.Tipo == TiposDeEvento.Exportacao).OrderBy(e => e.Id).Select(e => e.Detalhe).ToListAsync());
        Assert.Equal(["pacientes registros=4 recebimentos=0", "excel 2040"], eventos);
    }

    [Theory]
    [InlineData("exportar")]
    [InlineData("ler")]
    [InlineData("previa")]
    [InlineData("importar")]
    public async Task Sem_login_responde_401(string rota)
    {
        var resposta = await _api.NovoAparelho().GravarAsync($"/api/planilhas/{rota}", new { });
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }
}

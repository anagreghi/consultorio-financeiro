using System.Net;
using System.Net.Http.Json;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Contratos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ConsultorioFinanceiro.Tests;

public sealed class RecebimentosTests : IAsyncLifetime
{
    private static readonly DateOnly Hoje = new(2040, 1, 10); // no relógio dos testes

    private readonly ApiFactory _api = new();
    private HttpClient _http = null!;

    public async Task InitializeAsync() => _http = await _api.NovoAparelho().DentroAsync();

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    private static async Task<T> LerAsync<T>(HttpResponseMessage resposta, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        Assert.Equal(esperado, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task IrParaAsync(DateOnly dia)
    {
        _api.Relogio.SetUtcNow(new DateTimeOffset(dia.Year, dia.Month, dia.Day, 12, 0, 0, TimeSpan.Zero));
        (await _http.EntrarAsync(ApiFactory.SenhaDefinitiva)).EnsureSuccessStatusCode(); // o acesso anterior venceu
    }

    private async Task<int> PacienteAsync(Modalidade modalidade, long? valor = null, Periodicidade? periodicidade = null, int? dia = null) =>
        (await LerAsync<PacienteResponse>(await _http.GravarAsync("/api/pacientes", new PacienteRequest
        {
            Nome = "Paciente Fictício",
            Modalidade = modalidade,
            ValorCentavos = valor,
            Periodicidade = periodicidade,
            DiaVencimento = dia,
        }), HttpStatusCode.Created)).Id;

    private static SessaoRequest Sessao(int paciente, DateOnly data, SituacaoDaSessao situacao = SituacaoDaSessao.Presenca,
        TipoDeAtendimento? tipo = null, long? valor = null) =>
        new() { PacienteId = paciente, Data = data, Situacao = situacao, Tipo = tipo, ValorCentavos = valor };

    /// <summary>Registra a sessão e devolve a cobrança que nasceu dela.</summary>
    private async Task<CobrancaResponse> CobrancaAsync(int paciente, DateOnly data, TipoDeAtendimento? tipo = null)
    {
        var sessao = await LerAsync<SessaoResponse>(await _http.GravarAsync("/api/sessoes", Sessao(paciente, data, tipo: tipo)), HttpStatusCode.Created);
        return await VerAsync(sessao.CobrancaId!.Value);
    }

    private async Task<CobrancaDetalheResponse> DetalheAsync(int id) => (await _http.GetFromJsonAsync<CobrancaDetalheResponse>($"/api/cobrancas/{id}"))!;

    private async Task<CobrancaResponse> VerAsync(int id) => (await DetalheAsync(id)).Cobranca;

    private async Task<BuscaDeCobrancasResponse> BuscarAsync(BuscarCobrancasRequest pedido) =>
        await LerAsync<BuscaDeCobrancasResponse>(await _http.GravarAsync("/api/cobrancas/buscar", pedido));

    private async Task<BuscaDeRecebimentosResponse> RecebidosAsync(DateOnly mes) =>
        await LerAsync<BuscaDeRecebimentosResponse>(await _http.GravarAsync("/api/recebimentos/buscar", new BuscarRecebimentosRequest { Mes = mes }));

    private async Task<CobrancasAbertasResponse> AbertasAsync(int? paciente = null, Modalidade? convenio = null) =>
        await LerAsync<CobrancasAbertasResponse>(await _http.GravarAsync("/api/cobrancas/abertas", new PagadorRequest { PacienteId = paciente, Convenio = convenio }));

    private static List<AlocacaoRequest> Em(params (CobrancaResponse Cobranca, long Valor)[] partes) =>
        [.. partes.Select(p => new AlocacaoRequest { CobrancaId = p.Cobranca.Id, ValorCentavos = p.Valor })];

    private Task<HttpResponseMessage> ReceberAsync(long valor, List<AlocacaoRequest> alocacoes, int? paciente = null, Modalidade? convenio = null, DateOnly? data = null) =>
        _http.GravarAsync("/api/recebimentos", new RecebimentoRequest
        {
            PacienteId = paciente,
            Convenio = convenio,
            Data = data ?? Hoje,
            ValorCentavos = valor,
            Forma = FormaDePagamento.Pix,
            Alocacoes = alocacoes,
        });

    private async Task<RecebimentoResponse> RecebidoAsync(long valor, List<AlocacaoRequest> alocacoes, int? paciente = null, Modalidade? convenio = null, DateOnly? data = null) =>
        await LerAsync<RecebimentoResponse>(await ReceberAsync(valor, alocacoes, paciente, convenio, data), HttpStatusCode.Created);

    private Task<HttpResponseMessage> UsarCreditoAsync(int paciente, List<AlocacaoRequest> alocacoes) =>
        _http.GravarAsync("/api/recebimentos/usar-credito", new UsarCreditoRequest { PacienteId = paciente, Alocacoes = alocacoes });

    private async Task DesfazerAsync(int recebimento) =>
        Assert.Equal(HttpStatusCode.NoContent, (await _http.EnviarAsync(HttpMethod.Delete, $"/api/recebimentos/{recebimento}")).StatusCode);

    [Theory]
    [InlineData("GET", "/api/cobrancas/1")]
    [InlineData("POST", "/api/cobrancas/buscar")]
    [InlineData("POST", "/api/cobrancas/abertas")]
    [InlineData("PUT", "/api/cobrancas/1/vencimento")]
    [InlineData("GET", "/api/recebimentos/1")]
    [InlineData("POST", "/api/recebimentos")]
    [InlineData("POST", "/api/recebimentos/buscar")]
    [InlineData("POST", "/api/recebimentos/usar-credito")]
    [InlineData("DELETE", "/api/recebimentos/1")]
    [InlineData("DELETE", "/api/recebimentos/1/alocacoes/1")]
    [InlineData("GET", "/api/avaliacoes/paciente/1")]
    [InlineData("POST", "/api/avaliacoes")]
    [InlineData("PUT", "/api/avaliacoes/1")]
    [InlineData("DELETE", "/api/avaliacoes/1")]
    [InlineData("GET", "/api/valores/vencimentos")]
    [InlineData("PUT", "/api/valores/vencimentos/Cabefi")]
    public async Task Sem_login_responde_401(string metodo, string rota)
    {
        using var http = _api.NovoAparelho();
        var resposta = metodo == "GET" ? await http.GetAsync(rota) : await http.EnviarAsync(new(metodo), rota, metodo == "DELETE" ? null : new { });
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Sessao_de_janeiro_paga_em_fevereiro_fica_em_cada_mes_no_seu_lugar()
    {
        var paciente = await PacienteAsync(Modalidade.Particular, 200_00);
        var cobranca = await CobrancaAsync(paciente, Hoje);
        Assert.Equal((new DateOnly(2040, 1, 1), new DateOnly(2040, 2, 29)), (cobranca.Competencia, cobranca.Vencimento));

        var pagamento = new DateOnly(2040, 2, 15);
        await IrParaAsync(pagamento);
        await RecebidoAsync(200_00, Em((cobranca, 200_00)), paciente, data: pagamento);

        var janeiro = await BuscarAsync(new() { Competencia = Hoje });
        Assert.Equal((1, 0, 200_00), (janeiro.Pagina.Total, janeiro.SaldoCentavos, janeiro.RecebidoCentavos));
        Assert.Equal(0, (await BuscarAsync(new() { Competencia = pagamento })).Pagina.Total);
        Assert.Equal(0, (await RecebidosAsync(Hoje)).RecebidoCentavos);
        Assert.Equal(200_00, (await RecebidosAsync(pagamento)).RecebidoCentavos);
    }

    [Fact]
    public async Task Sessao_de_dezembro_e_paga_em_janeiro_do_ano_seguinte()
    {
        var paciente = await PacienteAsync(Modalidade.Particular, 150_00, dia: 5);
        var cobranca = await CobrancaAsync(paciente, new(2039, 12, 20));
        Assert.Equal((new DateOnly(2039, 12, 1), new DateOnly(2040, 1, 5)), (cobranca.Competencia, cobranca.Vencimento));

        await RecebidoAsync(150_00, Em((cobranca, 150_00)), paciente);

        Assert.Equal(SituacaoDaCobranca.Paga, (await VerAsync(cobranca.Id)).Situacao);
        Assert.Equal(150_00, (await RecebidosAsync(new(2040, 1, 1))).RecebidoCentavos);
        Assert.Equal(0, (await RecebidosAsync(new(2039, 12, 1))).RecebidoCentavos);
    }

    [Fact]
    public async Task Um_deposito_do_convenio_quita_varias_sessoes_de_pacientes_diferentes()
    {
        var a = await CobrancaAsync(await PacienteAsync(Modalidade.Cabefi), new(2039, 12, 5), TipoDeAtendimento.Regular);
        var b = await CobrancaAsync(await PacienteAsync(Modalidade.Cabefi), new(2039, 12, 6), TipoDeAtendimento.Inicial);
        await CobrancaAsync(await PacienteAsync(Modalidade.Hospitalar), new(2039, 12, 6), TipoDeAtendimento.GuiaSimples);

        Assert.Equal([a.Id, b.Id], (await AbertasAsync(convenio: Modalidade.Cabefi)).Cobrancas.Select(c => c.Id));
        var recebimento = await RecebidoAsync(147_66, Em((a, 49_22), (b, 98_44)), convenio: Modalidade.Cabefi);

        Assert.Equal((2, 0), (recebimento.Cobrancas, recebimento.CreditoCentavos));
        Assert.Empty((await AbertasAsync(convenio: Modalidade.Cabefi)).Cobrancas);
        Assert.Single((await AbertasAsync(convenio: Modalidade.Hospitalar)).Cobrancas);
    }

    [Fact]
    public async Task Convenio_que_paga_menos_deixa_a_diferenca_pendente()
    {
        var paciente = await PacienteAsync(Modalidade.Cabefi);
        var paga = await CobrancaAsync(paciente, new(2040, 1, 5), TipoDeAtendimento.Regular);
        var parcial = await CobrancaAsync(paciente, new(2040, 1, 6), TipoDeAtendimento.Regular);
        var fora = await CobrancaAsync(paciente, new(2040, 1, 7), TipoDeAtendimento.Regular);

        await RecebidoAsync(79_22, Em((paga, 49_22), (parcial, 30_00)), convenio: Modalidade.Cabefi);

        Assert.Equal(SituacaoDaCobranca.Paga, (await VerAsync(paga.Id)).Situacao);
        Assert.Equal(SituacaoDaCobranca.Pendente, (await VerAsync(fora.Id)).Situacao);
        var restante = await VerAsync(parcial.Id);
        Assert.Equal((SituacaoDaCobranca.Parcial, 19_22), (restante.Situacao, restante.SaldoCentavos));
        Assert.Equal(19_22 + 49_22, (await BuscarAsync(new() { Situacao = FiltroDeCobranca.EmAberto })).SaldoCentavos);
        Assert.Equal(parcial.Id, Assert.Single((await BuscarAsync(new() { Situacao = FiltroDeCobranca.Parciais })).Pagina.Itens).Id);
        Assert.Equal(paga.Id, Assert.Single((await BuscarAsync(new() { Situacao = FiltroDeCobranca.Pagas })).Pagina.Itens).Id);
    }

    [Fact]
    public async Task Pagamento_antecipado_vira_credito_e_depois_e_usado()
    {
        var paciente = await PacienteAsync(Modalidade.Particular, 200_00);
        await RecebidoAsync(150_00, [], paciente, data: new(2040, 1, 2));
        await RecebidoAsync(300_00, [], paciente, data: new(2040, 1, 3));
        Assert.Equal(450_00, (await AbertasAsync(paciente)).CreditoCentavos);

        var primeira = await CobrancaAsync(paciente, new(2040, 1, 8));
        var segunda = await CobrancaAsync(paciente, new(2040, 1, 9));
        Assert.Equal(HttpStatusCode.NoContent, (await UsarCreditoAsync(paciente, Em((primeira, 100_00)))).StatusCode);
        // 100 + 100 no mesmo recebimento e na mesma cobrança somam, e o resto vem do recebimento seguinte
        Assert.Equal(HttpStatusCode.NoContent, (await UsarCreditoAsync(paciente, Em((primeira, 100_00), (segunda, 200_00)))).StatusCode);

        Assert.Equal(SituacaoDaCobranca.Paga, (await VerAsync(primeira.Id)).Situacao);
        Assert.Equal(SituacaoDaCobranca.Paga, (await VerAsync(segunda.Id)).Situacao);
        Assert.Equal([150_00, 50_00], (await DetalheAsync(primeira.Id)).Pagamentos.Select(p => p.ValorCentavos));
        Assert.Equal(50_00, (await AbertasAsync(paciente)).CreditoCentavos);

        var terceira = await CobrancaAsync(paciente, Hoje);
        Assert.Equal(HttpStatusCode.BadRequest, (await UsarCreditoAsync(paciente, Em((terceira, 50_01)))).StatusCode);
        Assert.Equal(0, (await VerAsync(terceira.Id)).RecebidoCentavos);
    }

    [Fact]
    public async Task Avaliacao_com_entrada_e_tres_parcelas_uma_delas_em_atraso()
    {
        var paciente = await PacienteAsync(Modalidade.AvaliacaoNeuropsicologica);
        Assert.Equal(HttpStatusCode.Created, (await _http.GravarAsync("/api/avaliacoes", Contrato(paciente))).StatusCode);

        var avaliacao = await AvaliacaoAsync(paciente);
        Assert.Equal([0, 1, 2, 3], avaliacao.Parcelas.Select(p => p.Parcela!.Value));
        Assert.All(avaliacao.Parcelas, p => Assert.Equal(3, p.Parcelas));
        Assert.Equal(new DateOnly(2040, 1, 1), avaliacao.Parcelas[1].Competencia); // o mês do vencimento
        await RecebidoAsync(500_00, Em((avaliacao.Parcelas[0], 500_00)), paciente);

        avaliacao = await AvaliacaoAsync(paciente);
        Assert.Equal((2000_00, 500_00, 1500_00), (avaliacao.ValorCentavos, avaliacao.RecebidoCentavos, avaliacao.SaldoCentavos));
        Assert.Equal([SituacaoDaCobranca.Paga, SituacaoDaCobranca.EmAtraso, SituacaoDaCobranca.Pendente, SituacaoDaCobranca.Pendente],
            avaliacao.Parcelas.Select(p => p.Situacao));
        var atraso = await BuscarAsync(new() { Situacao = FiltroDeCobranca.EmAtraso });
        Assert.Equal((1, 500_00), (atraso.Pagina.Total, atraso.EmAtrasoCentavos));
    }

    private static AvaliacaoRequest Contrato(int paciente) => new()
    {
        PacienteId = paciente,
        ValorCentavos = 2000_00,
        Entrada = new() { ValorCentavos = 500_00, Vencimento = new(2039, 12, 10) },
        Parcelas = Rateio.Parcelar(1500_00, 3, new(2040, 1, 9)),
    };

    private async Task<AvaliacaoResponse> AvaliacaoAsync(int paciente) =>
        Assert.Single((await _http.GetFromJsonAsync<List<AvaliacaoResponse>>($"/api/avaliacoes/paciente/{paciente}"))!);

    [Fact]
    public async Task Renegociar_a_avaliacao_preserva_o_que_ja_foi_pago()
    {
        var paciente = await PacienteAsync(Modalidade.AvaliacaoNeuropsicologica);
        await _http.GravarAsync("/api/avaliacoes", Contrato(paciente));
        var antes = await AvaliacaoAsync(paciente);
        var rota = $"/api/avaliacoes/{antes.Id}";
        var recebimento = await RecebidoAsync(500_00, Em((antes.Parcelas[0], 500_00)), paciente);

        var semEntrada = Contrato(paciente);
        (semEntrada.Entrada, semEntrada.ValorCentavos) = (null, 1500_00);
        Assert.Equal(HttpStatusCode.Conflict, (await _http.EnviarAsync(HttpMethod.Put, rota, semEntrada)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _http.EnviarAsync(HttpMethod.Delete, rota)).StatusCode);

        // cinco parcelas menores no lugar de três; a primeira continua sendo a mesma cobrança
        var novo = Contrato(paciente);
        novo.Entrada!.Id = antes.Parcelas[0].Id;
        novo.Parcelas = Rateio.Parcelar(1500_00, 5, new(2040, 2, 9));
        novo.Parcelas[0].Id = antes.Parcelas[1].Id;
        Assert.Equal(HttpStatusCode.NoContent, (await _http.EnviarAsync(HttpMethod.Put, rota, novo)).StatusCode);

        var depois = await AvaliacaoAsync(paciente);
        Assert.Equal((6, 500_00, 1500_00), (depois.Parcelas.Count, depois.RecebidoCentavos, depois.SaldoCentavos));
        Assert.Equal((antes.Parcelas[1].Id, 300_00), (depois.Parcelas[1].Id, depois.Parcelas[1].ValorCentavos));

        await DesfazerAsync(recebimento.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await _http.EnviarAsync(HttpMethod.Delete, rota)).StatusCode);
        Assert.Equal(0, (await BuscarAsync(new())).Pagina.Total);
    }

    [Fact]
    public async Task Avaliacao_invalida_e_recusada()
    {
        var naoFecha = Contrato(await PacienteAsync(Modalidade.AvaliacaoNeuropsicologica));
        naoFecha.ValorCentavos = 2000_01;
        Assert.Contains("soma", await (await _http.GravarAsync("/api/avaliacoes", naoFecha)).Content.ReadAsStringAsync());
        var particular = Contrato(await PacienteAsync(Modalidade.Particular, 100_00));
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GravarAsync("/api/avaliacoes", particular)).StatusCode);
    }

    [Fact]
    public async Task Quem_vence_hoje_nao_esta_em_atraso_e_quem_venceu_ontem_esta()
    {
        var hoje = await CobrancaAsync(await PacienteAsync(Modalidade.Particular, 100_00, Periodicidade.PorSessao), Hoje);
        var ontem = await CobrancaAsync(await PacienteAsync(Modalidade.Particular, 100_00, Periodicidade.PorSessao), Hoje.AddDays(-1));

        Assert.Equal((Hoje, SituacaoDaCobranca.Pendente), (hoje.Vencimento, hoje.Situacao));
        Assert.Equal(SituacaoDaCobranca.EmAtraso, ontem.Situacao);
        Assert.Equal(ontem.Id, Assert.Single((await BuscarAsync(new() { Situacao = FiltroDeCobranca.EmAtraso })).Pagina.Itens).Id);
    }

    [Fact]
    public async Task Alocacao_nao_passa_do_recebido_nem_do_saldo_nem_troca_de_pagador()
    {
        var paciente = await PacienteAsync(Modalidade.Particular, 100_00);
        var cobranca = await CobrancaAsync(paciente, Hoje);
        var alheia = await CobrancaAsync(await PacienteAsync(Modalidade.Particular, 100_00), Hoje);
        var doConvenio = await CobrancaAsync(await PacienteAsync(Modalidade.Cabefi), Hoje, TipoDeAtendimento.Regular);

        HttpResponseMessage[] recusadas =
        [
            await ReceberAsync(50_00, Em((cobranca, 60_00)), paciente),
            await ReceberAsync(200_00, Em((cobranca, 100_01)), paciente),
            await ReceberAsync(100_00, Em((alheia, 100_00)), paciente),
            await ReceberAsync(49_22, Em((doConvenio, 49_22)), doConvenio.PacienteId), // quem paga é o convênio
            await ReceberAsync(100_00, Em((cobranca, 100_00)), convenio: Modalidade.Cabefi),
            await ReceberAsync(100_00, Em((cobranca, 50_00), (cobranca, 50_00)), paciente),
            await ReceberAsync(100_00, Em((cobranca, 100_00)), paciente, Modalidade.Cabefi),
            await ReceberAsync(100_00, [], convenio: Modalidade.Particular),
            await ReceberAsync(100_00, []),
            await ReceberAsync(100_00, [], 999),
            await ReceberAsync(0, [], paciente),
            await ReceberAsync(100_00, [], paciente, data: Hoje.AddDays(1)),
        ];
        Assert.All(recusadas, r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        Assert.Equal(0, (await RecebidosAsync(Hoje)).Pagina.Total); // nada ficou pela metade

        await RecebidoAsync(70_00, Em((cobranca, 70_00)), paciente);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceberAsync(40_00, Em((cobranca, 30_01)), paciente)).StatusCode);
    }

    [Fact]
    public async Task Sessao_com_pagamento_so_muda_depois_de_desfazer()
    {
        var paciente = await PacienteAsync(Modalidade.Particular, 100_00);
        var cobranca = await CobrancaAsync(paciente, Hoje);
        var rota = $"/api/sessoes/{cobranca.SessaoId}";
        var recebimento = await RecebidoAsync(40_00, Em((cobranca, 40_00)), paciente);

        Assert.Equal(40_00, (await _http.GetFromJsonAsync<SessaoResponse>(rota))!.RecebidoCentavos);
        var correcao = await _http.EnviarAsync(HttpMethod.Put, rota, Sessao(paciente, Hoje, valor: 90_00));
        Assert.Equal(HttpStatusCode.Conflict, correcao.StatusCode);
        Assert.Contains("Desfa", await correcao.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await _http.EnviarAsync(HttpMethod.Delete, rota)).StatusCode);

        // desfazer só a aplicação devolve o valor como crédito
        var detalhe = await _http.GetFromJsonAsync<RecebimentoDetalheResponse>($"/api/recebimentos/{recebimento.Id}");
        var alocacao = Assert.Single(detalhe!.Alocacoes);
        Assert.Equal(cobranca.Id, alocacao.Cobranca.Id);
        Assert.Equal(HttpStatusCode.NoContent,
            (await _http.EnviarAsync(HttpMethod.Delete, $"/api/recebimentos/{recebimento.Id}/alocacoes/{alocacao.Id}")).StatusCode);
        Assert.Equal(40_00, (await AbertasAsync(paciente)).CreditoCentavos);

        Assert.Equal(HttpStatusCode.OK, (await _http.EnviarAsync(HttpMethod.Put, rota, Sessao(paciente, Hoje, valor: 90_00))).StatusCode);
        Assert.Equal(90_00, (await VerAsync(cobranca.Id)).ValorCentavos);
        Assert.Equal(HttpStatusCode.NoContent, (await _http.EnviarAsync(HttpMethod.Delete, rota)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"/api/cobrancas/{cobranca.Id}")).StatusCode);
    }

    [Fact]
    public async Task Corrigir_a_sessao_acompanha_na_cobranca_e_respeita_o_vencimento_ajustado()
    {
        var paciente = await PacienteAsync(Modalidade.Particular, 100_00, Periodicidade.Mensal, 31);
        var cobranca = await CobrancaAsync(paciente, Hoje);
        var rota = $"/api/sessoes/{cobranca.SessaoId}";
        async Task<SessaoResponse> Corrigir(SessaoRequest pedido) => await LerAsync<SessaoResponse>(await _http.EnviarAsync(HttpMethod.Put, rota, pedido));

        Assert.Equal(HttpStatusCode.NoContent, (await _http.EnviarAsync(HttpMethod.Put, $"/api/cobrancas/{cobranca.Id}/vencimento",
            new VencimentoRequest { Vencimento = new(2040, 3, 3) })).StatusCode);
        await Corrigir(Sessao(paciente, Hoje, valor: 120_00));
        var ajustada = await VerAsync(cobranca.Id);
        Assert.Equal((120_00, new DateOnly(2040, 3, 3), new DateOnly(2040, 1, 1)), (ajustada.ValorCentavos, ajustada.Vencimento, ajustada.Competencia));

        await Corrigir(Sessao(paciente, new(2039, 12, 28)));
        var movida = await VerAsync(cobranca.Id);
        Assert.Equal((new DateOnly(2040, 1, 31), new DateOnly(2039, 12, 1)), (movida.Vencimento, movida.Competencia));

        Assert.Null((await Corrigir(Sessao(paciente, Hoje, SituacaoDaSessao.FaltaAbonada))).CobrancaId);
        Assert.NotNull((await Corrigir(Sessao(paciente, Hoje))).CobrancaId);
    }

    [Fact]
    public async Task Dia_de_vencimento_do_convenio_vale_so_para_as_proximas_sessoes()
    {
        var paciente = await PacienteAsync(Modalidade.Cabefi, dia: 3); // o dia do paciente não vale no convênio
        var antiga = await CobrancaAsync(paciente, Hoje, TipoDeAtendimento.Regular);
        await LerAsync<VencimentoDoConvenioResponse>(await _http.EnviarAsync(HttpMethod.Put, "/api/valores/vencimentos/Cabefi", new DiaDeVencimentoRequest { Dia = 15 }));
        var nova = await CobrancaAsync(paciente, Hoje, TipoDeAtendimento.Regular);

        Assert.Equal(new(2040, 2, 29), (await VerAsync(antiga.Id)).Vencimento);
        Assert.Equal(new(2040, 2, 15), nova.Vencimento);
        Assert.Equal([new(Modalidade.Cabefi, 15), new(Modalidade.Hospitalar, null)],
            (await _http.GetFromJsonAsync<List<VencimentoDoConvenioResponse>>("/api/valores/vencimentos"))!);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _http.EnviarAsync(HttpMethod.Put, "/api/valores/vencimentos/Social", new DiaDeVencimentoRequest { Dia = 15 })).StatusCode);
    }

    [Theory]
    [InlineData(null, null, "2040-02-29")]
    [InlineData(Periodicidade.Mensal, 5, "2040-02-05")]
    [InlineData(Periodicidade.Mensal, 31, "2040-02-29")]
    [InlineData(Periodicidade.PorSessao, 5, "2040-01-30")]
    [InlineData(Periodicidade.Semanal, null, "2040-02-06")]
    [InlineData(Periodicidade.Quinzenal, null, "2040-02-14")]
    public async Task Vencimento_padrao_e_o_mesmo_na_regra_e_na_atualizacao_do_banco(Periodicidade? periodicidade, int? dia, string esperado)
    {
        var atendimento = new DateOnly(2040, 1, 30);
        Assert.Equal(DateOnly.Parse(esperado), RegrasDeCobranca.Vencimento(atendimento, periodicidade, dia));

        // um banco da fase 3, com uma sessão paga e uma falta abonada, atualizado para a versão atual
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        await using var db = new FinanceiroDbContext(new DbContextOptionsBuilder<FinanceiroDbContext>().UseSqlite(conexao).Options);
        await db.GetService<IMigrator>().MigrateAsync("Sessoes");
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO Pacientes (Id, Nome, NomeBusca, Modalidade, Periodicidade, DiaVencimento, ContratoAssinado, Ativo)
            VALUES (1, 'Fictício', 'ficticio', 'Particular', {periodicidade?.ToString()}, {dia}, 0, 1);
            INSERT INTO Sessoes (PacienteId, Data, Modalidade, Situacao, ValorCentavos, Percentual, BrutoCentavos, DescontoCentavos, LiquidoCentavos)
            VALUES (1, '2040-01-30', 'Particular', 'Presenca', 10000, 0, 10000, 0, 10000),
                   (1, '2040-01-30', 'Particular', 'FaltaAbonada', 10000, 0, 0, 0, 0);
            """);
        await db.Database.MigrateAsync();

        var cobranca = Assert.Single(await db.Cobrancas.ToListAsync());
        Assert.Equal((DateOnly.Parse(esperado), new DateOnly(2040, 1, 1), 100_00L), (cobranca.Vencimento, cobranca.Competencia, cobranca.ValorCentavos));
    }

    [Fact]
    public void Rateio_fecha_a_conta()
    {
        Assert.Equal([100, 50, 0], Rateio.Distribuir(150, [100, 80, 30]));
        Assert.Equal([100, 80], Rateio.Distribuir(500, [100, 80]));
        var parcelas = Rateio.Parcelar(1000_00, 3, new(2040, 1, 31));
        Assert.Equal([333_34, 333_33, 333_33], parcelas.Select(p => p.ValorCentavos!.Value));
        Assert.Equal([new(2040, 1, 31), new(2040, 2, 29), new(2040, 3, 31)], parcelas.Select(p => p.Vencimento!.Value));
    }
}

using System.Net;
using System.Net.Http.Json;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Api.Endpoints;
using ConsultorioFinanceiro.Contratos;
using Microsoft.Extensions.DependencyInjection;

namespace ConsultorioFinanceiro.Tests;

public sealed class SessoesTests : IAsyncLifetime
{
    private const string Rota = "/api/sessoes";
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

    private static PacienteRequest Cadastro(Modalidade modalidade, long? valor = null, string nome = "Paciente Fictício") =>
        new() { Nome = nome, Modalidade = modalidade, ValorCentavos = valor };

    private async Task<int> PacienteAsync(Modalidade modalidade, long? valor = null, string nome = "Paciente Fictício") =>
        (await LerAsync<PacienteResponse>(await _http.GravarAsync("/api/pacientes", Cadastro(modalidade, valor, nome)), HttpStatusCode.Created)).Id;

    private static SessaoRequest Pedido(int paciente, SituacaoDaSessao situacao = SituacaoDaSessao.Presenca,
        TipoDeAtendimento? tipo = null, DateOnly? data = null, long? valor = null) =>
        new() { PacienteId = paciente, Data = data ?? Hoje, Situacao = situacao, Tipo = tipo, ValorCentavos = valor };

    private async Task<SessaoResponse> RegistrarAsync(SessaoRequest pedido) =>
        await LerAsync<SessaoResponse>(await _http.GravarAsync(Rota, pedido), HttpStatusCode.Created);

    private async Task<SessaoResponse> CorrigirAsync(int id, SessaoRequest pedido) =>
        await LerAsync<SessaoResponse>(await _http.EnviarAsync(HttpMethod.Put, $"{Rota}/{id}", pedido));

    private async Task<BuscaDeSessoesResponse> BuscarAsync(BuscarSessoesRequest pedido) =>
        await LerAsync<BuscaDeSessoesResponse>(await _http.GravarAsync($"{Rota}/buscar", pedido));

    private Task<HttpResponseMessage> GuiaAsync(int id, SituacaoDaGuia guia) =>
        _http.EnviarAsync(HttpMethod.Put, $"{Rota}/{id}/guia", new GuiaRequest(guia));

    private Task<HttpResponseMessage> ReajustarAsync(DateOnly desde) => _http.GravarAsync("/api/valores", new NovoValorRequest
    {
        Modalidade = Modalidade.Cabefi,
        Tipo = TipoDeAtendimento.Regular,
        BrutoCentavos = 60_00,
        Percentual = 8_00,
        VigenteDesde = desde,
    });

    private static (long, long, long) Valores(SessaoResponse s) => (s.BrutoCentavos, s.DescontoCentavos, s.LiquidoCentavos);

    [Fact]
    public async Task Sem_login_ninguem_ve_nem_grava_sessoes()
    {
        using var http = _api.NovoAparelho();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync($"{Rota}/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GravarAsync(Rota, Pedido(1))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GravarAsync($"{Rota}/buscar", new BuscarSessoesRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.EnviarAsync(HttpMethod.Delete, $"{Rota}/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/pacientes/recentes")).StatusCode);
    }

    [Theory]
    [InlineData(Modalidade.Cabefi, TipoDeAtendimento.Inicial, 107_00, 8_56, 98_44)]
    [InlineData(Modalidade.Cabefi, TipoDeAtendimento.Regular, 53_50, 4_28, 49_22)]
    [InlineData(Modalidade.Hospitalar, TipoDeAtendimento.GuiaSimples, 33_00, 3_30, 29_70)]
    [InlineData(Modalidade.Hospitalar, TipoDeAtendimento.GuiaDupla, 66_00, 6_60, 59_40)]
    public async Task Presenca_no_convenio_usa_a_tabela(Modalidade modalidade, TipoDeAtendimento tipo, long bruto, long desconto, long liquido)
    {
        // o valor enviado é ignorado: no convênio quem manda é a tabela
        var sessao = await RegistrarAsync(Pedido(await PacienteAsync(modalidade), tipo: tipo, valor: 999_00));
        Assert.Equal((bruto, desconto, liquido), Valores(sessao));
        Assert.Equal(SituacaoDaGuia.AEntregar, sessao.Guia);
        Assert.Equal(1, (await BuscarAsync(new())).Atendimentos); // guia dupla também conta como um
    }

    [Theory]
    [InlineData(Modalidade.Particular, SituacaoDaSessao.Presenca, 150_00, null)]
    [InlineData(Modalidade.Particular, SituacaoDaSessao.FaltaCobrada, 150_00, null)]
    [InlineData(Modalidade.Particular, SituacaoDaSessao.FaltaAbonada, 0, null)]
    [InlineData(Modalidade.Particular, SituacaoDaSessao.Cancelamento, 0, null)]
    [InlineData(Modalidade.Social, SituacaoDaSessao.Presenca, 150_00, null)]
    [InlineData(Modalidade.AvaliacaoNeuropsicologica, SituacaoDaSessao.Presenca, 0, null)]
    [InlineData(Modalidade.Cabefi, SituacaoDaSessao.FaltaCobrada, 0, SituacaoDaGuia.RetidaPorFalta)]
    [InlineData(Modalidade.Cabefi, SituacaoDaSessao.FaltaAbonada, 0, SituacaoDaGuia.RetidaPorFalta)]
    [InlineData(Modalidade.Hospitalar, SituacaoDaSessao.Cancelamento, 0, null)]
    public async Task Cada_situacao_gera_o_valor_e_a_guia_certos(Modalidade modalidade, SituacaoDaSessao situacao, long bruto, SituacaoDaGuia? guia)
    {
        TipoDeAtendimento? tipo = modalidade switch
        {
            Modalidade.Cabefi => TipoDeAtendimento.Regular,
            Modalidade.Hospitalar => TipoDeAtendimento.GuiaSimples,
            _ => null,
        };
        var sessao = await RegistrarAsync(Pedido(await PacienteAsync(modalidade, 150_00), situacao, tipo));
        Assert.Equal((bruto, 0L, bruto), Valores(sessao));
        Assert.Equal(guia, sessao.Guia);
        Assert.Equal(situacao == SituacaoDaSessao.Presenca ? 1 : 0, (await BuscarAsync(new())).Atendimentos);
    }

    [Fact]
    public async Task Reajuste_nao_altera_sessao_antiga_nem_quando_ela_e_corrigida()
    {
        var paciente = await PacienteAsync(Modalidade.Cabefi);
        SessaoRequest Em(DateOnly data, SituacaoDaSessao situacao = SituacaoDaSessao.Presenca) => Pedido(paciente, situacao, TipoDeAtendimento.Regular, data);
        var antiga = await RegistrarAsync(Em(new(2040, 1, 9)));

        await ReajustarAsync(new(2040, 1, 8)); // com início antes da sessão já registrada

        Assert.Equal(antiga, await _http.GetFromJsonAsync<SessaoResponse>($"{Rota}/{antiga.Id}"));
        Assert.Equal((60_00, 4_80, 55_20), Valores(await RegistrarAsync(Em(new(2040, 1, 8)))));
        Assert.Equal((53_50, 4_28, 49_22), Valores(await RegistrarAsync(Em(new(2040, 1, 7))))); // a data decide, não o dia do lançamento

        // corrigir só a situação, ida e volta, preserva o valor da época
        Assert.Equal((0, 0, 0), Valores(await CorrigirAsync(antiga.Id, Em(antiga.Data, SituacaoDaSessao.FaltaAbonada))));
        var devolta = await CorrigirAsync(antiga.Id, Em(antiga.Data));
        Assert.Equal(antiga with { CobrancaId = devolta.CobrancaId }, devolta); // a cobrança saiu com a falta e nasceu de novo
        // mudar a data busca o valor que valia nela
        Assert.Equal(60_00, (await CorrigirAsync(antiga.Id, Em(Hoje))).BrutoCentavos);
    }

    [Fact]
    public async Task Mudar_o_cadastro_nao_altera_sessao_antiga()
    {
        var paciente = await PacienteAsync(Modalidade.Particular, 150_00);
        var antiga = await RegistrarAsync(Pedido(paciente));
        await _http.EnviarAsync(HttpMethod.Put, $"/api/pacientes/{paciente}", Cadastro(Modalidade.Particular, 180_00));

        Assert.Equal(150_00, (await _http.GetFromJsonAsync<SessaoResponse>($"{Rota}/{antiga.Id}"))!.BrutoCentavos);
        Assert.Equal(150_00, (await CorrigirAsync(antiga.Id, Pedido(paciente, data: new(2040, 1, 9)))).BrutoCentavos);
        Assert.Equal(180_00, (await RegistrarAsync(Pedido(paciente))).BrutoCentavos);
        Assert.Equal(120_00, (await RegistrarAsync(Pedido(paciente, valor: 120_00))).BrutoCentavos); // valor combinado só para esta

        // a modalidade registrada também não muda com o cadastro
        await _http.EnviarAsync(HttpMethod.Put, $"/api/pacientes/{paciente}", Cadastro(Modalidade.Cabefi));
        var corrigida = await CorrigirAsync(antiga.Id, Pedido(paciente));
        Assert.Equal((Modalidade.Particular, 150_00L), (corrigida.Modalidade, corrigida.BrutoCentavos));
    }

    [Fact]
    public async Task Guia_so_aceita_o_que_combina_com_a_sessao()
    {
        var paciente = await PacienteAsync(Modalidade.Hospitalar);
        SessaoRequest Com(SituacaoDaSessao situacao) => Pedido(paciente, situacao, TipoDeAtendimento.GuiaSimples);
        var sessao = await RegistrarAsync(Com(SituacaoDaSessao.Presenca));

        Assert.Equal(SituacaoDaGuia.Entregue, (await LerAsync<SessaoResponse>(await GuiaAsync(sessao.Id, SituacaoDaGuia.Entregue))).Guia);
        Assert.Equal(HttpStatusCode.BadRequest, (await GuiaAsync(sessao.Id, SituacaoDaGuia.RetidaPorFalta)).StatusCode);
        Assert.Equal(SituacaoDaGuia.Entregue, (await CorrigirAsync(sessao.Id, Com(SituacaoDaSessao.Presenca))).Guia); // correção não a perde
        Assert.Equal(SituacaoDaGuia.RetidaPorFalta, (await CorrigirAsync(sessao.Id, Com(SituacaoDaSessao.FaltaAbonada))).Guia);
        Assert.Equal(HttpStatusCode.BadRequest, (await GuiaAsync(sessao.Id, SituacaoDaGuia.Faturada)).StatusCode);

        var particular = await RegistrarAsync(Pedido(await PacienteAsync(Modalidade.Particular, 100_00)));
        Assert.Equal(HttpStatusCode.BadRequest, (await GuiaAsync(particular.Id, SituacaoDaGuia.Entregue)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GuiaAsync(999, SituacaoDaGuia.Entregue)).StatusCode);
    }

    [Fact]
    public async Task Recusa_dados_invalidos()
    {
        var particular = await PacienteAsync(Modalidade.Particular, 100_00);
        var cabefi = await PacienteAsync(Modalidade.Cabefi);
        var inativo = await PacienteAsync(Modalidade.Particular, 100_00);
        await _http.EnviarAsync(HttpMethod.Put, $"/api/pacientes/{inativo}/situacao", new SituacaoRequest(false));

        foreach (var (pedido, erro) in new (SessaoRequest, string)[]
        {
            (new(), "Escolha o paciente."),
            (Pedido(999), "Paciente não encontrado."),
            (Pedido(inativo), "inativo"),
            (Pedido(particular, data: Hoje.AddDays(1)), "futuro"),
            (Pedido(particular, data: new(204, 1, 10)), "Confira o ano"),
            (Pedido(particular, tipo: TipoDeAtendimento.Regular), "Só os convênios"),
            (Pedido(particular, valor: -1), "Informe um valor"),
            (Pedido(cabefi), "tipo de atendimento"),
            (Pedido(cabefi, tipo: TipoDeAtendimento.GuiaDupla), "tipo de atendimento"),
        })
        {
            var resposta = await _http.GravarAsync(Rota, pedido);
            Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
            var problema = await resposta.Content.ReadFromJsonAsync<Problema>();
            Assert.Contains(problema!.Errors.Values.SelectMany(e => e), e => e.Contains(erro));
        }

        var sessao = await RegistrarAsync(Pedido(particular));
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.EnviarAsync(HttpMethod.Put, $"{Rota}/{sessao.Id}", Pedido(cabefi))).StatusCode);
        Assert.Equal(1, (await BuscarAsync(new())).Pagina.Total);
    }

    private sealed record Problema(Dictionary<string, string[]> Errors);

    [Fact]
    public async Task Filtra_por_mes_e_soma_so_o_que_foi_filtrado()
    {
        var ana = await PacienteAsync(Modalidade.Particular, 100_00, "Ana Fictícia");
        var bia = await PacienteAsync(Modalidade.Cabefi, nome: "Bia Fictícia");
        await RegistrarAsync(Pedido(ana, data: new(2039, 12, 31)));
        await RegistrarAsync(Pedido(ana, data: new(2040, 1, 1)));
        await RegistrarAsync(Pedido(ana, SituacaoDaSessao.FaltaCobrada, data: new(2040, 1, 2)));
        await RegistrarAsync(Pedido(bia, tipo: TipoDeAtendimento.Regular, data: new(2040, 1, 3)));

        var janeiro = await BuscarAsync(new() { Mes = new(2040, 1, 20) });
        Assert.Equal((3, 2, 253_50L, 249_22L), (janeiro.Pagina.Total, janeiro.Atendimentos, janeiro.BrutoCentavos, janeiro.LiquidoCentavos));
        Assert.Equal(["Bia Fictícia", "Ana Fictícia", "Ana Fictícia"], janeiro.Pagina.Itens.Select(s => s.Paciente)); // mais novas primeiro

        Assert.Equal(1, (await BuscarAsync(new() { Mes = new(2039, 12, 1) })).Pagina.Total);
        Assert.Equal(3, (await BuscarAsync(new() { PacienteId = ana })).Pagina.Total);
        Assert.Equal(1, (await BuscarAsync(new() { Guia = SituacaoDaGuia.AEntregar })).Pagina.Total);
        Assert.Equal(1, (await BuscarAsync(new() { Situacao = SituacaoDaSessao.FaltaCobrada })).Pagina.Total);
        Assert.Equal(1, (await BuscarAsync(new() { Modalidade = Modalidade.Cabefi })).Pagina.Total);
        var vazia = await BuscarAsync(new() { Mes = new(2041, 1, 1) });
        Assert.Equal((0, 0L), (vazia.Pagina.Total, vazia.BrutoCentavos));
    }

    [Fact]
    public async Task Excluir_remove_so_a_sessao()
    {
        var paciente = await PacienteAsync(Modalidade.Particular, 100_00);
        var sessao = await RegistrarAsync(Pedido(paciente));
        Assert.Equal(HttpStatusCode.NoContent, (await _http.EnviarAsync(HttpMethod.Delete, $"{Rota}/{sessao.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.EnviarAsync(HttpMethod.Delete, $"{Rota}/{sessao.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync($"/api/pacientes/{paciente}")).StatusCode);
    }

    [Fact]
    public async Task Recentes_traz_primeiro_quem_teve_sessao_registrada_por_ultimo()
    {
        var a = await PacienteAsync(Modalidade.Particular, 100_00, "Ana");
        var b = await PacienteAsync(Modalidade.Particular, 100_00, "Bia");
        var c = await PacienteAsync(Modalidade.Particular, 100_00, "Caio");
        var inativo = await PacienteAsync(Modalidade.Particular, 100_00, "Davi");
        foreach (var id in new[] { b, inativo, c })
            await RegistrarAsync(Pedido(id));
        await _http.EnviarAsync(HttpMethod.Put, $"/api/pacientes/{inativo}/situacao", new SituacaoRequest(false));

        var recentes = await _http.GetFromJsonAsync<List<PacienteResumo>>("/api/pacientes/recentes");
        Assert.Equal([c, b, a], recentes!.Select(p => p.Id));
    }

    [Fact]
    public async Task Lista_e_dividida_em_paginas_e_o_total_soma_todas()
    {
        var paciente = await PacienteAsync(Modalidade.Particular, 100_00);
        using (var escopo = _api.Services.CreateScope())
        {
            var db = escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>();
            for (var i = 0; i <= SessoesEndpoints.PorPagina; i++)
            {
                var sessao = new Sessao { PacienteId = paciente, Data = Hoje, Modalidade = Modalidade.Particular };
                sessao.Definir(SituacaoDaSessao.Presenca, 100_00, 0);
                db.Sessoes.Add(sessao);
            }
            await db.SaveChangesAsync();
        }
        var segunda = await BuscarAsync(new() { Pagina = 2 });
        Assert.Single(segunda.Pagina.Itens);
        Assert.Equal((2, 31 * 100_00L), (segunda.Pagina.TotalDePaginas, segunda.BrutoCentavos));
    }
}

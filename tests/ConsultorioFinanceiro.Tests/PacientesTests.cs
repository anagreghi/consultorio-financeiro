using System.Net;
using System.Net.Http.Json;
using ConsultorioFinanceiro.Api.Endpoints;
using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Tests;

public sealed class PacientesTests : IAsyncLifetime
{
    private const string Rota = "/api/pacientes";

    private readonly ApiFactory _api = new();
    private HttpClient _http = null!;

    public async Task InitializeAsync() => _http = await _api.NovoAparelho().DentroAsync();

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    private static PacienteRequest Novo(string nome = "Paciente Fictício", Modalidade modalidade = Modalidade.Particular, long? valor = 150_00) =>
        new() { Nome = nome, Modalidade = modalidade, ValorCentavos = valor };

    private async Task<PacienteResponse> CriarAsync(PacienteRequest pedido)
    {
        var resposta = await _http.GravarAsync(Rota, pedido);
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<PacienteResponse>())!;
    }

    private async Task<PaginaResponse<PacienteResumo>> BuscarAsync(BuscarPacientesRequest pedido)
    {
        var resposta = await _http.GravarAsync($"{Rota}/buscar", pedido);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<PaginaResponse<PacienteResumo>>())!;
    }

    private async Task RecusaAsync(PacienteRequest pedido, string erro)
    {
        var resposta = await _http.GravarAsync(Rota, pedido);
        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        var problema = await resposta.Content.ReadFromJsonAsync<Problema>();
        Assert.Contains(erro, problema!.Errors.Values.SelectMany(e => e));
    }

    private sealed record Problema(Dictionary<string, string[]> Errors);

    [Fact]
    public async Task Sem_login_ninguem_ve_nem_grava_pacientes()
    {
        using var http = _api.NovoAparelho();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync($"{Rota}/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GravarAsync($"{Rota}/buscar", new BuscarPacientesRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GravarAsync(Rota, Novo())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.EnviarAsync(HttpMethod.Put, $"{Rota}/1", Novo())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/valores")).StatusCode);
    }

    [Fact]
    public async Task Cadastra_e_altera_todos_os_campos()
    {
        var pedido = Novo("  Ícaro Fictício  ");
        pedido.Contato = "(00) 00000-0000";
        pedido.Forma = FormaDePagamento.Pix;
        pedido.Periodicidade = Periodicidade.Mensal;
        pedido.DiaVencimento = 10;
        pedido.ContratoAssinado = true;
        pedido.ContratoData = new(2040, 1, 10); // hoje, no relógio dos testes
        pedido.Observacoes = "Prefere recibo no fim do mês.";
        var criado = await CriarAsync(pedido);

        var esperado = new PacienteResponse(criado.Id, "Ícaro Fictício", "(00) 00000-0000", Modalidade.Particular, 150_00,
            FormaDePagamento.Pix, Periodicidade.Mensal, 10, true, new(2040, 1, 10), "Prefere recibo no fim do mês.", true);
        Assert.Equal(esperado, criado);
        Assert.Equal(esperado, await _http.GetFromJsonAsync<PacienteResponse>($"{Rota}/{criado.Id}"));

        pedido.ValorCentavos = 180_00;
        pedido.ContratoAssinado = false; // a data deixa de fazer sentido
        var alterado = await (await _http.EnviarAsync(HttpMethod.Put, $"{Rota}/{criado.Id}", pedido)).Content.ReadFromJsonAsync<PacienteResponse>();
        Assert.Equal(esperado with { ValorCentavos = 180_00, ContratoAssinado = false, ContratoData = null }, alterado);
    }

    [Fact]
    public async Task Recusa_dados_invalidos_com_a_mensagem_do_campo()
    {
        await RecusaAsync(new(), "Informe o nome.");
        await RecusaAsync(new() { Nome = "Fulana" }, "Escolha a modalidade.");
        await RecusaAsync(Novo(valor: null), "Informe o valor do atendimento.");
        await RecusaAsync(Novo(valor: -1), "Informe um valor entre R$ 0,00 e R$ 1.000.000,00.");
        await RecusaAsync(new() { Nome = "Fulana", Modalidade = Modalidade.Cabefi, DiaVencimento = 32 }, "O dia de vencimento vai de 1 a 31.");
        await RecusaAsync(new() { Nome = "Fulana", Modalidade = Modalidade.Cabefi, ContratoAssinado = true, ContratoData = new(2040, 1, 11) },
            "A data do contrato não pode ser no futuro.");
        Assert.Equal(0, (await BuscarAsync(new())).Total);
    }

    [Fact]
    public async Task Valor_individual_nao_se_aplica_a_convenio_e_e_opcional_na_avaliacao()
    {
        Assert.Null((await CriarAsync(Novo(modalidade: Modalidade.Cabefi))).ValorCentavos);
        Assert.Null((await CriarAsync(Novo(modalidade: Modalidade.AvaliacaoNeuropsicologica, valor: null))).ValorCentavos);
        Assert.Equal(0, (await CriarAsync(Novo(modalidade: Modalidade.Social, valor: 0))).ValorCentavos);
    }

    [Fact]
    public async Task Busca_ignora_acentos_e_maiusculas_e_combina_filtros()
    {
        await CriarAsync(Novo("José Antônio Fictício"));
        await CriarAsync(Novo("Ângela Exemplo", Modalidade.Cabefi));
        await CriarAsync(Novo("Bruno 100% Teste"));

        // Ângela vem antes de Bruno: o acento não a joga para o fim
        Assert.Equal(["Ângela Exemplo", "Bruno 100% Teste", "José Antônio Fictício"], (await BuscarAsync(new())).Itens.Select(p => p.Nome));
        Assert.Equal("José Antônio Fictício", Assert.Single((await BuscarAsync(new() { Nome = "ANTONIO" })).Itens).Nome);
        Assert.Equal("Ângela Exemplo", Assert.Single((await BuscarAsync(new() { Modalidade = Modalidade.Cabefi })).Itens).Nome);
        Assert.Empty((await BuscarAsync(new() { Nome = "jose", Modalidade = Modalidade.Cabefi })).Itens);
        Assert.Equal("Bruno 100% Teste", Assert.Single((await BuscarAsync(new() { Nome = "%" })).Itens).Nome); // não é curinga
    }

    [Fact]
    public async Task Inativar_tira_dos_ativos_sem_apagar()
    {
        var paciente = await CriarAsync(Novo());
        await _http.EnviarAsync(HttpMethod.Put, $"{Rota}/{paciente.Id}/situacao", new SituacaoRequest(false));

        Assert.Empty((await BuscarAsync(new() { Ativo = true })).Itens);
        Assert.Single((await BuscarAsync(new() { Ativo = false })).Itens);
        // alterar o cadastro não reativa
        await _http.EnviarAsync(HttpMethod.Put, $"{Rota}/{paciente.Id}", Novo("Outro Nome"));
        Assert.False((await _http.GetFromJsonAsync<PacienteResponse>($"{Rota}/{paciente.Id}"))!.Ativo);

        await _http.EnviarAsync(HttpMethod.Put, $"{Rota}/{paciente.Id}/situacao", new SituacaoRequest(true));
        Assert.Single((await BuscarAsync(new() { Ativo = true })).Itens);
        // não existe rota para apagar
        Assert.Equal(HttpStatusCode.NotFound, (await _http.EnviarAsync(HttpMethod.Delete, $"{Rota}/{paciente.Id}")).StatusCode);
    }

    [Fact]
    public async Task Lista_e_dividida_em_paginas()
    {
        for (var i = 0; i <= PacientesEndpoints.PorPagina; i++)
            await CriarAsync(Novo($"Paciente {i:00}"));

        var primeira = await BuscarAsync(new());
        Assert.Equal((PacientesEndpoints.PorPagina, PacientesEndpoints.PorPagina + 1, 2), (primeira.Itens.Count, primeira.Total, primeira.TotalDePaginas));
        Assert.Equal("Paciente 30", Assert.Single((await BuscarAsync(new() { Pagina = 2 })).Itens).Nome);
    }

    [Fact]
    public async Task Paciente_inexistente_responde_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"{Rota}/999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.EnviarAsync(HttpMethod.Put, $"{Rota}/999", Novo())).StatusCode);
    }
}

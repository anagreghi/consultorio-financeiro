using System.Net;
using System.Net.Http.Json;
using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Tests;

public sealed class ValoresTests : IAsyncLifetime
{
    private const string Rota = "/api/valores";

    private readonly ApiFactory _api = new();
    private HttpClient _http = null!;

    public async Task InitializeAsync() => _http = await _api.NovoAparelho().DentroAsync();

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    private async Task<TabelaDeValorResponse> TabelaAsync(TipoDeAtendimento tipo) =>
        (await _http.GetFromJsonAsync<List<TabelaDeValorResponse>>(Rota))!.Single(t => t.Tipo == tipo);

    private static ValorResponse Vigente(TabelaDeValorResponse tabela) => tabela.Historico.Single(v => v.Id == tabela.VigenteId);

    private Task<HttpResponseMessage> ReajustarAsync(DateOnly desde, long bruto = 60_00, Modalidade modalidade = Modalidade.Cabefi) =>
        _http.GravarAsync(Rota, new NovoValorRequest
        {
            Modalidade = modalidade,
            Tipo = TipoDeAtendimento.Regular,
            BrutoCentavos = bruto,
            Percentual = 8_00,
            VigenteDesde = desde,
        });

    [Theory]
    [InlineData(TipoDeAtendimento.Inicial, 107_00, 98_44)]
    [InlineData(TipoDeAtendimento.Regular, 53_50, 49_22)]
    [InlineData(TipoDeAtendimento.GuiaSimples, 33_00, 29_70)]
    [InlineData(TipoDeAtendimento.GuiaDupla, 66_00, 59_40)]
    public async Task Comeca_com_os_valores_informados_pela_cliente(TipoDeAtendimento tipo, long bruto, long liquido)
    {
        var valor = Vigente(await TabelaAsync(tipo));
        Assert.Equal((bruto, liquido), (valor.BrutoCentavos, valor.LiquidoCentavos));
    }

    [Fact]
    public async Task Reajuste_so_vale_a_partir_da_data_e_mantem_o_valor_antigo()
    {
        // hoje é 10/01/2040 no relógio dos testes
        Assert.Equal(HttpStatusCode.Created, (await ReajustarAsync(new(2040, 1, 12))).StatusCode);

        var antes = await TabelaAsync(TipoDeAtendimento.Regular);
        Assert.Equal(53_50, Vigente(antes).BrutoCentavos);
        Assert.Equal([60_00, 53_50], antes.Historico.Select(v => v.BrutoCentavos));

        _api.Relogio.Advance(TimeSpan.FromDays(2));
        await _http.EntrarAsync(ApiFactory.SenhaDefinitiva); // o acesso venceu nesses dois dias
        var depois = await TabelaAsync(TipoDeAtendimento.Regular);
        Assert.Equal((60_00, 55_20), (Vigente(depois).BrutoCentavos, Vigente(depois).LiquidoCentavos));
        Assert.Equal(antes.Historico[1], depois.Historico[1]);
        Assert.Single((await TabelaAsync(TipoDeAtendimento.Inicial)).Historico); // os outros tipos não mudam
    }

    [Fact]
    public async Task Reajuste_precisa_ser_depois_do_mais_recente_e_de_um_tipo_que_existe()
    {
        await ReajustarAsync(new(2040, 2, 1));
        foreach (var desde in new DateOnly[] { new(2040, 2, 1), new(2040, 1, 15) })
        {
            var resposta = await ReajustarAsync(desde);
            Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
            Assert.Contains("01/02/2040", await resposta.Content.ReadAsStringAsync());
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await ReajustarAsync(new(2040, 3, 1), modalidade: Modalidade.Hospitalar)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReajustarAsync(new(2040, 3, 1), bruto: 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GravarAsync(Rota, new NovoValorRequest())).StatusCode);
    }

    [Fact]
    public async Task So_o_reajuste_mais_recente_pode_ser_desfeito()
    {
        await ReajustarAsync(new(2040, 1, 5));
        await ReajustarAsync(new(2040, 1, 8), bruto: 70_00);
        var historico = (await TabelaAsync(TipoDeAtendimento.Regular)).Historico;

        Task<HttpResponseMessage> Desfazer(int id) => _http.EnviarAsync(HttpMethod.Delete, $"{Rota}/{id}");
        Assert.Equal(HttpStatusCode.Conflict, (await Desfazer(historico[1].Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Desfazer(historico[0].Id)).StatusCode);
        Assert.Equal(60_00, Vigente(await TabelaAsync(TipoDeAtendimento.Regular)).BrutoCentavos);
        Assert.Equal(HttpStatusCode.NoContent, (await Desfazer(historico[1].Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Desfazer(historico[2].Id)).StatusCode); // o valor inicial fica
        Assert.Equal(HttpStatusCode.NotFound, (await Desfazer(999)).StatusCode);
    }
}

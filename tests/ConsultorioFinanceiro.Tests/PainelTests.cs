using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace ConsultorioFinanceiro.Tests;

public sealed class PainelTests(ITestOutputHelper saida) : IAsyncLifetime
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

    private async Task<PainelResponse> PainelAsync(string filtro) => (await _http.GetFromJsonAsync<PainelResponse>($"/api/painel?{filtro}"))!;

    /// <summary>Grava direto no banco, para montar anos de histórico sem milhares de chamadas.</summary>
    private async Task GravarAsync(Action<FinanceiroDbContext> montar)
    {
        await using var escopo = _api.Services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>();
        montar(db);
        await db.SaveChangesAsync();
    }

    private static Paciente NovoPaciente(Modalidade modalidade) => new() { Nome = "Paciente Fictício", NomeBusca = "paciente ficticio", Modalidade = modalidade };

    private static Sessao NovaSessao(Paciente paciente, DateOnly data, long valor, long percentual = 0,
        SituacaoDaSessao situacao = SituacaoDaSessao.Presenca, TipoDeAtendimento? tipo = null)
    {
        var sessao = new Sessao { Paciente = paciente, Modalidade = paciente.Modalidade, Data = data, Tipo = tipo };
        sessao.Definir(situacao, valor, percentual);
        if (sessao.LiquidoCentavos > 0)
            sessao.Cobranca = new()
            {
                Paciente = paciente,
                Modalidade = paciente.Modalidade,
                ValorCentavos = sessao.LiquidoCentavos,
                Competencia = RegrasDeCobranca.Competencia(data),
                Vencimento = RegrasDeCobranca.Vencimento(data, null, null),
            };
        return sessao;
    }

    private static Recebimento Pagamento(DateOnly data, long valor, Paciente? paciente, Modalidade? convenio, params (Cobranca, long)[] partes)
    {
        var recebimento = new Recebimento { Data = data, ValorCentavos = valor, Paciente = paciente, Convenio = convenio };
        recebimento.Alocacoes.AddRange(partes.Select(p => new Alocacao { Cobranca = p.Item1, ValorCentavos = p.Item2 }));
        return recebimento;
    }

    private static Cobranca Parcela(Paciente paciente, int numero, DateOnly vencimento, long valor) => new()
    {
        Paciente = paciente,
        Modalidade = paciente.Modalidade,
        Parcela = numero,
        ValorCentavos = valor,
        Vencimento = vencimento,
        Competencia = RegrasDeCobranca.Competencia(vencimento),
    };

    /// <summary>Sessões, faltas, uma avaliação, um depósito parcial do CABEFI e um pagamento antecipado.</summary>
    private Task CenarioAsync() => GravarAsync(db =>
    {
        var particular = NovoPaciente(Modalidade.Particular);
        var cabefi = NovoPaciente(Modalidade.Cabefi);
        var avaliacao = NovoPaciente(Modalidade.AvaliacaoNeuropsicologica);

        var novembro = NovaSessao(particular, new(2039, 11, 10), 200_00); // venceu em 31/12
        var dezembro = NovaSessao(particular, new(2039, 12, 10), 200_00); // vence em 31/01
        var convenio = NovaSessao(cabefi, new(2039, 12, 20), 53_50, 8_00, tipo: TipoDeAtendimento.Regular);
        db.AddRange(novembro, dezembro, convenio,
            NovaSessao(particular, new(2039, 12, 11), 200_00, situacao: SituacaoDaSessao.FaltaCobrada),
            NovaSessao(particular, new(2039, 12, 12), 200_00, situacao: SituacaoDaSessao.FaltaAbonada),
            NovaSessao(cabefi, new(2039, 12, 21), 53_50, 8_00, SituacaoDaSessao.FaltaCobrada, TipoDeAtendimento.Regular),
            NovaSessao(avaliacao, new(2039, 12, 5), 0));

        var contrato = new Avaliacao { Paciente = avaliacao, ValorCentavos = 1500_00 };
        contrato.Parcelas.AddRange([Parcela(avaliacao, 0, new(2039, 12, 5), 500_00), Parcela(avaliacao, 1, Hoje, 600_00), Parcela(avaliacao, 2, new(2040, 8, 10), 400_00)]);
        db.Add(contrato);

        db.AddRange(
            Pagamento(new(2039, 12, 5), 500_00, avaliacao, null, (contrato.Parcelas[0], 500_00)),
            Pagamento(new(2040, 1, 5), 250_00, particular, null, (dezembro.Cobranca!, 200_00)), // sobram 50 de crédito
            Pagamento(new(2040, 1, 6), 30_00, null, Modalidade.Cabefi, (convenio.Cobranca!, 30_00)));
    });

    [Fact]
    public async Task Mes_separa_producao_de_recebimento()
    {
        await CenarioAsync();

        var dezembro = await PainelAsync("ano=2039&mes=12");
        // presenças: particular, CABEFI e avaliação. A falta cobrada do particular soma valor, mas não atendimento
        Assert.Equal(new(3, 200_00 + 200_00 + 53_50 + 500_00, 200_00 + 200_00 + 49_22 + 500_00, 500_00), dezembro.Periodo);

        var janeiro = await PainelAsync("ano=2040&mes=1");
        Assert.Equal(new(0, 600_00, 600_00, 280_00), janeiro.Periodo); // a parcela que vence no mês; o recebido é de dezembro e de crédito
    }

    [Fact]
    public async Task Pendente_atraso_e_previsao_sao_vistos_de_hoje()
    {
        await CenarioAsync();

        var aReceber = (await PainelAsync("ano=2039&mes=12")).AReceber;
        Assert.Equal(200_00, aReceber.EmAtrasoCentavos); // só a de novembro: a parcela que vence hoje está no prazo
        Assert.Equal(600_00 + 200_00 + 19_22 + 400_00, aReceber.PendenteCentavos);
        Assert.Equal([new DateOnly(2040, 1, 1), new(2040, 2, 1), new(2040, 3, 1), new(2040, 4, 1), new(2040, 5, 1), new(2040, 6, 1)], aReceber.Previsao.Select(p => p.Mes));
        Assert.Equal([600_00 + 200_00 + 19_22, 0, 0, 0, 0, 0], aReceber.Previsao.Select(p => p.ValorCentavos));
        Assert.Equal(400_00, aReceber.DepoisCentavos); // agosto
    }

    [Fact]
    public async Task Modalidades_meses_e_anos_fecham_com_o_total()
    {
        await CenarioAsync();

        var ano = await PainelAsync("ano=2039");
        Assert.Equal(new(4, 1153_50, 1149_22, 500_00), ano.Periodo);
        Assert.Equal(new(1, 53_50, 49_22, 0), ano.Modalidades.Single(m => m.Modalidade == Modalidade.Cabefi).Totais);
        Assert.Equal(new(2, 600_00, 600_00, 0), ano.Modalidades.Single(m => m.Modalidade == Modalidade.Particular).Totais);
        Assert.Equal(ano.Periodo, Somar(ano.Modalidades.Select(m => m.Totais)));
        Assert.Equal(12, ano.Meses.Count);
        Assert.Equal(ano.Periodo, Somar(ano.Meses.Select(m => m.Totais)));
        Assert.Equal([2039, 2040], ano.Anos.Select(a => a.Inicio.Year));
        Assert.Equal(ano.Periodo, ano.Anos[0].Totais);

        // a soma dos filtros de modalidade é o total, inclusive do crédito
        var filtrados = new List<TotaisDoPeriodo>();
        foreach (var modalidade in Enum.GetValues<Modalidade>())
            filtrados.Add((await PainelAsync($"ano=2040&modalidade={modalidade}")).Periodo);
        Assert.Equal((await PainelAsync("ano=2040")).Periodo, Somar(filtrados));
        Assert.Equal(250_00, filtrados[(int)Modalidade.Particular].RecebidoCentavos);
        Assert.Equal(19_22, (await PainelAsync("ano=2040&modalidade=Cabefi")).AReceber.PendenteCentavos);
    }

    private static TotaisDoPeriodo Somar(IEnumerable<TotaisDoPeriodo> totais) => totais.Aggregate((a, b) =>
        new(a.Atendimentos + b.Atendimentos, a.BrutoCentavos + b.BrutoCentavos, a.LiquidoCentavos + b.LiquidoCentavos, a.RecebidoCentavos + b.RecebidoCentavos));

    [Fact]
    public async Task Sem_registros_o_painel_vem_zerado()
    {
        var painel = await PainelAsync("ano=2040&mes=1");
        Assert.Equal(new(0, 0, 0, 0), painel.Periodo);
        Assert.Equal((0, 0), (painel.AReceber.PendenteCentavos, painel.AReceber.EmAtrasoCentavos));
        Assert.Equal(2040, Assert.Single(painel.Anos).Inicio.Year);
    }

    [Fact]
    public async Task Exige_login_e_recusa_filtro_invalido()
    {
        using var fora = _api.NovoAparelho();
        Assert.Equal(HttpStatusCode.Unauthorized, (await fora.GetAsync("/api/painel?ano=2040")).StatusCode);
        foreach (var filtro in new[] { "", "ano=1900", "ano=2040&mes=13", "ano=2040&modalidade=Outra", "ano=2040&modalidade=99" })
            Assert.Equal(HttpStatusCode.BadRequest, (await _http.GetAsync($"/api/painel?{filtro}")).StatusCode);
    }

    [Fact]
    public async Task Cinco_anos_com_3000_sessoes_por_ano_carregam_sem_demora()
    {
        const int porAno = 3000;
        await GravarAsync(db =>
        {
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            var pacientes = Enumerable.Range(0, 60).Select(i => NovoPaciente(i % 3 == 0 ? Modalidade.Cabefi : Modalidade.Particular)).ToList();
            db.AddRange(pacientes);
            for (var i = 0; i < 5 * porAno; i++)
            {
                var paciente = pacientes[i % 60];
                var ehCabefi = paciente.Modalidade == Modalidade.Cabefi;
                var sessao = NovaSessao(paciente, new DateOnly(2035, 1, 1).AddYears(i / porAno).AddDays(i % porAno * 364 / porAno),
                    ehCabefi ? 53_50 : 200_00, ehCabefi ? 8_00 : 0, tipo: ehCabefi ? TipoDeAtendimento.Regular : null);
                db.Add(sessao);
                if (sessao.Data.Year < 2039)
                    db.Add(Pagamento(sessao.Cobranca!.Vencimento, sessao.LiquidoCentavos, ehCabefi ? null : paciente,
                        ehCabefi ? Modalidade.Cabefi : null, (sessao.Cobranca, sessao.LiquidoCentavos)));
            }
        });

        await PainelAsync("ano=2039"); // a primeira chamada também prepara o sistema
        var relogio = Stopwatch.StartNew();
        var painel = await PainelAsync("ano=2039");
        relogio.Stop();
        saida.WriteLine($"Painel com {5 * porAno} sessões: {relogio.ElapsedMilliseconds} ms");

        Assert.Equal(new(porAno, 1000 * 53_50 + 2000 * 200_00, 1000 * 49_22 + 2000 * 200_00, painel.Meses[0].Totais.RecebidoCentavos), painel.Periodo);
        Assert.All(painel.Anos.Take(5), a => Assert.Equal(porAno, a.Totais.Atendimentos));
        Assert.Equal(painel.Periodo.LiquidoCentavos, painel.AReceber.PendenteCentavos + painel.AReceber.EmAtrasoCentavos);
        Assert.True(relogio.ElapsedMilliseconds < 2000, $"Demorou {relogio.ElapsedMilliseconds} ms."); // folga para máquinas lentas
    }
}

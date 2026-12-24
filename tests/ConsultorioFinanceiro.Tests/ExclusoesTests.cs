using System.Net;
using System.Net.Http.Json;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConsultorioFinanceiro.Tests;

/// <summary>Excluir é ação sensível: pede a identidade confirmada há pouco e fica no registro de segurança.</summary>
public sealed class ExclusoesTests : IAsyncLifetime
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

    private sealed record Problema(string? Type);

    private async Task<int> SessaoAsync()
    {
        var paciente = await _http.GravarAsync("/api/pacientes",
            new PacienteRequest { Nome = "Paciente Fictício", Modalidade = Modalidade.Particular, ValorCentavos = 150_00 });
        Assert.Equal(HttpStatusCode.Created, paciente.StatusCode);
        var pacienteId = (await paciente.Content.ReadFromJsonAsync<PacienteResponse>())!.Id;

        var sessao = await _http.GravarAsync("/api/sessoes",
            new SessaoRequest { PacienteId = pacienteId, Data = Hoje, Situacao = SituacaoDaSessao.Presenca });
        Assert.Equal(HttpStatusCode.Created, sessao.StatusCode);
        return (await sessao.Content.ReadFromJsonAsync<SessaoResponse>())!.Id;
    }

    [Fact]
    public void Toda_rota_que_exclui_exige_autenticacao_recente()
    {
        var exclusoes = _api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(HttpMethods.Delete) == true)
            .ToList();

        // passkey, valor, sessão, avaliação, recebimento e pagamento aplicado numa cobrança
        Assert.True(exclusoes.Count >= 6, $"só {exclusoes.Count} rotas DELETE encontradas");
        foreach (var rota in exclusoes)
            Assert.True(rota.Metadata.GetMetadata<AutenticacaoRecenteExigida>() is not null,
                $"{rota.RoutePattern.RawText} exclui sem pedir a identidade confirmada");
    }

    [Fact]
    public async Task Excluir_sessao_pede_reautenticacao_e_fica_no_registro()
    {
        var id = await SessaoAsync();
        _api.Relogio.Advance(ConfiguracaoDeAcesso.JanelaDeReautenticacao + TimeSpan.FromMinutes(1));

        var recusada = await _http.ApagarAsync($"/api/sessoes/{id}");
        Assert.Equal(HttpStatusCode.Forbidden, recusada.StatusCode);
        Assert.Equal(TiposDeProblema.ReautenticacaoNecessaria, (await recusada.Content.ReadFromJsonAsync<Problema>())!.Type);
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync($"/api/sessoes/{id}")).StatusCode); // nada foi apagado

        Assert.Equal(HttpStatusCode.NoContent, (await _http.ReautenticarAsync(ApiFactory.SenhaDefinitiva)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _http.ApagarAsync($"/api/sessoes/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"/api/sessoes/{id}")).StatusCode);

        using var escopo = _api.Services.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>();
        var exclusao = Assert.Single(await db.EventosDeSeguranca.Where(e => e.Tipo == TiposDeEvento.Exclusao).ToListAsync());
        Assert.Equal($"sessao id={id}", exclusao.Detalhe);
        Assert.NotNull(exclusao.UsuariaId);
        Assert.DoesNotContain("Fictício", exclusao.Detalhe); // nada do paciente no registro
        Assert.True((await escopo.ServiceProvider.GetRequiredService<RegistroDeSeguranca>().VerificarAsync()).Integro);
    }

    [Fact]
    public async Task Exclusao_que_falha_nao_vai_para_o_registro()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _http.ApagarAsync("/api/sessoes/999999")).StatusCode);

        using var escopo = _api.Services.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>();
        Assert.False(await db.EventosDeSeguranca.AnyAsync(e => e.Tipo == TiposDeEvento.Exclusao));
    }
}

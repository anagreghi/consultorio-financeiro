using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConsultorioFinanceiro.Tests;

public sealed class RegistroDeSegurancaTests : IDisposable
{
    private readonly ApiFactory _api = new();
    private readonly HttpClient _http;

    public RegistroDeSegurancaTests() => _http = _api.NovoAparelho();

    public void Dispose() => _api.Dispose();

    private async Task GerarEventosAsync()
    {
        await _http.EntrarAsync("senha-errada-de-proposito");
        await _http.EntrarAsync(ApiFactory.SenhaInicial, "usuario.que.nao.existe");
        await _http.EntrarAsync(ApiFactory.SenhaInicial);
        await _http.TrocarSenhaAsync(ApiFactory.SenhaInicial, ApiFactory.SenhaDefinitiva);
        await _http.GravarAsync("/api/acesso/sair");
        await _http.EntrarAsync(ApiFactory.SenhaDefinitiva);
        await _http.GravarAsync("/api/acesso/sair-de-todos");
    }

    private async Task<T> ComBancoAsync<T>(Func<FinanceiroDbContext, Task<T>> acao)
    {
        using var escopo = _api.Services.CreateScope();
        return await acao(escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>());
    }

    private async Task<ResultadoDaVerificacao> VerificarAsync()
    {
        using var escopo = _api.Services.CreateScope();
        return await escopo.ServiceProvider.GetRequiredService<RegistroDeSeguranca>().VerificarAsync();
    }

    [Fact]
    public async Task Eventos_de_seguranca_ficam_registrados_em_corrente_integra()
    {
        await GerarEventosAsync();
        var eventos = await ComBancoAsync(db => db.EventosDeSeguranca.OrderBy(e => e.Sequencia).ToListAsync());
        Assert.Equal(
            [TiposDeEvento.EntradaFalhou, TiposDeEvento.EntradaFalhou, TiposDeEvento.EntradaOk, TiposDeEvento.SenhaTrocada,
             TiposDeEvento.Saida, TiposDeEvento.EntradaOk, TiposDeEvento.SaidaDeTodos],
            eventos.Select(e => e.Tipo));
        Assert.Equal(RegistroDeSeguranca.HashInicial, eventos[0].HashAnterior);
        for (var i = 1; i < eventos.Count; i++)
            Assert.Equal(eventos[i - 1].Hash, eventos[i].HashAnterior);

        var verificacao = await VerificarAsync();
        Assert.True(verificacao.Integro);
        Assert.Equal(eventos.Count, verificacao.Total);

        var saida = new StringWriter();
        Assert.Equal(0, await ComandoVerificarRegistro.ExecutarAsync(_api.Services, saida));
    }

    [Fact]
    public async Task Registro_nao_guarda_senha_nem_o_usuario_digitado_errado()
    {
        await GerarEventosAsync();
        var texto = string.Join('\n', await ComBancoAsync(db => db.EventosDeSeguranca
            .Select(e => e.Tipo + "|" + e.Detalhe + "|" + e.Ip + "|" + e.Hash).ToListAsync()));
        foreach (var segredo in new[] { "senha-errada-de-proposito", ApiFactory.SenhaInicial, ApiFactory.SenhaDefinitiva, "usuario.que.nao.existe" })
            Assert.DoesNotContain(segredo, texto);
    }

    [Fact]
    public async Task Banco_recusa_alterar_ou_apagar_eventos()
    {
        await GerarEventosAsync();
        await Assert.ThrowsAsync<SqliteException>(() => ComBancoAsync(db =>
            db.Database.ExecuteSqlRawAsync("UPDATE EventosDeSeguranca SET Tipo = 'nada' WHERE Sequencia = 1")));
        await Assert.ThrowsAsync<SqliteException>(() => ComBancoAsync(db =>
            db.Database.ExecuteSqlRawAsync("DELETE FROM EventosDeSeguranca WHERE Sequencia = 2")));
        Assert.True((await VerificarAsync()).Integro);
    }

    [Theory]
    [InlineData("UPDATE EventosDeSeguranca SET Detalhe = 'adulterado' WHERE Sequencia = 3", 3)]
    [InlineData("DELETE FROM EventosDeSeguranca WHERE Sequencia = 2", 2)]
    public async Task Alteracao_por_fora_e_detectada_na_verificacao(string adulteracao, long primeiraFalha)
    {
        await GerarEventosAsync();
        // quem tem acesso ao arquivo do banco pode tirar os gatilhos; a corrente denuncia mesmo assim
        await ComBancoAsync(async db =>
        {
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER EventosDeSeguranca_SemAlteracao");
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER EventosDeSeguranca_SemExclusao");
            return await db.Database.ExecuteSqlRawAsync(adulteracao);
        });

        var verificacao = await VerificarAsync();
        Assert.False(verificacao.Integro);
        Assert.Equal(primeiraFalha, verificacao.PrimeiraFalha);
        Assert.Equal(2, await ComandoVerificarRegistro.ExecutarAsync(_api.Services, new StringWriter()));
    }
}

using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using ConsultorioFinanceiro.Web.Services;
using Microsoft.Extensions.Time.Testing;

namespace ConsultorioFinanceiro.Tests;

public sealed class CalculoTests
{
    [Theory]
    [InlineData(107_00, 8_00, 8_56, 98_44)] // CABEFI, atendimento inicial
    [InlineData(53_50, 8_00, 4_28, 49_22)] // CABEFI, atendimento regular
    [InlineData(33_00, 10_00, 3_30, 29_70)] // Hospitalar, guia simples
    [InlineData(66_00, 10_00, 6_60, 59_40)] // Hospitalar, guia dupla
    [InlineData(10, 5_00, 1, 9)] // meio centavo arredonda para cima
    [InlineData(9, 5_00, 0, 9)]
    [InlineData(150_00, 0, 0, 150_00)]
    [InlineData(150_00, 100_00, 150_00, 0)]
    public void Calcula_desconto_e_liquido(long bruto, long percentual, long desconto, long liquido) =>
        Assert.Equal(new ValorCalculado(bruto, percentual, desconto, liquido), CalculoDeValor.Calcular(bruto, percentual));

    [Fact]
    public void A_regra_vale_a_partir_do_dia_de_inicio()
    {
        RegraDeValor antiga = new() { Id = 1, VigenteDesde = new(2000, 1, 1) }, nova = new() { Id = 2, VigenteDesde = new(2040, 2, 1) };
        RegraDeValor[] regras = [nova, antiga];

        Assert.Same(antiga, Em(new(2040, 1, 31)));
        Assert.Same(nova, Em(new(2040, 2, 1)));
        Assert.Null(Em(new(1999, 12, 31)));

        RegraDeValor? Em(DateOnly data) => Vigencia.Em(data, regras, r => r.VigenteDesde);
    }

    [Fact]
    public void Hoje_segue_o_fuso_do_consultorio()
    {
        // 1h da manhã do dia 1º em UTC ainda é 22h do dia 31 em São Paulo
        var relogio = new FakeTimeProvider(new(2040, 2, 1, 1, 0, 0, TimeSpan.Zero));
        Assert.Equal(new DateOnly(2040, 1, 31), new Calendario(relogio).Hoje);
    }

    [Theory]
    [InlineData("150", 150_00L)]
    [InlineData("1500,5", 1500_50L)]
    [InlineData("R$ 1.500,50", 1500_50L)]
    [InlineData("150.50", 150_50L)]
    [InlineData("1.500", 1500_00L)]
    [InlineData("8,5%", 8_50L)]
    [InlineData("", null)]
    [InlineData("-5", null)]
    [InlineData("1,234", null)]
    [InlineData("1.50,00", null)]
    [InlineData("99999999999999999999", null)]
    public void Le_valores_digitados(string texto, long? esperado) => Assert.Equal(esperado, Formatos.LerCentesimos(texto));

    [Fact]
    public void Formata_em_portugues()
    {
        Assert.Equal("R$ 0,05", Formatos.Moeda(5));
        Assert.Equal("R$ 1.234.567,80", Formatos.Moeda(1_234_567_80));
        Assert.Equal("-R$ 10,00", Formatos.Moeda(-10_00));
        Assert.Equal(["8%", "8,5%", "10%", "0%"], new long[] { 8_00, 8_50, 10_00, 0 }.Select(Formatos.Percentual));
        Assert.Equal("05/01/2040", Formatos.Data(new(2040, 1, 5)));
    }
}

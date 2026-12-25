using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Web.Services;

/// <summary>Eixo de valores com marcas redondas, a partir do zero.</summary>
public static class Escala
{
    /// <summary>De três a seis marcas em centavos, de 0 até cobrir o maior valor. Passos de 1, 2 ou 5 vezes uma potência de 10.</summary>
    public static IReadOnlyList<long> Marcas(long maior)
    {
        var alvo = Math.Max(maior, 100_00);
        var potencia = 1_00L;
        while (true)
        {
            foreach (var passo in new[] { potencia, 2 * potencia, 5 * potencia })
            {
                var quantas = (alvo + passo - 1) / passo;
                if (quantas <= 5)
                    return [.. Enumerable.Range(0, (int)quantas + 1).Select(i => i * passo)];
            }
            potencia *= 10;
        }
    }

    /// <summary>Ex.: "500", "2 mil", "1,5 mi". O gráfico diz que são reais.</summary>
    public static string Curto(long centavos) => (centavos / 100) switch
    {
        >= 1_000_000 => Formatos.PercentualSemSinal(centavos / 1_000_000) + " mi",
        >= 1_000 => Formatos.PercentualSemSinal(centavos / 1_000) + " mil",
        var reais => reais.ToString(),
    };
}

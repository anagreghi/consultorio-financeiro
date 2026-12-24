namespace ConsultorioFinanceiro.Contratos;

/// <summary>Dinheiro em centavos e percentual em centésimos (8% = 800), sempre inteiros.</summary>
public readonly record struct ValorCalculado(long Bruto, long Percentual, long Desconto, long Liquido);

/// <summary>O único lugar que calcula e arredonda desconto. A API grava o resultado e a tela só o mostra.</summary>
public static class CalculoDeValor
{
    public const long PercentualMaximo = 100_00;

    /// <summary>Arredonda o desconto para o centavo mais próximo, com meio centavo para cima.</summary>
    public static ValorCalculado Calcular(long bruto, long percentual)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bruto);
        ArgumentOutOfRangeException.ThrowIfNegative(percentual);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percentual, PercentualMaximo);
        var desconto = (bruto * percentual + PercentualMaximo / 2) / PercentualMaximo;
        return new(bruto, percentual, desconto, bruto - desconto);
    }
}

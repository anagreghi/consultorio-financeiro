namespace ConsultorioFinanceiro.Contratos;

/// <summary>"Hoje" no consultório, qualquer que seja o fuso do servidor ou do aparelho.</summary>
public sealed class Calendario(TimeProvider relogio)
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public DateOnly Hoje => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), Fuso).DateTime);
}

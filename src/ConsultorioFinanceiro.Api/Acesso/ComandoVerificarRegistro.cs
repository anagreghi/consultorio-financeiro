namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>
/// Confere a corrente de hashes do registro de segurança:
/// <c>dotnet ConsultorioFinanceiro.Api.dll verificar-registro</c>.
/// </summary>
public static class ComandoVerificarRegistro
{
    public const string Nome = "verificar-registro";

    /// <returns>0 se a corrente estiver íntegra; 2 se não.</returns>
    public static async Task<int> ExecutarAsync(IServiceProvider servicos, TextWriter saida)
    {
        await using var escopo = servicos.CreateAsyncScope();
        var resultado = await escopo.ServiceProvider.GetRequiredService<RegistroDeSeguranca>().VerificarAsync();
        if (resultado.Integro)
        {
            await saida.WriteLineAsync($"Registro de segurança íntegro: {resultado.Total} eventos.");
            return 0;
        }
        await saida.WriteLineAsync($"Registro de segurança ALTERADO: o evento {resultado.PrimeiraFalha} não confere com a corrente.");
        return 2;
    }
}

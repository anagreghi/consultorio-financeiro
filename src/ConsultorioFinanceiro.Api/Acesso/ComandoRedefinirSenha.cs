namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>
/// Saída para senha esquecida: <c>dotnet ConsultorioFinanceiro.Api.dll redefinir-senha</c>, executado por quem
/// administra a hospedagem. Não existe rota nem tela para isso.
/// </summary>
public static class ComandoRedefinirSenha
{
    public const string Nome = "redefinir-senha";

    /// <returns>Código de saída do processo.</returns>
    public static async Task<int> ExecutarAsync(IServiceProvider servicos, TextWriter saida)
    {
        await using var escopo = servicos.CreateAsyncScope();
        if (await escopo.ServiceProvider.GetRequiredService<ServicoDeAcesso>().RedefinirAsync() is not var (usuario, senha))
        {
            await saida.WriteLineAsync("Ainda não há usuária cadastrada. Configure Acesso__UsuarioInicial e Acesso__SenhaInicial e inicie o sistema.");
            return 1;
        }
        await saida.WriteLineAsync($"Usuário: {usuario}");
        await saida.WriteLineAsync($"Senha provisória: {senha}");
        await saida.WriteLineAsync("Os acessos abertos foram encerrados. A troca da senha é obrigatória na próxima entrada.");
        return 0;
    }
}

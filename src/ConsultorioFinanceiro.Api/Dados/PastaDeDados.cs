namespace ConsultorioFinanceiro.Api.Dados;

/// <summary>
/// Tudo o que precisa sobreviver a um reinício fica em uma só pasta: o banco e as chaves que protegem o login.
/// Em produção ela é o disco persistente.
/// </summary>
public sealed class PastaDeDados
{
    public PastaDeDados(string raiz)
    {
        Raiz = Path.GetFullPath(raiz);
        Directory.CreateDirectory(Chaves);
    }

    public string Raiz { get; }
    public string Chaves => Path.Combine(Raiz, "chaves");
    public string ConexaoDoBanco => $"Data Source={Path.Combine(Raiz, "financeiro.db")}";
}

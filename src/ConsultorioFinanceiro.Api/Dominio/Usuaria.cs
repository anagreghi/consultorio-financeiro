namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>A dona do consultório: o sistema é de uso individual.</summary>
public sealed class Usuaria
{
    public int Id { get; set; }
    public required string Usuario { get; set; }
    public required string SenhaHash { get; set; }

    /// <summary>Senha inicial ou redefinida: precisa ser trocada antes de usar o sistema.</summary>
    public bool DeveTrocarSenha { get; set; }

    /// <summary>Muda junto com a senha. O cookie guarda uma cópia, então trocar a senha encerra os outros acessos.</summary>
    public required string Selo { get; set; }

    public DateTime CriadaEmUtc { get; set; }
    public DateTime SenhaAlteradaEmUtc { get; set; }
}

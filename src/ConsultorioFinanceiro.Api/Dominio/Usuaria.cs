namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>A dona do consultório: o sistema é de uso individual.</summary>
public sealed class Usuaria
{
    public int Id { get; set; }
    public required string Usuario { get; set; }
    public required string SenhaHash { get; set; }

    /// <summary>Senha inicial ou redefinida: precisa ser trocada antes de usar o sistema.</summary>
    public bool DeveTrocarSenha { get; set; }

    /// <summary>
    /// Muda junto com a senha e em "encerrar todas as sessões". O cookie guarda uma cópia, então a mudança encerra os
    /// acessos abertos.
    /// </summary>
    public required string Selo { get; set; }

    /// <summary>Senhas erradas seguidas, desde o último acerto ou bloqueio.</summary>
    public int FalhasSeguidas { get; set; }

    public DateTime? UltimaFalhaUtc { get; set; }

    /// <summary>Enquanto estiver no futuro, a senha não é aceita, nem a certa. A passkey continua funcionando.</summary>
    public DateTime? BloqueadaAteUtc { get; set; }

    /// <summary>Identificador aleatório usado nas passkeys (user handle do WebAuthn). Não revela o usuário.</summary>
    public byte[]? IdWebAuthn { get; set; }

    public List<Passkey> Passkeys { get; } = [];

    public DateTime CriadaEmUtc { get; set; }
    public DateTime SenhaAlteradaEmUtc { get; set; }
}

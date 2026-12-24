namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>
/// Chave de acesso (WebAuthn/FIDO2) cadastrada pela usuária. O servidor guarda só a chave pública: a privada nunca
/// sai do aparelho ou do gerenciador de senhas.
/// </summary>
public sealed class Passkey
{
    public int Id { get; set; }
    public int UsuariaId { get; set; }
    public Usuaria? Usuaria { get; set; }

    /// <summary>Nome dado pela usuária, como "celular" ou "notebook".</summary>
    public required string Nome { get; set; }

    public required byte[] IdDaCredencial { get; set; }
    public required byte[] ChavePublica { get; set; }

    /// <summary>Contador de assinaturas do autenticador; se voltar para trás, a chave pode ter sido clonada.</summary>
    public uint Contador { get; set; }

    /// <summary>Como o navegador alcança o autenticador (internal, hybrid, usb...), separado por vírgula.</summary>
    public string? Transportes { get; set; }

    /// <summary>Verdadeiro quando a passkey tem cópia sincronizada na nuvem do fabricante.</summary>
    public bool Sincronizada { get; set; }

    public DateTime CriadaEmUtc { get; set; }
    public DateTime? UsadaEmUtc { get; set; }
}

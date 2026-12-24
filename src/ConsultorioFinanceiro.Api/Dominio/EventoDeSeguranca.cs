namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>
/// Registro só-inclusão de um evento de segurança. Cada registro guarda o hash do anterior, então apagar ou alterar
/// um deles quebra a corrente. Nunca guarda senha, token, CPF nem o usuário digitado numa tentativa errada.
/// </summary>
public sealed class EventoDeSeguranca
{
    public long Id { get; set; }

    /// <summary>Posição na corrente, começando em 1, sem buracos.</summary>
    public long Sequencia { get; set; }

    public DateTime OcorridoEmUtc { get; set; }
    public required string Tipo { get; set; }
    public int? UsuariaId { get; set; }
    public string? Ip { get; set; }
    public string? Detalhe { get; set; }

    /// <summary>SHA-256 (hex) do registro anterior; zeros no primeiro.</summary>
    public required string HashAnterior { get; set; }

    /// <summary>SHA-256 (hex) de <see cref="HashAnterior"/> mais o conteúdo canônico deste registro.</summary>
    public required string Hash { get; set; }
}

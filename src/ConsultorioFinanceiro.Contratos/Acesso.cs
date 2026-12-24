using System.ComponentModel.DataAnnotations;

namespace ConsultorioFinanceiro.Contratos;

public sealed class EntrarRequest
{
    [Required(ErrorMessage = "Informe o usuário.")]
    [StringLength(50, ErrorMessage = "O usuário tem no máximo 50 caracteres.")]
    public string? Usuario { get; set; }

    [Required(ErrorMessage = "Informe a senha.")]
    [StringLength(RegrasDeSenha.Maximo, ErrorMessage = "A senha tem no máximo 200 caracteres.")]
    public string? Senha { get; set; }
}

public sealed class TrocarSenhaRequest
{
    [Required(ErrorMessage = "Informe a senha atual.")]
    [StringLength(RegrasDeSenha.Maximo, ErrorMessage = "A senha tem no máximo 200 caracteres.")]
    public string? SenhaAtual { get; set; }

    [Required(ErrorMessage = "Informe a nova senha.")]
    [StringLength(RegrasDeSenha.Maximo, MinimumLength = RegrasDeSenha.Minimo,
        ErrorMessage = "A nova senha precisa ter de 10 a 200 caracteres.")]
    public string? NovaSenha { get; set; }
}

public static class RegrasDeSenha
{
    public const int Minimo = 10;
    public const int Maximo = 200;
}

/// <param name="DeveTrocarSenha">Verdadeiro enquanto a senha for a inicial ou uma redefinida: só a troca é permitida.</param>
public sealed record AcessoResponse(string Usuario, bool DeveTrocarSenha);

/// <summary>Token antifalsificação, enviado no cabeçalho <see cref="Cabecalho"/> de toda chamada que grava.</summary>
public sealed record TokenResponse(string Token)
{
    public const string Cabecalho = "X-CSRF-TOKEN";
}

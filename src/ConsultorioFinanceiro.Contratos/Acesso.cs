using System.ComponentModel.DataAnnotations;

namespace ConsultorioFinanceiro.Contratos;

public sealed class EntrarRequest
{
    [Required(ErrorMessage = "Informe o usuário.")]
    [StringLength(50, ErrorMessage = "O usuário tem no máximo 50 caracteres.")]
    public string? Usuario { get; set; }

    [Required(ErrorMessage = "Informe a senha.")]
    [StringLength(RegrasDeSenha.Maximo, ErrorMessage = "A senha tem no máximo 128 caracteres.")]
    public string? Senha { get; set; }
}

public sealed class TrocarSenhaRequest
{
    [Required(ErrorMessage = "Informe a senha atual.")]
    [StringLength(RegrasDeSenha.Maximo, ErrorMessage = "A senha tem no máximo 128 caracteres.")]
    public string? SenhaAtual { get; set; }

    [Required(ErrorMessage = "Informe a nova senha.")]
    [StringLength(RegrasDeSenha.Maximo, MinimumLength = RegrasDeSenha.Minimo,
        ErrorMessage = "A nova senha precisa ter de 15 a 128 caracteres.")]
    public string? NovaSenha { get; set; }
}

/// <summary>Confirma a identidade com a senha antes de uma ação sensível.</summary>
public sealed class ReautenticarRequest
{
    [Required(ErrorMessage = "Informe a senha.")]
    [StringLength(RegrasDeSenha.Maximo, ErrorMessage = "A senha tem no máximo 128 caracteres.")]
    public string? Senha { get; set; }
}

/// <summary>
/// Sem regras de composição (maiúscula, número, símbolo) e sem troca periódica: o que protege é o tamanho e a
/// conferência contra senhas vazadas (NIST SP 800-63B-4).
/// </summary>
public static class RegrasDeSenha
{
    public const int Minimo = 15;
    public const int Maximo = 128;
}

/// <param name="DeveTrocarSenha">Verdadeiro enquanto a senha for a inicial ou uma redefinida: só a troca é permitida.</param>
public sealed record AcessoResponse(string Usuario, bool DeveTrocarSenha);

/// <summary>Token antifalsificação, enviado no cabeçalho <see cref="Cabecalho"/> de toda chamada que grava.</summary>
public sealed record TokenResponse(string Token)
{
    public const string Cabecalho = "X-CSRF-TOKEN";
}

/// <summary>Tipos de problema (campo <c>type</c> do ProblemDetails) que o site trata de forma especial.</summary>
public static class TiposDeProblema
{
    /// <summary>A ação é sensível e a última confirmação de identidade tem mais de 10 minutos.</summary>
    public const string ReautenticacaoNecessaria = "urn:consultorio:reautenticacao-necessaria";
}

/// <param name="Id">Identifica o desafio no servidor; volta junto com a resposta do navegador.</param>
/// <param name="Opcoes">Opções do WebAuthn em JSON, repassadas sem mudança para o navegador.</param>
public sealed record PasskeyOpcoesResponse(string Id, string Opcoes);

/// <summary>Resposta do navegador a um desafio de entrada ou de confirmação de identidade.</summary>
public sealed class PasskeyRespostaRequest
{
    [Required, StringLength(64)]
    public string? Id { get; set; }

    [Required, StringLength(16_384)]
    public string? Resposta { get; set; }
}

public sealed class PasskeyCadastrarRequest
{
    [Required, StringLength(64)]
    public string? Id { get; set; }

    [Required(ErrorMessage = "Dê um nome para a passkey, como o nome do aparelho.")]
    [StringLength(RegrasDePasskey.TamanhoDoNome, ErrorMessage = "O nome tem no máximo 60 caracteres.")]
    public string? Nome { get; set; }

    [Required, StringLength(16_384)]
    public string? Resposta { get; set; }
}

public static class RegrasDePasskey
{
    public const int TamanhoDoNome = 60;
    public const int MaximoPorUsuaria = 20;
}

/// <param name="Sincronizada">A passkey tem cópia na nuvem do fabricante (iCloud, Google, gerenciador de senhas).</param>
public sealed record PasskeyResponse(int Id, string Nome, DateTime CriadaEmUtc, DateTime? UsadaEmUtc, bool Sincronizada);

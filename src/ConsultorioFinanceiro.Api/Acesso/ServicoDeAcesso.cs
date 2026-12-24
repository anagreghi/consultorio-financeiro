using System.Security.Claims;
using System.Security.Cryptography;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>Regras de senha e de login. A senha só existe no banco como hash.</summary>
public sealed class ServicoDeAcesso(FinanceiroDbContext db, IPasswordHasher<Usuaria> hasher, TimeProvider relogio)
{
    public const string ClaimSelo = "selo";
    public const string ClaimSenhaDefinitiva = "senha-definitiva";

    // conferido quando o usuário não existe, para que a resposta demore o mesmo tempo
    private static readonly string HashDeDespiste = new PasswordHasher<Usuaria>().HashPassword(null!, NovoSelo());

    /// <returns>A usuária, ou null se o usuário ou a senha estiverem errados.</returns>
    public async Task<Usuaria?> ConferirAsync(string usuario, string senha, CancellationToken ct)
    {
        var nome = usuario.Trim();
        var usuaria = await db.Usuarias.SingleOrDefaultAsync(u => u.Usuario == nome, ct);
        return ConferirSenha(usuaria, senha) ? usuaria : null;
    }

    /// <returns>Falso se a senha atual estiver errada.</returns>
    public async Task<bool> TrocarSenhaAsync(Usuaria usuaria, string atual, string nova, CancellationToken ct)
    {
        if (!ConferirSenha(usuaria, atual))
            return false;
        DefinirSenha(usuaria, nova, provisoria: false);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public ValueTask<Usuaria?> BuscarAsync(ClaimsPrincipal quem, CancellationToken ct) =>
        int.TryParse(quem.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? db.Usuarias.FindAsync([id], ct)
            : ValueTask.FromResult<Usuaria?>(null);

    /// <summary>Cria a primeira conta. Não faz nada se já existir uma: a senha inicial deixa de valer.</summary>
    /// <returns>Falso se o banco continua sem usuária, por falta de configuração.</returns>
    public async Task<bool> CriarPrimeiraAsync(string? usuario, string? senha)
    {
        if (await db.Usuarias.AnyAsync())
            return true;
        if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrWhiteSpace(senha))
            return false;
        if (senha.Length is < RegrasDeSenha.Minimo or > RegrasDeSenha.Maximo || usuario.Trim().Length > 50)
            throw new InvalidOperationException(
                $"Acesso:SenhaInicial precisa ter de {RegrasDeSenha.Minimo} a {RegrasDeSenha.Maximo} caracteres, e Acesso:UsuarioInicial, no máximo 50.");

        var usuaria = new Usuaria { Usuario = usuario.Trim(), SenhaHash = "", Selo = "", CriadaEmUtc = Agora };
        DefinirSenha(usuaria, senha, provisoria: true);
        db.Usuarias.Add(usuaria);
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>Gera uma senha provisória para quem esqueceu a sua e encerra os acessos abertos.</summary>
    /// <returns>Null se ainda não houver usuária.</returns>
    public async Task<(string Usuario, string Senha)?> RedefinirAsync()
    {
        if (await db.Usuarias.OrderBy(u => u.Id).FirstOrDefaultAsync() is not { } usuaria)
            return null;
        // sem letras e números que se confundem (0/O, 1/l/I): a senha é lida na tela e digitada
        var senha = RandomNumberGenerator.GetString("ABCDEFGHJKMNPQRSTUVWXYZabcdefghjkmnpqrstuvwxyz23456789", 16);
        DefinirSenha(usuaria, senha, provisoria: true);
        await db.SaveChangesAsync();
        return (usuaria.Usuario, senha);
    }

    public static ClaimsPrincipal Identidade(Usuaria usuaria)
    {
        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, usuaria.Id.ToString()),
            new(ClaimTypes.Name, usuaria.Usuario),
            new(ClaimSelo, usuaria.Selo),
        ];
        if (!usuaria.DeveTrocarSenha)
            claims.Add(new(ClaimSenhaDefinitiva, "sim"));
        return new(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    private bool ConferirSenha(Usuaria? usuaria, string senha) =>
        hasher.VerifyHashedPassword(usuaria!, usuaria?.SenhaHash ?? HashDeDespiste, senha) != PasswordVerificationResult.Failed
        && usuaria is not null;

    private void DefinirSenha(Usuaria usuaria, string senha, bool provisoria)
    {
        usuaria.SenhaHash = hasher.HashPassword(usuaria, senha);
        usuaria.DeveTrocarSenha = provisoria;
        usuaria.Selo = NovoSelo();
        usuaria.SenhaAlteradaEmUtc = Agora;
    }

    private static string NovoSelo() => RandomNumberGenerator.GetHexString(32);
}

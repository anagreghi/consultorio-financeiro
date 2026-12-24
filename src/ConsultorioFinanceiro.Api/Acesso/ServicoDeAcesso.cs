using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Acesso;

public enum ResultadoDaSenha { Ok, Incorreta, Bloqueada }

public enum ResultadoDaTroca { Ok, SenhaAtualIncorreta, Bloqueada, Vazada }

/// <summary>Regras de senha, de bloqueio e de login. A senha só existe no banco como hash.</summary>
public sealed class ServicoDeAcesso(
    FinanceiroDbContext db,
    IPasswordHasher<Usuaria> hasher,
    TimeProvider relogio,
    TentativasDeDesconhecidos desconhecidos,
    IVerificadorDeSenhaVazada vazadas,
    RegistroDeSeguranca registro)
{
    public const string ClaimSelo = "selo";
    public const string ClaimSenhaDefinitiva = "senha-definitiva";
    /// <summary>Quando a sessão começou (segundos Unix). Não muda até o fim dela: base do prazo de 12 horas.</summary>
    public const string ClaimEmitidoEm = "emitido-em";
    /// <summary>Última vez em que a usuária provou ser ela, com senha ou passkey (segundos Unix).</summary>
    public const string ClaimAutenticadoEm = "autenticado-em";

    public const int FalhasParaBloquear = 10;
    public static readonly TimeSpan TempoDeBloqueio = TimeSpan.FromMinutes(15);

    // conferido quando o usuário não existe, para que a resposta demore o mesmo tempo
    private static readonly Lazy<string> HashDeDespiste = new(() => new HashDeSenha().HashPassword(null!, NovoSelo()));

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Confere usuário e senha. Usuário inexistente recebe exatamente as mesmas respostas, inclusive o bloqueio
    /// depois de <see cref="FalhasParaBloquear"/> erros.
    /// </summary>
    public async Task<(ResultadoDaSenha Resultado, Usuaria? Usuaria)> EntrarAsync(string usuario, string senha, CancellationToken ct)
    {
        var nome = usuario.Trim();
        var usuaria = await db.Usuarias.SingleOrDefaultAsync(u => u.Usuario == nome, ct);
        if (usuaria is null)
        {
            if (desconhecidos.EstaBloqueado(nome))
            {
                await registro.RegistrarAsync(TiposDeEvento.EntradaFalhou, null, "usuario-desconhecido; bloqueado", ct);
                return (ResultadoDaSenha.Bloqueada, null);
            }
            hasher.VerifyHashedPassword(null!, HashDeDespiste.Value, senha);
            var bloqueou = desconhecidos.RegistrarFalha(nome);
            // o usuário digitado não vai para o registro: às vezes é a senha digitada no campo errado
            await registro.RegistrarAsync(TiposDeEvento.EntradaFalhou, null, "usuario-desconhecido", ct);
            return (bloqueou ? ResultadoDaSenha.Bloqueada : ResultadoDaSenha.Incorreta, null);
        }

        var resultado = await ConferirComBloqueioAsync(usuaria, senha, TiposDeEvento.EntradaFalhou, ct);
        if (resultado == ResultadoDaSenha.Ok)
            await registro.RegistrarAsync(TiposDeEvento.EntradaOk, usuaria.Id, "senha", ct);
        return (resultado, resultado == ResultadoDaSenha.Ok ? usuaria : null);
    }

    /// <summary>Confirma a identidade de quem já entrou, antes de uma ação sensível. Erros contam para o bloqueio.</summary>
    public async Task<ResultadoDaSenha> ReautenticarAsync(Usuaria usuaria, string senha, CancellationToken ct)
    {
        var resultado = await ConferirComBloqueioAsync(usuaria, senha, TiposDeEvento.ReautenticacaoFalhou, ct);
        if (resultado == ResultadoDaSenha.Ok)
            await registro.RegistrarAsync(TiposDeEvento.Reautenticacao, usuaria.Id, "senha", ct);
        return resultado;
    }

    public async Task<ResultadoDaTroca> TrocarSenhaAsync(Usuaria usuaria, string atual, string nova, CancellationToken ct)
    {
        switch (await ConferirComBloqueioAsync(usuaria, atual, TiposDeEvento.ReautenticacaoFalhou, ct))
        {
            case ResultadoDaSenha.Incorreta: return ResultadoDaTroca.SenhaAtualIncorreta;
            case ResultadoDaSenha.Bloqueada: return ResultadoDaTroca.Bloqueada;
        }
        if (await vazadas.EstaVazadaAsync(nova, ct))
            return ResultadoDaTroca.Vazada;

        DefinirSenha(usuaria, nova, provisoria: false);
        await db.SaveChangesAsync(ct);
        await registro.RegistrarAsync(TiposDeEvento.SenhaTrocada, usuaria.Id, ct: ct);
        return ResultadoDaTroca.Ok;
    }

    /// <summary>Troca o selo: todo cookie emitido antes deixa de valer, inclusive o deste aparelho.</summary>
    public async Task EncerrarTodasAsSessoesAsync(Usuaria usuaria, CancellationToken ct)
    {
        usuaria.Selo = NovoSelo();
        await db.SaveChangesAsync(ct);
        await registro.RegistrarAsync(TiposDeEvento.SaidaDeTodos, usuaria.Id, ct: ct);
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

        // a senha inicial é provisória (a troca é obrigatória), por isso não passa pela conferência de vazadas
        var usuaria = new Usuaria { Usuario = usuario.Trim(), SenhaHash = "", Selo = "", CriadaEmUtc = Agora };
        DefinirSenha(usuaria, senha, provisoria: true);
        db.Usuarias.Add(usuaria);
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>Gera uma senha provisória para quem esqueceu a sua, desfaz o bloqueio e encerra os acessos abertos.</summary>
    /// <returns>Null se ainda não houver usuária.</returns>
    public async Task<(string Usuario, string Senha)?> RedefinirAsync()
    {
        if (await db.Usuarias.OrderBy(u => u.Id).FirstOrDefaultAsync() is not { } usuaria)
            return null;
        // sem letras e números que se confundem (0/O, 1/l/I): a senha é lida na tela e digitada
        var senha = RandomNumberGenerator.GetString("ABCDEFGHJKMNPQRSTUVWXYZabcdefghjkmnpqrstuvwxyz23456789", 20);
        DefinirSenha(usuaria, senha, provisoria: true);
        (usuaria.FalhasSeguidas, usuaria.UltimaFalhaUtc, usuaria.BloqueadaAteUtc) = (0, null, null);
        await db.SaveChangesAsync();
        await registro.RegistrarAsync(TiposDeEvento.SenhaRedefinida, usuaria.Id, "linha-de-comando");
        return (usuaria.Usuario, senha);
    }

    /// <param name="emitidoEm">Início da sessão; numa reautenticação, o da sessão atual.</param>
    public static ClaimsPrincipal Identidade(Usuaria usuaria, DateTimeOffset emitidoEm, DateTimeOffset autenticadoEm)
    {
        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, usuaria.Id.ToString(CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, usuaria.Usuario),
            new(ClaimSelo, usuaria.Selo),
            new(ClaimEmitidoEm, emitidoEm.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
            new(ClaimAutenticadoEm, autenticadoEm.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        ];
        if (!usuaria.DeveTrocarSenha)
            claims.Add(new(ClaimSenhaDefinitiva, "sim"));
        return new(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    /// <summary>Lê um horário gravado nas claims; null se faltar ou estiver malformado.</summary>
    public static DateTimeOffset? Horario(ClaimsPrincipal quem, string claim) =>
        long.TryParse(quem.FindFirstValue(claim), NumberStyles.None, CultureInfo.InvariantCulture, out var s)
            ? DateTimeOffset.FromUnixTimeSeconds(s)
            : null;

    private async Task<ResultadoDaSenha> ConferirComBloqueioAsync(Usuaria usuaria, string senha, string eventoDeFalha, CancellationToken ct)
    {
        if (usuaria.BloqueadaAteUtc > Agora)
        {
            await registro.RegistrarAsync(eventoDeFalha, usuaria.Id, "bloqueada", ct);
            return ResultadoDaSenha.Bloqueada;
        }

        var conferencia = hasher.VerifyHashedPassword(usuaria, usuaria.SenhaHash, senha);
        if (conferencia == PasswordVerificationResult.Failed)
        {
            // a contagem recomeça depois de um intervalo sem erros do tamanho do bloqueio
            if (usuaria.UltimaFalhaUtc is { } ultima && Agora - ultima > TempoDeBloqueio)
                usuaria.FalhasSeguidas = 0;
            usuaria.FalhasSeguidas++;
            usuaria.UltimaFalhaUtc = Agora;
            var bloqueou = usuaria.FalhasSeguidas >= FalhasParaBloquear;
            if (bloqueou)
                (usuaria.BloqueadaAteUtc, usuaria.FalhasSeguidas) = (Agora + TempoDeBloqueio, 0);
            await db.SaveChangesAsync(ct);
            await registro.RegistrarAsync(eventoDeFalha, usuaria.Id, "senha-incorreta", ct);
            if (bloqueou)
                await registro.RegistrarAsync(TiposDeEvento.Bloqueio, usuaria.Id, $"{FalhasParaBloquear} senhas erradas", ct);
            return bloqueou ? ResultadoDaSenha.Bloqueada : ResultadoDaSenha.Incorreta;
        }

        // hash antigo (PBKDF2) ou parâmetros mais fracos: refaz com os atuais, sem a usuária perceber
        if (conferencia == PasswordVerificationResult.SuccessRehashNeeded)
            usuaria.SenhaHash = hasher.HashPassword(usuaria, senha);
        (usuaria.FalhasSeguidas, usuaria.UltimaFalhaUtc, usuaria.BloqueadaAteUtc) = (0, null, null);
        await db.SaveChangesAsync(ct);
        return ResultadoDaSenha.Ok;
    }

    private void DefinirSenha(Usuaria usuaria, string senha, bool provisoria)
    {
        usuaria.SenhaHash = hasher.HashPassword(usuaria, senha);
        usuaria.DeveTrocarSenha = provisoria;
        usuaria.Selo = NovoSelo();
        usuaria.SenhaAlteradaEmUtc = Agora;
    }

    private static string NovoSelo() => RandomNumberGenerator.GetHexString(32);
}

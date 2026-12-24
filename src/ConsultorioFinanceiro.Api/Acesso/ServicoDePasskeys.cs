using System.Security.Cryptography;
using System.Text.Json;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>Configuração das passkeys (seção <c>Passkeys</c>).</summary>
public sealed class OpcoesDePasskeys
{
    /// <summary>Domínio do site, sem protocolo nem porta (o "RP ID" do WebAuthn). Vazio desliga as passkeys.</summary>
    public string? RpId { get; set; }

    /// <summary>Endereços completos de onde o site é aberto, como <c>https://consultorio.exemplo.com.br</c>.</summary>
    public string[] Origens { get; set; } = [];

    public string NomeDoSistema { get; set; } = "Consultório Financeiro";
}

/// <summary>A biblioteca FIDO2 já configurada, ou null quando as passkeys não foram configuradas.</summary>
public sealed class ProvedorFido2
{
    public ProvedorFido2(OpcoesDePasskeys opcoes, bool desenvolvimento)
    {
        if (string.IsNullOrWhiteSpace(opcoes.RpId))
            return;
        var rpId = opcoes.RpId.Trim().ToLowerInvariant();
        if (opcoes.Origens.Length == 0)
            throw new InvalidOperationException("Passkeys:Origens precisa listar os endereços do site (ex.: https://" + rpId + ").");
        foreach (var origem in opcoes.Origens)
        {
            // a origem tem de ser HTTPS (ou localhost em desenvolvimento) e pertencer ao domínio do RP ID
            if (!Uri.TryCreate(origem, UriKind.Absolute, out var uri) || uri.AbsolutePath != "/" || origem.EndsWith('/')
                || !(uri.Scheme == Uri.UriSchemeHttps || (desenvolvimento && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                || !(uri.Host == rpId || uri.Host.EndsWith("." + rpId, StringComparison.Ordinal)))
                throw new InvalidOperationException($"Passkeys:Origens tem um endereço inválido para o RP ID {rpId}: {origem}");
        }

        RpId = rpId;
        Fido = new Fido2(new Fido2Configuration
        {
            RPID = rpId,
            RPName = opcoes.NomeDoSistema,
            Origins = opcoes.Origens.ToHashSet(StringComparer.Ordinal),
            Timeout = (uint)ServicoDePasskeys.ValidadeDoDesafio.TotalMilliseconds,
        });
    }

    public IFido2? Fido { get; }
    public string? RpId { get; }
}

/// <summary>
/// Cadastro e uso de passkeys (WebAuthn/FIDO2) com verificação do usuário obrigatória (biometria, PIN ou senha do
/// aparelho). O desafio fica guardado no servidor por 5 minutos e só pode ser usado uma vez.
/// </summary>
public sealed class ServicoDePasskeys(
    FinanceiroDbContext db,
    ProvedorFido2 provedor,
    IMemoryCache desafios,
    TimeProvider relogio,
    RegistroDeSeguranca registro,
    ILogger<ServicoDePasskeys> log)
{
    public static readonly TimeSpan ValidadeDoDesafio = TimeSpan.FromMinutes(5);

    private const string Cadastro = "cadastro", Entrada = "entrada", Reautenticacao = "reautenticacao";

    private sealed record Desafio(string Finalidade, int? UsuariaId, string Opcoes);

    public bool Disponivel => provedor.Fido is not null;

    private IFido2 Fido => provedor.Fido ?? throw new InvalidOperationException("Passkeys não configuradas.");
    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    public async Task<List<PasskeyResponse>> ListarAsync(Usuaria usuaria, CancellationToken ct) =>
        await db.Passkeys.AsNoTracking().Where(p => p.UsuariaId == usuaria.Id).OrderBy(p => p.CriadaEmUtc)
            .Select(p => new PasskeyResponse(p.Id, p.Nome, p.CriadaEmUtc, p.UsadaEmUtc, p.Sincronizada))
            .ToListAsync(ct);

    /// <returns>Null se já houver o máximo de passkeys.</returns>
    public async Task<PasskeyOpcoesResponse?> OpcoesDeCadastroAsync(Usuaria usuaria, CancellationToken ct)
    {
        var existentes = await db.Passkeys.AsNoTracking().Where(p => p.UsuariaId == usuaria.Id).ToListAsync(ct);
        if (existentes.Count >= RegrasDePasskey.MaximoPorUsuaria)
            return null;
        if (usuaria.IdWebAuthn is null)
        {
            usuaria.IdWebAuthn = RandomNumberGenerator.GetBytes(32);
            await db.SaveChangesAsync(ct);
        }

        var opcoes = Fido.RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User { Id = usuaria.IdWebAuthn, Name = usuaria.Usuario, DisplayName = usuaria.Usuario },
            // o mesmo autenticador não é cadastrado duas vezes
            ExcludeCredentials = existentes.Select(Descritor).ToList(),
            AuthenticatorSelection = new AuthenticatorSelection
            {
                // credencial "descobrível": permite entrar sem digitar o usuário
                ResidentKey = ResidentKeyRequirement.Required,
                UserVerification = UserVerificationRequirement.Required,
            },
            AttestationPreference = AttestationConveyancePreference.None,
        });
        return Guardar(new Desafio(Cadastro, usuaria.Id, opcoes.ToJson()));
    }

    /// <returns>A passkey criada, ou o motivo da recusa.</returns>
    public async Task<(PasskeyResponse? Passkey, string? Erro)> CadastrarAsync(Usuaria usuaria, PasskeyCadastrarRequest pedido, CancellationToken ct)
    {
        const string falha = "Não foi possível cadastrar a passkey. Tente de novo.";
        if (Retirar(pedido.Id!, Cadastro, usuaria.Id) is not { } desafio)
            return (null, "O pedido de cadastro venceu. Tente de novo.");
        try
        {
            var resposta = JsonSerializer.Deserialize<AuthenticatorAttestationRawResponse>(pedido.Resposta!)
                ?? throw new JsonException("Resposta vazia.");
            var credencial = await Fido.MakeNewCredentialAsync(new MakeNewCredentialParams
            {
                AttestationResponse = resposta,
                OriginalOptions = CredentialCreateOptions.FromJson(desafio.Opcoes),
                IsCredentialIdUniqueToUserCallback = async (p, c) => !await db.Passkeys.AnyAsync(x => x.IdDaCredencial == p.CredentialId, c),
            }, ct);

            if (await db.Passkeys.CountAsync(p => p.UsuariaId == usuaria.Id, ct) >= RegrasDePasskey.MaximoPorUsuaria)
                return (null, "Você já tem o número máximo de passkeys. Remova uma antes.");
            var passkey = new Passkey
            {
                UsuariaId = usuaria.Id,
                Nome = pedido.Nome!.Trim(),
                IdDaCredencial = credencial.Id,
                ChavePublica = credencial.PublicKey,
                Contador = credencial.SignCount,
                Transportes = credencial.Transports is { Length: > 0 } t ? string.Join(',', t.Select(Nome)) : null,
                Sincronizada = credencial.IsBackedUp,
                CriadaEmUtc = Agora,
            };
            db.Passkeys.Add(passkey);
            await db.SaveChangesAsync(ct);
            await registro.RegistrarAsync(TiposDeEvento.PasskeyCadastrada, usuaria.Id, $"passkey #{passkey.Id}", ct);
            return (new PasskeyResponse(passkey.Id, passkey.Nome, passkey.CriadaEmUtc, null, passkey.Sincronizada), null);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning("Cadastro de passkey recusado: {Motivo}", e.Message);
            return (null, falha);
        }
    }

    /// <returns>Falso se não existir ou não for desta usuária.</returns>
    public async Task<bool> RemoverAsync(Usuaria usuaria, int id, CancellationToken ct)
    {
        // a conferência do dono fica na própria consulta: sem acesso à passkey de outra pessoa
        if (await db.Passkeys.SingleOrDefaultAsync(p => p.Id == id && p.UsuariaId == usuaria.Id, ct) is not { } passkey)
            return false;
        db.Passkeys.Remove(passkey);
        await db.SaveChangesAsync(ct);
        await registro.RegistrarAsync(TiposDeEvento.PasskeyRemovida, usuaria.Id, $"passkey #{id}", ct);
        return true;
    }

    /// <summary>Desafio para entrar sem digitar o usuário: o navegador oferece as passkeys deste site.</summary>
    public PasskeyOpcoesResponse OpcoesDeEntrada()
    {
        var opcoes = Fido.GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = [],
            UserVerification = UserVerificationRequirement.Required,
        });
        return Guardar(new Desafio(Entrada, null, opcoes.ToJson()));
    }

    /// <returns>A usuária dona da passkey, ou null se a resposta não conferir.</returns>
    public async Task<Usuaria?> EntrarAsync(PasskeyRespostaRequest pedido, CancellationToken ct)
    {
        if (Retirar(pedido.Id!, Entrada, null) is not { } desafio)
            return null;
        var passkey = await VerificarAsync(desafio, pedido.Resposta!, null, TiposDeEvento.EntradaFalhou, ct);
        if (passkey is null)
            return null;
        await registro.RegistrarAsync(TiposDeEvento.EntradaOk, passkey.UsuariaId, $"passkey #{passkey.Id}", ct);
        return passkey.Usuaria;
    }

    /// <returns>Null se a usuária não tiver passkey.</returns>
    public async Task<PasskeyOpcoesResponse?> OpcoesDeReautenticacaoAsync(Usuaria usuaria, CancellationToken ct)
    {
        var minhas = await db.Passkeys.AsNoTracking().Where(p => p.UsuariaId == usuaria.Id).ToListAsync(ct);
        if (minhas.Count == 0)
            return null;
        var opcoes = Fido.GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = minhas.Select(Descritor).ToList(),
            UserVerification = UserVerificationRequirement.Required,
        });
        return Guardar(new Desafio(Reautenticacao, usuaria.Id, opcoes.ToJson()));
    }

    public async Task<bool> ReautenticarAsync(Usuaria usuaria, PasskeyRespostaRequest pedido, CancellationToken ct)
    {
        if (Retirar(pedido.Id!, Reautenticacao, usuaria.Id) is not { } desafio)
            return false;
        var passkey = await VerificarAsync(desafio, pedido.Resposta!, usuaria.Id, TiposDeEvento.ReautenticacaoFalhou, ct);
        if (passkey is null)
            return false;
        await registro.RegistrarAsync(TiposDeEvento.Reautenticacao, usuaria.Id, $"passkey #{passkey.Id}", ct);
        return true;
    }

    private async Task<Passkey?> VerificarAsync(Desafio desafio, string respostaJson, int? usuariaEsperada, string eventoDeFalha, CancellationToken ct)
    {
        Passkey? passkey = null;
        try
        {
            var resposta = JsonSerializer.Deserialize<AuthenticatorAssertionRawResponse>(respostaJson)
                ?? throw new JsonException("Resposta vazia.");
            passkey = await db.Passkeys.Include(p => p.Usuaria)
                .SingleOrDefaultAsync(p => p.IdDaCredencial == resposta.RawId, ct);
            if (passkey is null || (usuariaEsperada is not null && passkey.UsuariaId != usuariaEsperada))
                throw new InvalidOperationException("Passkey desconhecida ou de outra usuária.");

            var dona = passkey.Usuaria!;
            var resultado = await Fido.MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = resposta,
                OriginalOptions = AssertionOptions.FromJson(desafio.Opcoes),
                StoredPublicKey = passkey.ChavePublica,
                StoredSignatureCounter = passkey.Contador,
                IsUserHandleOwnerOfCredentialIdCallback = (p, _) => Task.FromResult(
                    dona.IdWebAuthn is not null && p.UserHandle.AsSpan().SequenceEqual(dona.IdWebAuthn)
                    && p.CredentialId.AsSpan().SequenceEqual(passkey.IdDaCredencial)),
            }, ct);

            passkey.Contador = resultado.SignCount;
            passkey.Sincronizada = resultado.IsBackedUp;
            passkey.UsadaEmUtc = Agora;
            await db.SaveChangesAsync(ct);
            return passkey;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning("Passkey recusada: {Motivo}", e.Message);
            await registro.RegistrarAsync(eventoDeFalha, passkey?.UsuariaId, passkey is null ? "passkey desconhecida" : $"passkey #{passkey.Id}", ct);
            return null;
        }
    }

    private PasskeyOpcoesResponse Guardar(Desafio desafio)
    {
        var id = RandomNumberGenerator.GetHexString(32, lowercase: true);
        desafios.Set(Chave(id), desafio, ValidadeDoDesafio);
        return new PasskeyOpcoesResponse(id, desafio.Opcoes);
    }

    /// <summary>Tira o desafio do cache: cada um vale uma vez, para a finalidade e a usuária de quando foi criado.</summary>
    private Desafio? Retirar(string id, string finalidade, int? usuariaId)
    {
        if (!desafios.TryGetValue(Chave(id), out Desafio? desafio) || desafio is null)
            return null;
        desafios.Remove(Chave(id));
        return desafio.Finalidade == finalidade && desafio.UsuariaId == usuariaId ? desafio : null;
    }

    private static string Chave(string id) => "passkey:" + id;

    private static PublicKeyCredentialDescriptor Descritor(Passkey p) => new(
        PublicKeyCredentialType.PublicKey, p.IdDaCredencial,
        p.Transportes?.Split(',').Select(t => Enum.TryParse<AuthenticatorTransport>(t.Replace("-", ""), true, out var v) ? v : (AuthenticatorTransport?)null)
            .OfType<AuthenticatorTransport>().ToArray());

    private static string Nome(AuthenticatorTransport t) => JsonSerializer.Serialize(t).Trim('"');
}

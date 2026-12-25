using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>Nomes dos eventos gravados no registro de segurança.</summary>
public static class TiposDeEvento
{
    public const string EntradaOk = "entrada-ok";
    public const string EntradaFalhou = "entrada-falhou";
    public const string Bloqueio = "bloqueio";
    public const string Reautenticacao = "reautenticacao";
    public const string ReautenticacaoFalhou = "reautenticacao-falhou";
    public const string Saida = "saida";
    public const string SaidaDeTodos = "saida-de-todos";
    public const string SenhaTrocada = "senha-trocada";
    public const string SenhaRedefinida = "senha-redefinida";
    public const string PasskeyCadastrada = "passkey-cadastrada";
    public const string PasskeyRemovida = "passkey-removida";
    public const string Exclusao = "exclusao";
    public const string Exportacao = "exportacao";
    public const string Importacao = "importacao";
}

/// <param name="Integro">A corrente está completa e nenhum registro foi alterado.</param>
/// <param name="PrimeiraFalha">Sequência do primeiro registro que não confere, se houver.</param>
public sealed record ResultadoDaVerificacao(bool Integro, long Total, long? PrimeiraFalha);

/// <summary>
/// Registro de eventos de segurança, só-inclusão e encadeado por hash: cada registro guarda o SHA-256 do anterior
/// mais o próprio conteúdo. No banco, gatilhos recusam UPDATE e DELETE nesta tabela.
/// </summary>
public sealed class RegistroDeSeguranca(FinanceiroDbContext db, TimeProvider relogio, IHttpContextAccessor contexto)
{
    public const string HashInicial = "0000000000000000000000000000000000000000000000000000000000000000";

    // um registro por vez: dois ao mesmo tempo pegariam o mesmo "anterior"
    private static readonly SemaphoreSlim Fila = new(1, 1);

    /// <summary>Grava o evento na hora, num salvamento próprio. Chame depois de salvar a mudança que ele descreve.</summary>
    public async Task RegistrarAsync(string tipo, int? usuariaId, string? detalhe = null, CancellationToken ct = default)
    {
        var ip = contexto.HttpContext is { } http ? Visitante.Ip(http) : null;
        await Fila.WaitAsync(ct);
        try
        {
            var ultimo = await db.EventosDeSeguranca.AsNoTracking().OrderByDescending(e => e.Sequencia)
                .Select(e => new { e.Sequencia, e.Hash }).FirstOrDefaultAsync(ct);
            var evento = new EventoDeSeguranca
            {
                Sequencia = (ultimo?.Sequencia ?? 0) + 1,
                OcorridoEmUtc = relogio.GetUtcNow().UtcDateTime,
                Tipo = tipo,
                UsuariaId = usuariaId,
                Ip = ip?.Length > 45 ? ip[..45] : ip,
                Detalhe = detalhe?.Length > 100 ? detalhe[..100] : detalhe,
                HashAnterior = ultimo?.Hash ?? HashInicial,
                Hash = "",
            };
            evento.Hash = CalcularHash(evento);
            db.EventosDeSeguranca.Add(evento);
            await db.SaveChangesAsync(ct);
            db.Entry(evento).State = EntityState.Detached;
        }
        finally
        {
            Fila.Release();
        }
    }

    /// <summary>Percorre a corrente inteira e recalcula cada hash.</summary>
    public async Task<ResultadoDaVerificacao> VerificarAsync(CancellationToken ct = default)
    {
        var (anterior, esperada, total) = (HashInicial, 1L, 0L);
        await foreach (var evento in db.EventosDeSeguranca.AsNoTracking().OrderBy(e => e.Sequencia).AsAsyncEnumerable().WithCancellation(ct))
        {
            total++;
            if (evento.Sequencia != esperada || evento.HashAnterior != anterior || evento.Hash != CalcularHash(evento))
                return new(false, total, esperada);
            (anterior, esperada) = (evento.Hash, esperada + 1);
        }
        return new(true, total, null);
    }

    /// <summary>SHA-256 do hash anterior mais o conteúdo em forma canônica (array JSON, data em ISO 8601 UTC).</summary>
    public static string CalcularHash(EventoDeSeguranca e)
    {
        var data = DateTime.SpecifyKind(e.OcorridoEmUtc, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
        var conteudo = JsonSerializer.Serialize(new object?[] { e.Sequencia, data, e.Tipo, e.UsuariaId, e.Ip, e.Detalhe });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(e.HashAnterior + "\n" + conteudo)));
    }
}

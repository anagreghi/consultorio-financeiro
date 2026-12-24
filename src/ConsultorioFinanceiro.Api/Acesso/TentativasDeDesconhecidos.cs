using System.Collections.Concurrent;

namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>
/// Conta senhas erradas para usuários que não existem, só em memória, para que eles também "bloqueiem" igual a uma
/// conta real. Assim a resposta não revela se o usuário existe.
/// </summary>
public sealed class TentativasDeDesconhecidos(TimeProvider relogio)
{
    private const int Limite = 10_000; // o limite por IP já segura; isto só impede crescer sem fim

    private readonly ConcurrentDictionary<string, (int Falhas, DateTime? BloqueadoAte, DateTime Ultima)> _contas = new();

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    public bool EstaBloqueado(string usuario) =>
        _contas.TryGetValue(Chave(usuario), out var c) && c.BloqueadoAte > Agora;

    /// <returns>Verdadeiro se esta falha bloqueou o usuário.</returns>
    public bool RegistrarFalha(string usuario)
    {
        if (_contas.Count >= Limite)
            Limpar();
        var agora = Agora;
        var atual = _contas.AddOrUpdate(Chave(usuario), _ => (1, null, agora), (_, c) =>
        {
            // depois de um bloqueio vencido, ou de 15 minutos sem erro, a contagem recomeça (igual à conta real)
            var falhas = c.BloqueadoAte is not null || agora - c.Ultima > ServicoDeAcesso.TempoDeBloqueio ? 1 : c.Falhas + 1;
            return (falhas, null, agora);
        });
        if (atual.Falhas < ServicoDeAcesso.FalhasParaBloquear)
            return false;
        _contas[Chave(usuario)] = (0, agora + ServicoDeAcesso.TempoDeBloqueio, agora);
        return true;
    }

    private void Limpar()
    {
        var agora = Agora;
        foreach (var (chave, c) in _contas)
            if (c.BloqueadoAte is null ? agora - c.Ultima > ServicoDeAcesso.TempoDeBloqueio : c.BloqueadoAte < agora)
                _contas.TryRemove(chave, out _);
    }

    private static string Chave(string usuario) => usuario.Trim().ToLowerInvariant();
}

using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Web.Services;

/// <summary>Quem está usando o sistema. O cookie é invisível para o site, então quem responde é a API.</summary>
public sealed class EstadoDeAcesso(ClienteApi api, Passkeys passkeys)
{
    private TaskCompletionSource<bool>? _confirmacao;

    public event Action? Mudou;

    public AcessoResponse? Atual { get; private set; }

    /// <summary>Recado para a tela de entrada, quando o acesso termina sem a usuária pedir.</summary>
    public string? Aviso { get; private set; }

    /// <summary>Uma ação sensível está esperando a usuária confirmar a identidade.</summary>
    public bool AguardandoConfirmacao => _confirmacao is not null;

    /// <summary>Descobre se já existe um acesso válido, ao abrir ou recarregar a página.</summary>
    public async Task CarregarAsync()
    {
        try
        {
            Definir(await api.LerAsync<AcessoResponse>("api/acesso/eu"));
        }
        catch (SemAcessoException)
        {
            Definir(null);
        }
    }

    public async Task EntrarAsync(EntrarRequest pedido) =>
        Definir(await api.GravarAsync<AcessoResponse>("api/acesso/entrar", pedido));

    /// <summary>Entra sem digitar o usuário: o navegador mostra as passkeys deste site.</summary>
    public async Task EntrarComPasskeyAsync()
    {
        var desafio = await api.GravarAsync<PasskeyOpcoesResponse>("api/acesso/passkey/entrar/opcoes");
        var resposta = await passkeys.UsarAsync(desafio.Opcoes);
        try
        {
            Definir(await api.GravarAsync<AcessoResponse>("api/acesso/passkey/entrar",
                new PasskeyRespostaRequest { Id = desafio.Id, Resposta = resposta }));
        }
        catch (SemAcessoException e)
        {
            // aqui o 401 é a passkey recusada, não o fim de um acesso
            throw new FalhaDaApiException(e.Message);
        }
    }

    public Task TrocarSenhaAsync(TrocarSenhaRequest pedido) => SensivelAsync(async () =>
        Definir(await api.GravarAsync<AcessoResponse>("api/acesso/senha", pedido)));

    public Task<List<PasskeyResponse>> ListarPasskeysAsync() => ProtegidoAsync(() =>
        api.LerAsync<List<PasskeyResponse>>("api/acesso/passkeys"), []);

    public Task CadastrarPasskeyAsync(string nome) => SensivelAsync(async () =>
    {
        var desafio = await api.GravarAsync<PasskeyOpcoesResponse>("api/acesso/passkeys/opcoes");
        var resposta = await passkeys.CriarAsync(desafio.Opcoes);
        await api.GravarAsync<PasskeyResponse>("api/acesso/passkeys",
            new PasskeyCadastrarRequest { Id = desafio.Id, Nome = nome, Resposta = resposta });
    });

    public Task RemoverPasskeyAsync(int id) => SensivelAsync(() => api.ApagarAsync($"api/acesso/passkeys/{id}"));

    public Task SairAsync() => ProtegidoAsync(async () =>
    {
        await api.GravarAsync<object?>("api/acesso/sair");
        Definir(null);
    });

    public Task SairDeTodosAsync() => ProtegidoAsync(async () =>
    {
        await api.GravarAsync<object?>("api/acesso/sair-de-todos");
        Definir(null, "Todas as sessões foram encerradas, inclusive esta.");
    });

    // ---- confirmação de identidade ----

    public async Task ConfirmarComSenhaAsync(string senha)
    {
        await api.GravarAsync<object?>("api/acesso/reautenticar", new ReautenticarRequest { Senha = senha });
        Concluir(true);
    }

    public async Task ConfirmarComPasskeyAsync()
    {
        var desafio = await api.GravarAsync<PasskeyOpcoesResponse>("api/acesso/passkey/reautenticar/opcoes");
        var resposta = await passkeys.UsarAsync(desafio.Opcoes);
        await api.GravarAsync<object?>("api/acesso/passkey/reautenticar",
            new PasskeyRespostaRequest { Id = desafio.Id, Resposta = resposta });
        Concluir(true);
    }

    public void CancelarConfirmacao() => Concluir(false);

    /// <summary>
    /// Executa uma ação sensível. Se o servidor pedir confirmação de identidade, mostra a tela de confirmação e,
    /// confirmada, tenta a ação de novo.
    /// </summary>
    public Task SensivelAsync(Func<Task> acao) => ProtegidoAsync(async () =>
    {
        try
        {
            await acao();
        }
        catch (ReautenticacaoNecessariaException)
        {
            _confirmacao = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Mudou?.Invoke();
            if (!await _confirmacao.Task)
                throw new FalhaDaApiException("Ação cancelada.");
            await acao();
        }
    });

    /// <summary>Executa uma chamada e volta para a tela de entrada se o acesso tiver terminado.</summary>
    public async Task ProtegidoAsync(Func<Task> acao)
    {
        try
        {
            await acao();
        }
        catch (SemAcessoException)
        {
            Definir(null, "Seu acesso terminou. Entre de novo.");
        }
    }

    private async Task<T> ProtegidoAsync<T>(Func<Task<T>> acao, T seFalhar)
    {
        var resultado = seFalhar;
        await ProtegidoAsync(async () => resultado = await acao());
        return resultado;
    }

    private void Concluir(bool confirmado)
    {
        var pendente = _confirmacao;
        _confirmacao = null;
        Mudou?.Invoke();
        pendente?.TrySetResult(confirmado);
    }

    private void Definir(AcessoResponse? acesso, string? aviso = null)
    {
        Atual = acesso;
        Aviso = aviso;
        if (acesso is null)
            Concluir(false);
        Mudou?.Invoke();
    }
}

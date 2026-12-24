using Microsoft.JSInterop;

namespace ConsultorioFinanceiro.Web.Services;

/// <summary>Chama o WebAuthn do navegador pelo módulo <c>js/passkeys.js</c>.</summary>
public sealed class Passkeys(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? _modulo;

    public async Task<bool> DisponivelAsync()
    {
        try
        {
            return await (await ModuloAsync()).InvokeAsync<bool>("disponivel");
        }
        catch (JSException)
        {
            return false;
        }
    }

    /// <summary>Pede ao navegador uma passkey nova para as opções recebidas da API.</summary>
    public Task<string> CriarAsync(string opcoes) => ChamarAsync("criar", opcoes);

    /// <summary>Pede ao navegador a assinatura de uma passkey existente.</summary>
    public Task<string> UsarAsync(string opcoes) => ChamarAsync("obter", opcoes);

    private async Task<string> ChamarAsync(string funcao, string opcoes)
    {
        try
        {
            return await (await ModuloAsync()).InvokeAsync<string>(funcao, opcoes);
        }
        catch (JSException e)
        {
            // NotAllowedError: a usuária cancelou ou o tempo acabou; InvalidStateError: aparelho já cadastrado
            throw new FalhaDaApiException(e.Message.Contains("InvalidStateError", StringComparison.Ordinal)
                ? "Esta passkey já está cadastrada neste aparelho."
                : "A passkey não foi usada. Tente de novo ou use a senha.", e);
        }
    }

    private async Task<IJSObjectReference> ModuloAsync() =>
        _modulo ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/passkeys.js");

    public async ValueTask DisposeAsync()
    {
        if (_modulo is not null)
            await _modulo.DisposeAsync();
    }
}

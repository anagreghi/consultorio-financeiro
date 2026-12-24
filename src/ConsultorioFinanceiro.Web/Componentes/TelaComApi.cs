using ConsultorioFinanceiro.Web.Services;
using Microsoft.AspNetCore.Components;

namespace ConsultorioFinanceiro.Web.Componentes;

/// <summary>O que toda tela com chamadas à API repete: ocupado, mensagem de erro e acesso vencido.</summary>
public abstract class TelaComApi : ComponentBase
{
    [Inject] protected ClienteApi Api { get; set; } = null!;
    [Inject] protected EstadoDeAcesso Acesso { get; set; } = null!;

    protected bool Ocupado { get; private set; }
    protected string? Erro { get; set; }

    protected async Task ExecutarAsync(Func<Task> acao)
    {
        (Ocupado, Erro) = (true, null);
        try
        {
            await Acesso.ProtegidoAsync(acao);
        }
        catch (FalhaDaApiException e)
        {
            Erro = e.Message;
        }
        Ocupado = false;
    }
}

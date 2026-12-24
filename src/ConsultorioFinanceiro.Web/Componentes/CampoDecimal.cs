using System.Diagnostics.CodeAnalysis;
using ConsultorioFinanceiro.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;

namespace ConsultorioFinanceiro.Web.Componentes;

/// <summary>Campo com vírgula na tela e inteiro no valor: centavos ou centésimos de percentual.</summary>
public sealed class CampoDecimal : InputBase<long?>
{
    /// <summary>Mostra "8" em vez de "8,00".</summary>
    [Parameter] public bool Percentual { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "input");
        builder.AddMultipleAttributes(1, AdditionalAttributes);
        builder.AddAttribute(2, "type", "text");
        builder.AddAttribute(3, "inputmode", "decimal");
        builder.AddAttribute(4, "autocomplete", "off");
        builder.AddAttribute(5, "class", CssClass);
        builder.AddAttribute(6, "value", CurrentValueAsString);
        builder.AddAttribute(7, "onchange", EventCallback.Factory.CreateBinder<string?>(this, v => CurrentValueAsString = v, CurrentValueAsString));
        builder.SetUpdatesAttributeName("value");
        builder.CloseElement();
    }

    protected override string? FormatValueAsString(long? value) => value switch
    {
        null => "",
        { } v => Percentual ? Formatos.PercentualSemSinal(v) : Formatos.Centesimos(v),
    };

    protected override bool TryParseValueFromString(string? value, out long? result, [NotNullWhen(false)] out string? validationErrorMessage)
    {
        result = Formatos.LerCentesimos(value);
        validationErrorMessage = result is null && !string.IsNullOrWhiteSpace(value)
            ? $"Escreva um número, como {(Percentual ? "8 ou 8,5" : "150,00")}."
            : null;
        return validationErrorMessage is null;
    }
}

using ConsultorioFinanceiro.Contratos;
using ConsultorioFinanceiro.Web;
using ConsultorioFinanceiro.Web.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// o site e a API estão no mesmo endereço, então o navegador envia o cookie sozinho
builder.Services.AddSingleton(new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Calendario>();
builder.Services.AddSingleton<ClienteApi>();
builder.Services.AddSingleton<Passkeys>();
builder.Services.AddSingleton<Arquivos>();
builder.Services.AddSingleton<EstadoDeAcesso>();

await builder.Build().RunAsync();

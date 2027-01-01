using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using PdfPinata.Html.SmokeTests;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
await builder.Build().RunAsync();

using TecnologiaDigitalLK.Components;
using TecnologiaDigitalLK.Services.Api;
using TecnologiaDigitalLK.Services.Interfaces;
using TecnologiaDigitalLK.Services.Mocks;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// 1. HttpClient apuntando al DevTunnel del backend (con timeout para no colgar la UI)
builder.Services.AddScoped(sp =>
{
    var client = new HttpClient
    {
        BaseAddress = new Uri("https://bm3hkjsb-7285.use2.devtunnels.ms/"),
        Timeout = TimeSpan.FromSeconds(12)
    };
    client.DefaultRequestHeaders.Add("X-Tunnel-Skip-AntiPhishing-Scan", "true");
    return client;
});


builder.Services.AddScoped<IUserSessionService, ApiUserSessionService>();
builder.Services.AddScoped<IAdministracionService, ApiAdministracionService>();
builder.Services.AddSingleton<MockDataStore>();
builder.Services.AddScoped<IInventarioService, ApiInventarioService>();
builder.Services.AddScoped<IVentasService, ApiVentasService>();
builder.Services.AddScoped<ICierreCajaService, ApiCierreCajaService>();
builder.Services.AddScoped<IReportesService, ApiReportesService>();
builder.Services.AddScoped<IMetodosPagoService, ApiMetodosPagoService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
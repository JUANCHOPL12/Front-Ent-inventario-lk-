using TecnologiaDigitalLK.Components;
using TecnologiaDigitalLK.Services.Api;
using TecnologiaDigitalLK.Services.Interfaces;
using TecnologiaDigitalLK.Services.Mocks;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// 1. HttpClient apuntando al DevTunnel del backend
builder.Services.AddScoped(sp => new HttpClient
{
    BaseAddress = new Uri("https://bm3hkjsb-7285.use2.devtunnels.ms/")
});

// 2. Sesión REAL conectada a la API (Scoped para aislar cada usuario en Blazor Server)
builder.Services.AddScoped<IUserSessionService, ApiUserSessionService>();

// 3. El resto de módulos siguen en Mock mientras los conectamos uno a uno
builder.Services.AddSingleton<MockDataStore>();
builder.Services.AddScoped<IInventarioService, MockInventarioService>();
builder.Services.AddScoped<IVentasService, MockVentasService>();
builder.Services.AddScoped<ICierreCajaService, MockCierreCajaService>();
builder.Services.AddScoped<IAdministracionService, MockAdministracionService>();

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
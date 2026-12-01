using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using TecnologiaDigitalLK.Models;
using TecnologiaDigitalLK.Services.Interfaces;

namespace TecnologiaDigitalLK.Services.Api;

public class ApiUserSessionService : IUserSessionService
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public UsuarioDto? UsuarioActual { get; private set; }
    public bool EstaAutenticado => UsuarioActual is not null;
    public bool EsAdmin => UsuarioActual?.Rol == RolUsuario.Admin;
    public int? SedeFiltroId { get; private set; }
    public string? TokenJwt { get; private set; }

    public string NombreVistaActual
    {
        get
        {
            if (UsuarioActual is null) return "Sin sesión";
            if (!EsAdmin) return UsuarioActual.NombreSede;

            return SedeFiltroId switch
            {
                1 => "Local 1 (Local 2003)",
                2 => "Local 2 (Local 2039)",
                _ => "Consolidado (Ambos Locales)"
            };
        }
    }

    public event Action? OnChange;

    public ApiUserSessionService(HttpClient http)
    {
        _http = http;
    }

    public async Task<bool> LoginAsync(string username, string password)
    {
        try
        {
            var payload = new LoginRequestDto
            {
                Username = username,
                PasswordHash = password
            };

            var response = await _http.PostAsJsonAsync("api/Auth/Login", payload);
            var rawBody = await response.Content.ReadAsStringAsync();

            Console.WriteLine($"[Login API] Status: {(int)response.StatusCode} | Body: {rawBody}");

            if (!response.IsSuccessStatusCode)
                return false;

            var data = JsonSerializer.Deserialize<LoginResponseDto>(rawBody, _jsonOptions);
            if (data is null)
                return false;

            if (!string.IsNullOrWhiteSpace(data.Token))
            {
                TokenJwt = data.Token;
                _http.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", TokenJwt);
            }

            // Si el login solo devolvió el Id y el Token, consultamos GET /api/Auth/{id}
            if (string.IsNullOrWhiteSpace(data.Rol) && data.Id > 0)
            {
                var userResp = await _http.GetAsync($"api/Auth/{data.Id}");
                if (userResp.IsSuccessStatusCode)
                {
                    var userData = await userResp.Content.ReadFromJsonAsync<LoginResponseDto>(_jsonOptions);
                    if (userData is not null)
                    {
                        data.Nombre = userData.Nombre;
                        data.Username = userData.Username ?? username;
                        data.Rol = userData.Rol;
                        data.SucursalId = userData.SucursalId;
                        data.SucursalNombre = userData.SucursalNombre;
                    }
                }
            }

            var esAdmin = !string.IsNullOrWhiteSpace(data.Rol) &&
                          (data.Rol.Equals("Admin", StringComparison.OrdinalIgnoreCase) ||
                           data.Rol.Equals("Administrador", StringComparison.OrdinalIgnoreCase));

            int? sedeResuelta = data.SucursalId;
            if (!esAdmin && sedeResuelta is null && !string.IsNullOrWhiteSpace(data.SucursalNombre))
            {
                if (data.SucursalNombre.Contains("2039") || data.SucursalNombre.Contains("2"))
                    sedeResuelta = 2;
                else
                    sedeResuelta = 1;
            }

            UsuarioActual = new UsuarioDto
            {
                Id = data.Id,
                NombreCompleto = !string.IsNullOrWhiteSpace(data.Nombre) ? data.Nombre : username,
                Username = data.Username ?? username,
                Rol = esAdmin ? RolUsuario.Admin : RolUsuario.Cajero,
                SedeId = esAdmin ? null : sedeResuelta,
                NombreSede = !string.IsNullOrWhiteSpace(data.SucursalNombre)
                    ? data.SucursalNombre
                    : (sedeResuelta == 1 ? "Local 2003" : sedeResuelta == 2 ? "Local 2039" : "Consolidado"),
                Activo = data.Activo
            };

            SedeFiltroId = UsuarioActual.SedeId;
            NotifyStateChanged();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Login API Excepción] {ex.Message}");
            return false;
        }
    }

    public Task LoginRapidoDemoAsync(RolUsuario rol, int? sedeId = null) => Task.CompletedTask;

    public void CambiarFiltroSedeAdmin(int? sedeId)
    {
        if (!EsAdmin) return;
        SedeFiltroId = sedeId;
        NotifyStateChanged();
    }

    public void Logout()
    {
        TokenJwt = null;
        _http.DefaultRequestHeaders.Authorization = null;
        UsuarioActual = null;
        SedeFiltroId = null;
        NotifyStateChanged();
    }

    private void NotifyStateChanged() => OnChange?.Invoke();
}
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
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
    public string? UltimoErrorLogin { get; private set; }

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
        UltimoErrorLogin = null;

        try
        {
            var payload = new LoginRequestDto
            {
                Username = username,
                PasswordHash = password
            };

            var response = await _http.PostAsJsonAsync("api/Auth/Login", payload);
            var rawBody = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                UltimoErrorLogin = ApiErrorHelper.LimpiarMensaje(rawBody);
                return false;
            }

            var data = JsonSerializer.Deserialize<LoginResponseDto>(rawBody, _jsonOptions);
            if (data is null || string.IsNullOrWhiteSpace(data.Token))
            {
                UltimoErrorLogin = "No se recibió un token de sesión válido del servidor.";
                return false;
            }

            TokenJwt = data.Token;
            _http.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", TokenJwt);

            var claims = ExtraerClaimsDeJwt(TokenJwt);

            var idStr = BuscarClaim(claims, "nameid", ClaimTypes.NameIdentifier, "sub", "id");
            int.TryParse(idStr, out var userId);

            var nombre = BuscarClaim(claims, "unique_name", ClaimTypes.Name, "nombre", "name") ?? username;
            var rolJwt = BuscarClaim(claims, "role", ClaimTypes.Role, "rol") ?? string.Empty;
            var sucursalIdStr = BuscarClaim(claims, "sucursalId", "SucursalId", "sedeId");
            int? sucursalId = int.TryParse(sucursalIdStr, out var sid) ? sid : null;

            string? sucursalNombre = null;
            if (userId > 0)
            {
                var userResp = await _http.GetAsync($"api/Auth/{userId}");
                if (userResp.IsSuccessStatusCode)
                {
                    var perfil = await userResp.Content.ReadFromJsonAsync<LoginResponseDto>(_jsonOptions);
                    if (perfil is not null)
                    {
                        if (!string.IsNullOrWhiteSpace(perfil.Nombre)) nombre = perfil.Nombre;
                        if (!string.IsNullOrWhiteSpace(perfil.Rol)) rolJwt = perfil.Rol;
                        if (perfil.SucursalId.HasValue) sucursalId = perfil.SucursalId;
                        sucursalNombre = perfil.SucursalNombre;
                    }
                }
            }

            var esAdmin = rolJwt.StartsWith("Admin", StringComparison.OrdinalIgnoreCase) ||
                          rolJwt.Equals("Dueña", StringComparison.OrdinalIgnoreCase) ||
                          rolJwt == "1";

            if (!esAdmin && sucursalId is null && !string.IsNullOrWhiteSpace(sucursalNombre))
            {
                sucursalId = sucursalNombre.Contains("2039") || sucursalNombre.Contains("2") ? 2 : 1;
            }

            UsuarioActual = new UsuarioDto
            {
                Id = userId > 0 ? userId : 1,
                NombreCompleto = nombre,
                Username = username,
                Rol = esAdmin ? RolUsuario.Admin : RolUsuario.Cajero,
                SedeId = esAdmin ? null : sucursalId,
                NombreSede = esAdmin
                    ? "Consolidado"
                    : (!string.IsNullOrWhiteSpace(sucursalNombre)
                        ? sucursalNombre
                        : (sucursalId == 2 ? "Local 2039" : "Local 2003")),
                Activo = true
            };

            SedeFiltroId = UsuarioActual.SedeId;
            NotifyStateChanged();
            return true;
        }
        catch (Exception ex)
        {
            UltimoErrorLogin = ApiErrorHelper.LimpiarMensaje(ex.Message);
            Console.WriteLine($"[Login API Excepción] {UltimoErrorLogin}");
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
        UltimoErrorLogin = null;
        _http.DefaultRequestHeaders.Authorization = null;
        UsuarioActual = null;
        SedeFiltroId = null;
        NotifyStateChanged();
    }

    private void NotifyStateChanged() => OnChange?.Invoke();

    private static Dictionary<string, string> ExtraerClaimsDeJwt(string jwt)
    {
        var resultado = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var partes = jwt.Split('.');
        if (partes.Length < 2) return resultado;

        var payload = partes[1].Replace('-', '+').Replace('_', '/');
        switch (payload.Length % 4)
        {
            case 2: payload += "=="; break;
            case 3: payload += "="; break;
        }

        var jsonBytes = Convert.FromBase64String(payload);
        using var doc = JsonDocument.Parse(jsonBytes);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            resultado[prop.Name] = prop.Value.ToString();
        }
        return resultado;
    }

    private static string? BuscarClaim(Dictionary<string, string> claims, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (claims.TryGetValue(k, out var val) && !string.IsNullOrWhiteSpace(val))
                return val;
        }
        return null;
    }
}
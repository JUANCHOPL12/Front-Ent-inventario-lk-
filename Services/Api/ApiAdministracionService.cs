using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using TecnologiaDigitalLK.Models;
using TecnologiaDigitalLK.Services.Interfaces;

namespace TecnologiaDigitalLK.Services.Api;

public class ApiAdministracionService : IAdministracionService
{
    private readonly HttpClient _http;
    private readonly IUserSessionService _session;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly List<SedeDto> _sedes = new()
    {
        new SedeDto { Id = 1, Nombre = "Local 2003", Direccion = "C.C. Sanandrexitos Piso 2 • Local 2003", Activa = true },
        new SedeDto { Id = 2, Nombre = "Local 2039", Direccion = "C.C. Sanandrexitos Piso 2 • Local 2039", Activa = true }
    };

    public ApiAdministracionService(HttpClient http, IUserSessionService session)
    {
        _http = http;
        _session = session;
    }

    private void AdjuntarToken()
    {
        if (_session is ApiUserSessionService apiSession && !string.IsNullOrWhiteSpace(apiSession.TokenJwt))
        {
            _http.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", apiSession.TokenJwt);
        }
    }

    public Task<List<SedeDto>> ObtenerSedesAsync()
        => Task.FromResult(_sedes.ToList());

    public Task GuardarSedeAsync(SedeDto sede)
    {
        var existente = _sedes.FirstOrDefault(s => s.Id == sede.Id);
        if (existente is not null)
        {
            existente.Nombre = sede.Nombre;
            existente.Direccion = sede.Direccion;
            existente.Activa = sede.Activa;
        }
        return Task.CompletedTask;
    }

    public async Task<List<UsuarioDto>> ObtenerUsuariosAsync()
    {
        AdjuntarToken();
        var response = await _http.GetAsync("api/Usuarios");
        var rawJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Error {(int)response.StatusCode} al consultar usuarios: {rawJson}");
        }

        var listaApi = JsonSerializer.Deserialize<List<UsuarioListaApiDto>>(rawJson, _jsonOptions) ?? new();

        return listaApi.Select(u =>
        {
            var esAdmin = !string.IsNullOrWhiteSpace(u.Rol) &&
                          u.Rol.StartsWith("Admin", StringComparison.OrdinalIgnoreCase);

            int sedeFinal = ResolverSedeIdDesdeNombre(u.SucursalNombre);

            return new UsuarioDto
            {
                Id = u.Id,
                NombreCompleto = !string.IsNullOrWhiteSpace(u.Nombre) ? u.Nombre : u.Username,
                Username = u.Username,
                Rol = esAdmin ? RolUsuario.Admin : RolUsuario.Cajero,
                SedeId = esAdmin ? null : sedeFinal,
                NombreSede = esAdmin
                    ? "Todos los Locales"
                    : (!string.IsNullOrWhiteSpace(u.SucursalNombre)
                        ? u.SucursalNombre
                        : (sedeFinal == 2 ? "Local 2039" : "Local 2003")),
                Activo = u.Activo
            };
        }).ToList();
    }

    public async Task GuardarUsuarioAsync(UsuarioDto usuario)
    {
        AdjuntarToken();

        if (usuario.Id == 0)
        {
            // CREAR NUEVO USUARIO -> POST /api/Auth/Registrar
            var clave = (usuario.PasswordTemporal ?? string.Empty).Trim();
            if (clave.Length < 8)
            {
                throw new Exception("La contraseña debe tener al menos 8 caracteres (ej. Cajero123*).");
            }

            var payloadCrear = new RegistrarUsuarioRequestDto
            {
                Nombre = usuario.NombreCompleto.Trim(),
                Username = usuario.Username.Trim(),
                PasswordHash = clave,
                Rol = usuario.Rol == RolUsuario.Admin ? "Admin" : "Cajero",
                SucursalId = usuario.Rol == RolUsuario.Admin ? 1 : (usuario.SedeId ?? 1)
            };

            var response = await _http.PostAsJsonAsync("api/Auth/Registrar", payloadCrear);
            var body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception($"Error {(int)response.StatusCode} al registrar: {body}");
            }
        }
        else
        {
            // EDITAR USUARIO EXISTENTE -> PUT /api/Usuarios/{id}
            var payloadEditar = new ActualizarUsuarioApiDto
            {
                Nombre = usuario.NombreCompleto.Trim(),
                Username = usuario.Username.Trim(),
                Rol = usuario.Rol == RolUsuario.Admin ? "Admin" : "Cajero",
                SucursalId = usuario.Rol == RolUsuario.Admin ? 1 : (usuario.SedeId ?? 1)
            };

            var response = await _http.PutAsJsonAsync($"api/Usuarios/{usuario.Id}", payloadEditar);
            var body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception($"Error {(int)response.StatusCode} al actualizar usuario: {body}");
            }
        }
    }

    // PATCH /api/Usuarios/{id}/cambiar-estado?nuevoEstado=true|false
    public async Task CambiarEstadoUsuarioAsync(int id, bool nuevoEstado)
    {
        AdjuntarToken();
        var url = $"api/Usuarios/{id}/cambiar-estado?nuevoEstado={nuevoEstado.ToString().ToLowerInvariant()}";
        var request = new HttpRequestMessage(HttpMethod.Patch, url);
        var response = await _http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new Exception($"Error {(int)response.StatusCode} al cambiar estado: {body}");
        }
    }

    private static int ResolverSedeIdDesdeNombre(string? sucursalNombre)
    {
        if (string.IsNullOrWhiteSpace(sucursalNombre)) return 1;

        if (sucursalNombre.Contains("2039", StringComparison.OrdinalIgnoreCase) ||
            sucursalNombre.Contains("Norte", StringComparison.OrdinalIgnoreCase) ||
            sucursalNombre.Contains("Secundaria", StringComparison.OrdinalIgnoreCase) ||
            sucursalNombre.Contains("2", StringComparison.OrdinalIgnoreCase))
        {
            return 2;
        }

        return 1;
    }

    // Contrato exacto de GET /api/Usuarios
    private sealed class UsuarioListaApiDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Rol { get; set; } = string.Empty;
        public bool Activo { get; set; } = true;
        public string? SucursalNombre { get; set; }
    }

    // Contrato exacto de PUT /api/Usuarios/{id}
    private sealed class ActualizarUsuarioApiDto
    {
        public string Nombre { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Rol { get; set; } = string.Empty;
        public int SucursalId { get; set; }
    }
}
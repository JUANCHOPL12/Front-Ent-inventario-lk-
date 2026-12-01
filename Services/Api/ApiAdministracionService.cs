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
        new SedeDto { Id = 1, Nombre = "Local 1 - Sede Principal", Direccion = "C.C. Sanandrexitos Piso 2 • Local 2003", Activa = true },
        new SedeDto { Id = 2, Nombre = "Local 2 - Sucursal Norte", Direccion = "C.C. Sanandrexitos Piso 2 • Local 2039", Activa = true }
    };

    private readonly List<UsuarioDto> _usuariosCache = new();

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
        if (_usuariosCache.Count == 0)
        {
            AdjuntarToken();
            for (int id = 1; id <= 20; id++)
            {
                try
                {
                    var resp = await _http.GetAsync($"api/Auth/{id}");
                    if (!resp.IsSuccessStatusCode) continue;

                    var perfil = await resp.Content.ReadFromJsonAsync<LoginResponseDto>(_jsonOptions);
                    if (perfil is null || string.IsNullOrWhiteSpace(perfil.Username)) continue;

                    var esAdmin = !string.IsNullOrWhiteSpace(perfil.Rol) &&
                                  perfil.Rol.StartsWith("Admin", StringComparison.OrdinalIgnoreCase);

                    int? sedeId = perfil.SucursalId;
                    if (!esAdmin && sedeId is null && !string.IsNullOrWhiteSpace(perfil.SucursalNombre))
                        sedeId = perfil.SucursalNombre.Contains("2039") || perfil.SucursalNombre.Contains("2") ? 2 : 1;

                    _usuariosCache.Add(new UsuarioDto
                    {
                        Id = perfil.Id > 0 ? perfil.Id : id,
                        NombreCompleto = !string.IsNullOrWhiteSpace(perfil.Nombre) ? perfil.Nombre : perfil.Username,
                        Username = perfil.Username,
                        Rol = esAdmin ? RolUsuario.Admin : RolUsuario.Cajero,
                        SedeId = esAdmin ? null : (sedeId ?? 1),
                        NombreSede = esAdmin
                            ? "Todos los Locales"
                            : (!string.IsNullOrWhiteSpace(perfil.SucursalNombre)
                                ? perfil.SucursalNombre
                                : (sedeId == 2 ? "Local 2039" : "Local 2003")),
                        Activo = perfil.Activo
                    });
                }
                catch
                {
                    break;
                }
            }
        }

        return _usuariosCache.ToList();
    }

    public async Task GuardarUsuarioAsync(UsuarioDto usuario)
    {
        if (usuario.Id == 0)
        {
            var clave = (usuario.PasswordTemporal ?? string.Empty).Trim();
            if (clave.Length < 8)
            {
                throw new Exception("La contraseña debe tener al menos 8 caracteres (ej. Cajero123*).");
            }

            AdjuntarToken();

            var payload = new RegistrarUsuarioRequestDto
            {
                Nombre = usuario.NombreCompleto.Trim(),
                Username = usuario.Username.Trim(),
                PasswordHash = clave,
                Rol = usuario.Rol == RolUsuario.Admin ? "Admin" : "Cajero",
                SucursalId = usuario.SedeId ?? 1
            };

            var response = await _http.PostAsJsonAsync("api/Auth/Registrar", payload);
            var body = await response.Content.ReadAsStringAsync();
            Console.WriteLine($"[Registrar API] Status: {(int)response.StatusCode} | Body: {body}");

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception($"Error {(int)response.StatusCode} al registrar: {body}");
            }

            _usuariosCache.Clear();
        }
        else
        {
            var existente = _usuariosCache.FirstOrDefault(u => u.Id == usuario.Id);
            if (existente is not null)
            {
                existente.NombreCompleto = usuario.NombreCompleto;
                existente.Username = usuario.Username;
                existente.Rol = usuario.Rol;
                existente.SedeId = usuario.SedeId;
                existente.Activo = usuario.Activo;
            }
        }
    }
}
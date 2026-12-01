using System.Text.Json.Serialization;

namespace TecnologiaDigitalLK.Models;

// Exactamente lo que pide POST /api/Auth/Login
public class LoginRequestDto
{
    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    [JsonPropertyName("passwordHash")]
    public string PasswordHash { get; set; } = string.Empty;
}

// Exactamente lo que pide POST /api/Auth/Registrar
public class RegistrarUsuarioRequestDto
{
    [JsonPropertyName("nombre")]
    public string Nombre { get; set; } = string.Empty;

    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    [JsonPropertyName("passwordHash")]
    public string PasswordHash { get; set; } = string.Empty;

    [JsonPropertyName("rol")]
    public string Rol { get; set; } = string.Empty;

    [JsonPropertyName("sucursalId")]
    public int SucursalId { get; set; }
}

// Respuesta esperada de POST /api/Auth/Login o GET /api/Auth/{id}
public class LoginResponseDto
{
    public string? Token { get; set; }
    public int Id { get; set; }
    public string? Nombre { get; set; }
    public string? Username { get; set; }
    public string? Rol { get; set; }
    public bool Activo { get; set; } = true;
    public int? SucursalId { get; set; }
    public string? SucursalNombre { get; set; }
}
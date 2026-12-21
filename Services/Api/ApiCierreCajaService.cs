using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using TecnologiaDigitalLK.Models;
using TecnologiaDigitalLK.Services.Interfaces;

namespace TecnologiaDigitalLK.Services.Api;

public class ApiCierreCajaService : ICierreCajaService
{
    private readonly HttpClient _http;
    private readonly IUserSessionService _session;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public event Action? OnGastosChanged;

    public ApiCierreCajaService(HttpClient http, IUserSessionService session)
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

    private static DateTime ConvertirALocal(DateTime fechaApi)
    {
        if (fechaApi == default)
            return DateTime.Now;

        return fechaApi.Kind switch
        {
            DateTimeKind.Utc => fechaApi.ToLocalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(fechaApi, DateTimeKind.Utc).ToLocalTime(),
            _ => fechaApi
        };
    }

    public async Task RegistrarGastoAsync(GastoOperativoDto gasto)
    {
        if (string.IsNullOrWhiteSpace(gasto.Concepto))
            throw new Exception("La descripción/concepto del gasto es obligatoria.");

        if (gasto.Monto <= 0)
            throw new Exception("El monto del gasto debe ser mayor a cero.");

        AdjuntarToken();

        // Payload exacto del Swagger: { "descripcion": "string", "monto": 1 }
        var payload = new CrearGastoRequestDto
        {
            Descripcion = gasto.Concepto.Trim(),
            Monto = gasto.Monto
        };

        var response = await _http.PostAsJsonAsync("api/Gasto", payload);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception(ApiErrorHelper.LimpiarMensaje(body));

        OnGastosChanged?.Invoke();
    }

    public async Task<List<GastoOperativoDto>> ObtenerGastosAsync(DateTime? fecha = null, int? sedeId = null)
    {
        AdjuntarToken();

        var queryParams = new List<string>();
        if (fecha.HasValue)
        {
            string fechaIso = fecha.Value.Date.ToString("yyyy-MM-ddTHH:mm:ss");
            queryParams.Add($"fecha={Uri.EscapeDataString(fechaIso)}");
        }

        if (sedeId.HasValue && sedeId.Value > 0)
        {
            queryParams.Add($"sucursalId={sedeId.Value}");
        }

        string url = queryParams.Count > 0
            ? $"api/Gasto?{string.Join("&", queryParams)}"
            : "api/Gasto";

        var response = await _http.GetAsync(url);
        var rawJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception(ApiErrorHelper.LimpiarMensaje(rawJson));

        var listaApi = JsonSerializer.Deserialize<List<GastoApiResponse>>(rawJson, _jsonOptions) ?? new();

        var resultado = listaApi
            .Where(g => g.Activo != false)
            .Select(g =>
            {
                string concepto = g.Descripcion ?? g.Concepto ?? "Gasto operativo";

                int sedeRealId = g.SucursalId > 0
                    ? g.SucursalId
                    : (!string.IsNullOrWhiteSpace(g.SucursalNombre) &&
                       (g.SucursalNombre.Contains("2039", StringComparison.OrdinalIgnoreCase) ||
                        g.SucursalNombre.Contains("Secundaria", StringComparison.OrdinalIgnoreCase) ||
                        g.SucursalNombre.Contains("2", StringComparison.OrdinalIgnoreCase)))
                        ? 2
                        : 1;

                string sedeRealNombre = !string.IsNullOrWhiteSpace(g.SucursalNombre)
                    ? g.SucursalNombre
                    : (sedeRealId == 2 ? "Local 2039" : "Local 2003");

                DateTime fechaCruda = g.Fecha != default
                    ? g.Fecha
                    : (g.FechaHora != default ? g.FechaHora : DateTime.UtcNow);

                return new GastoOperativoDto
                {
                    Id = g.Id,
                    Fecha = ConvertirALocal(fechaCruda),
                    SedeId = sedeRealId,
                    SedeNombre = sedeRealNombre,
                    Concepto = concepto,
                    Monto = g.Monto,
                    RegistradoPor = g.UsuarioNombre ?? "Sistema",
                    Activo = g.Activo ?? true
                };
            });

        if (sedeId.HasValue && sedeId.Value > 0)
        {
            resultado = resultado.Where(g => g.SedeId == sedeId.Value);
        }

        if (fecha.HasValue)
        {
            DateTime diaBuscado = fecha.Value.Date;
            resultado = resultado.Where(g => g.Fecha.Date == diaBuscado);
        }

        return resultado
            .OrderByDescending(g => g.Fecha)
            .ToList();
    }

    public async Task<CierreDiarioReporteDto> ObtenerCierreDiarioReporteAsync()
    {
        AdjuntarToken();

        var response = await _http.GetAsync("api/Reportes/cierre-diario");
        var rawJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception(ApiErrorHelper.LimpiarMensaje(rawJson));

        var reporte = JsonSerializer.Deserialize<CierreDiarioReporteDto>(rawJson, _jsonOptions)
            ?? throw new Exception("No se pudo leer la respuesta del reporte de cierre diario.");

        reporte.FechaConsultada = ConvertirALocal(reporte.FechaConsultada);
        return reporte;
    }

    // DTO interno para deserializar la respuesta de Swagger
    private sealed class GastoApiResponse
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public DateTime FechaHora { get; set; }
        public int SucursalId { get; set; }
        public string? SucursalNombre { get; set; }
        public string? Descripcion { get; set; }
        public string? Concepto { get; set; }
        public decimal Monto { get; set; }
        public string? UsuarioNombre { get; set; }
        public bool? Activo { get; set; }
    }
}
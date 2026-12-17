using System.Net.Http.Headers;
using System.Text.Json;
using TecnologiaDigitalLK.Models;
using TecnologiaDigitalLK.Services.Interfaces;

namespace TecnologiaDigitalLK.Services.Api;

public interface IReportesService
{
    Task<CierreDiarioReporteDto?> ObtenerCierreDiarioAsync();
    Task<AlertasSucursalResponseDto?> ObtenerAlertasAsync(int sucursalId);
    Task<string> ObtenerAlertasRawAsync(int sucursalId);
    Task<string> ObtenerBalanceGeneralRawAsync(
        DateTime? fechaInicio = null,
        DateTime? fechaFin = null,
        int? sucursalId = null,
        int? metodoPagoId = null);
}

public class ApiReportesService : IReportesService
{
    private readonly HttpClient _http;
    private readonly IUserSessionService _session;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ApiReportesService(HttpClient http, IUserSessionService session)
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

    public async Task<CierreDiarioReporteDto?> ObtenerCierreDiarioAsync()
    {
        AdjuntarToken();
        var response = await _http.GetAsync("api/Reportes/cierre-diario");
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} en cierre diario: {body}");

        var dto = JsonSerializer.Deserialize<CierreDiarioReporteDto>(body, _jsonOptions);
        if (dto != null && dto.FechaConsultada != default)
        {
            dto.FechaConsultada = DateTime.SpecifyKind(dto.FechaConsultada, DateTimeKind.Utc).ToLocalTime();
        }
        return dto;
    }

    public async Task<AlertasSucursalResponseDto?> ObtenerAlertasAsync(int sucursalId)
    {
        string raw = await ObtenerAlertasRawAsync(sucursalId);
        var dto = JsonSerializer.Deserialize<AlertasSucursalResponseDto>(raw, _jsonOptions);

        if (dto?.BajaRotacion != null)
        {
            foreach (var item in dto.BajaRotacion)
            {
                if (item.UltimaFechaVenta.HasValue && item.UltimaFechaVenta.Value != default)
                {
                    item.UltimaFechaVenta = DateTime
                        .SpecifyKind(item.UltimaFechaVenta.Value, DateTimeKind.Utc)
                        .ToLocalTime();
                }
            }
        }

        return dto;
    }

    public async Task<string> ObtenerAlertasRawAsync(int sucursalId)
    {
        AdjuntarToken();
        var response = await _http.GetAsync($"api/Reportes/alertas/{sucursalId}");
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} en alertas: {body}");

        return body;
    }

    public async Task<string> ObtenerBalanceGeneralRawAsync(
        DateTime? fechaInicio = null,
        DateTime? fechaFin = null,
        int? sucursalId = null,
        int? metodoPagoId = null)
    {
        AdjuntarToken();

        var query = new List<string>();
        if (fechaInicio.HasValue)
            query.Add($"FechaInicio={Uri.EscapeDataString(fechaInicio.Value.ToString("yyyy-MM-ddTHH:mm:ss"))}");
        if (fechaFin.HasValue)
            query.Add($"FechaFin={Uri.EscapeDataString(fechaFin.Value.ToString("yyyy-MM-ddTHH:mm:ss"))}");
        if (sucursalId.HasValue && sucursalId.Value > 0)
            query.Add($"SucursalId={sucursalId.Value}");
        if (metodoPagoId.HasValue && metodoPagoId.Value > 0)
            query.Add($"MetodoPagoId={metodoPagoId.Value}");

        string url = query.Count > 0
            ? $"api/Reportes/balance-general?{string.Join("&", query)}"
            : "api/Reportes/balance-general";

        var response = await _http.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} en balance general: {body}");

        return body;
    }
}
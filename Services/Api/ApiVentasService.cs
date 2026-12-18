using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using TecnologiaDigitalLK.Models;
using TecnologiaDigitalLK.Services.Interfaces;

namespace TecnologiaDigitalLK.Services.Api;

public class ApiVentasService : IVentasService
{
    private readonly HttpClient _http;
    private readonly IUserSessionService _session;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public event Action? OnVentasChanged;

    public ApiVentasService(HttpClient http, IUserSessionService session)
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

    public async Task<(bool Exito, string Mensaje, VentaDto? Venta)> RegistrarVentaAsync(VentaDto nuevaVenta)
    {
        if (nuevaVenta.Detalles is null || !nuevaVenta.Detalles.Any())
            return (false, "El carrito está vacío.", null);

        if (nuevaVenta.Detalles.Any(d => d.EsDebajoDelCosto))
            return (false, "Bloqueado: Hay productos con precio inferior al costo de adquisición.", null);

        try
        {
            AdjuntarToken();

            int metodoPagoId = nuevaVenta.MetodoPagoId > 0
                ? nuevaVenta.MetodoPagoId
                : (nuevaVenta.MetodoPago ?? "Efectivo").Trim().ToLowerInvariant() switch
                {
                    var m when m.Contains("transfer") || m.Contains("nequi") || m.Contains("davi") || m.Contains("bancolombia") => 2,
                    var m when m.Contains("tarjet") || m.Contains("datá") || m.Contains("data") => 3,
                    _ => 1
                };

            int sucursalId = nuevaVenta.SedeId > 0
                ? nuevaVenta.SedeId
                : (_session.UsuarioActual?.SedeId ?? 1);

            var payload = new
            {
                sucursalId,
                metodoPagoId,
                detallesVenta = nuevaVenta.Detalles.Select(d => new
                {
                    productoId = d.ProductoId,
                    cantidad = d.Cantidad,
                    tipoTarifa = d.TarifaAplicada == TipoTarifa.PorMayor ? "Mayor" : "Detal",
                    precioVendido = d.PrecioFinalUnitario
                }).ToList()
            };

            var response = await _http.PostAsJsonAsync("api/Venta", payload);
            var body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                return (false, $"Error {(int)response.StatusCode} al registrar venta: {body}", null);

            nuevaVenta.Fecha = DateTime.Now;
            nuevaVenta.SedeId = sucursalId;
            nuevaVenta.MetodoPagoId = metodoPagoId;
            nuevaVenta.TotalVenta = nuevaVenta.Detalles.Sum(d => d.Subtotal);
            nuevaVenta.GananciaNetaTotal = nuevaVenta.Detalles.Sum(d => d.GananciaLinea);

            try
            {
                var ventaApi = JsonSerializer.Deserialize<VentaApiResponse>(body, _jsonOptions);
                if (ventaApi != null && ventaApi.Id > 0)
                {
                    nuevaVenta.Id = ventaApi.Id;
                    nuevaVenta.NumeroFactura = $"VTA-{ventaApi.Id:D5}";
                    if (ventaApi.FechaHora != default)
                        nuevaVenta.Fecha = DateTime.SpecifyKind(ventaApi.FechaHora, DateTimeKind.Utc).ToLocalTime();
                }
            }
            catch
            {
                if (string.IsNullOrWhiteSpace(nuevaVenta.NumeroFactura))
                    nuevaVenta.NumeroFactura = $"VTA-{DateTime.Now:HHmmss}";
            }

            OnVentasChanged?.Invoke();
            return (true, $"Venta {nuevaVenta.NumeroFactura} registrada en el backend.", nuevaVenta);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, null);
        }
    }

    public async Task<List<VentaDto>> ObtenerVentasAsync(DateTime? fecha = null, int? sedeId = null)
    {
        AdjuntarToken();

        // Pedimos las ventas sin recortar por fecha UTC del servidor
        var response = await _http.GetAsync("api/Venta");
        var rawJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} al consultar ventas: {rawJson}");

        var listaApi = JsonSerializer.Deserialize<List<VentaApiResponse>>(rawJson, _jsonOptions) ?? new();

        var resultado = listaApi
            .Where(v => v.Activo)
            .Select(v =>
            {
                int sedeRealId = v.SucursalId > 0
                    ? v.SucursalId
                    : (!string.IsNullOrWhiteSpace(v.SucursalNombre) &&
                       (v.SucursalNombre.Contains("2039", StringComparison.OrdinalIgnoreCase) ||
                        v.SucursalNombre.Contains("Secundaria", StringComparison.OrdinalIgnoreCase) ||
                        v.SucursalNombre.Contains("2", StringComparison.OrdinalIgnoreCase)))
                        ? 2
                        : 1;

                string sedeRealNombre = sedeRealId == 2 ? "Local 2039" : "Local 2003";

                return new VentaDto
                {
                    Id = v.Id,
                    NumeroFactura = $"VTA-{v.Id:D5}",
                    Fecha = v.FechaHora != default
                        ? DateTime.SpecifyKind(v.FechaHora, DateTimeKind.Utc).ToLocalTime()
                        : DateTime.Now,
                    SedeId = sedeRealId,
                    SedeNombre = sedeRealNombre,
                    CajeroNombre = string.IsNullOrWhiteSpace(v.UsuarioNombre) ? "Cajero" : v.UsuarioNombre,
                    MetodoPago = string.IsNullOrWhiteSpace(v.MetodoDePagoNombre) ? "Efectivo" : v.MetodoDePagoNombre,
                    TotalVenta = v.TotalVenta,
                    GananciaNetaTotal = v.UtilidadNetaTotal,
                    Detalles = v.DetallesVenta?.Select(d => new DetalleVentaDto
                    {
                        ProductoNombre = d.ProductoNombre ?? string.Empty,
                        Cantidad = d.Cantidad,
                        TarifaAplicada = string.Equals(d.TipoTarifa, "Mayor", StringComparison.OrdinalIgnoreCase)
                            ? TipoTarifa.PorMayor
                            : TipoTarifa.Detal,
                        CostoUnitarioSnapshot = d.CostoHistorico,
                        PrecioListaUnitario = d.PrecioVendido,
                        PrecioFinalUnitario = d.PrecioVendido
                    }).ToList() ?? new()
                };
            });

        if (sedeId.HasValue && sedeId.Value > 0)
        {
            resultado = resultado.Where(v => v.SedeId == sedeId.Value);
        }

        if (fecha.HasValue)
        {
            resultado = resultado.Where(v => v.Fecha.Date == fecha.Value.Date);
        }

        return resultado
            .OrderByDescending(v => v.Fecha)
            .ToList();
    }

    // DTOs internos exactos según el JSON de Swagger
    private sealed class VentaApiResponse
    {
        public int Id { get; set; }
        public DateTime FechaHora { get; set; }
        public int SucursalId { get; set; }
        public string? SucursalNombre { get; set; }
        public string? UsuarioNombre { get; set; }
        public string? MetodoDePagoNombre { get; set; }
        public decimal TotalVenta { get; set; }
        public decimal UtilidadNetaTotal { get; set; }
        public bool Activo { get; set; } = true;
        public List<DetalleVentaApiDto>? DetallesVenta { get; set; }
    }

    private sealed class DetalleVentaApiDto
    {
        public string? ProductoNombre { get; set; }
        public int Cantidad { get; set; }
        public string? TipoTarifa { get; set; }
        public decimal CostoHistorico { get; set; }
        public decimal PrecioVendido { get; set; }
        public decimal Subtotal { get; set; }
        public decimal UtilidadNeta { get; set; }
    }
}
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using TecnologiaDigitalLK.Models;
using TecnologiaDigitalLK.Services.Interfaces;

namespace TecnologiaDigitalLK.Services.Api;

public class ApiInventarioService : IInventarioService
{
    private readonly HttpClient _http;
    private readonly IUserSessionService _session;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public event Action? OnInventarioChanged;

    public ApiInventarioService(HttpClient http, IUserSessionService session)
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

    private void NotificarCambio() => OnInventarioChanged?.Invoke();

    // =========================================================================
    // 1. CATEGORÍAS -> /api/Categoria
    // =========================================================================
    public async Task<List<CategoriaDto>> ObtenerCategoriasAsync()
    {
        AdjuntarToken();
        var response = await _http.GetAsync("api/Categoria");
        var rawJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} al consultar categorías: {rawJson}");

        var lista = JsonSerializer.Deserialize<List<CategoriaApiDto>>(rawJson, _jsonOptions) ?? new();

        return lista.Select(c => new CategoriaDto
        {
            Id = c.Id,
            Nombre = c.Nombre,
            Activa = c.Activo
        }).ToList();
    }

    public async Task GuardarCategoriaAsync(CategoriaDto categoria)
    {
        AdjuntarToken();
        var payload = new { nombre = categoria.Nombre.Trim() };

        HttpResponseMessage response = categoria.Id == 0
            ? await _http.PostAsJsonAsync("api/Categoria", payload)
            : await _http.PutAsJsonAsync($"api/Categoria/{categoria.Id}", payload);

        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} al guardar categoría: {body}");

        NotificarCambio();
    }

    public async Task CambiarEstadoCategoriaAsync(int categoriaId, bool activo)
    {
        AdjuntarToken();
        var url = $"api/Categoria/{categoriaId}/cambiar-estado?nuevoEstado={activo.ToString().ToLowerInvariant()}";
        var response = await _http.SendAsync(new HttpRequestMessage(HttpMethod.Patch, url));
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} al cambiar estado de categoría: {body}");

        NotificarCambio();
    }

    // =========================================================================
    // 2. PRODUCTOS E INVENTARIO POR SUCURSAL -> /api/Producto
    // =========================================================================
   public async Task<List<ProductoDto>> ObtenerProductosAsync(bool incluirInactivos = true)
{
    AdjuntarToken();

    var categoriasTask = ObtenerCategoriasAsync();
    var activosTask = _http.GetAsync("api/Producto?Activo=true");
    var inactivosTask = incluirInactivos
        ? _http.GetAsync("api/Producto?Activo=false")
        : Task.FromResult<HttpResponseMessage?>(null);

    await Task.WhenAll(categoriasTask, activosTask, inactivosTask);

    var categorias = await categoriasTask;
    var respActivos = await activosTask;
    var rawActivos = await respActivos.Content.ReadAsStringAsync();

    if (!respActivos.IsSuccessStatusCode)
        throw new Exception($"Error {(int)respActivos.StatusCode} al consultar productos: {rawActivos}");

    var listaActivos = JsonSerializer.Deserialize<List<ProductoApiDto>>(rawActivos, _jsonOptions) ?? new();
    var resultado = listaActivos.Select(p => MapearProducto(p, categorias, true)).ToList();

    if (incluirInactivos && await inactivosTask is { } respInactivos && respInactivos.IsSuccessStatusCode)
    {
        var rawInactivos = await respInactivos.Content.ReadAsStringAsync();
        var listaInactivos = JsonSerializer.Deserialize<List<ProductoApiDto>>(rawInactivos, _jsonOptions) ?? new();
        var idsActivos = resultado.Select(x => x.Id).ToHashSet();

        resultado.AddRange(listaInactivos
            .Where(p => !idsActivos.Contains(p.Id))
            .Select(p => MapearProducto(p, categorias, false)));
    }

    return resultado;
}

private ProductoDto MapearProducto(ProductoApiDto p, List<CategoriaDto> categorias, bool estadoActivo)
{
    var catMatch = categorias.FirstOrDefault(c =>
        string.Equals(c.Nombre?.Trim(), p.CategoriaNombre?.Trim(), StringComparison.OrdinalIgnoreCase));

    int stockLocal1 = 0;
    int stockLocal2 = 0;

    if (p.Stocks is not null)
    {
        foreach (var st in p.Stocks)
        {
            if (st.SucursalId == 2 ||
                (!string.IsNullOrWhiteSpace(st.SucursalNombre) && st.SucursalNombre.Contains("2039")))
            {
                stockLocal2 += st.CantidadActual;
            }
            else
            {
                stockLocal1 += st.CantidadActual;
            }
        }
    }

    string imagenCompleta = string.Empty;
    if (!string.IsNullOrWhiteSpace(p.ImagenRuta))
    {
        imagenCompleta = p.ImagenRuta.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? p.ImagenRuta
            : $"{_http.BaseAddress?.ToString().TrimEnd('/')}/{p.ImagenRuta.TrimStart('/')}";
    }

    return new ProductoDto
    {
        Id = p.Id,
        Codigo = string.IsNullOrWhiteSpace(p.Codigo) ? $"PRD-{p.Id:D4}" : p.Codigo,
        Nombre = p.Nombre,
        CategoriaId = catMatch?.Id ?? 0,
        CategoriaNombre = p.CategoriaNombre ?? "Sin categoría",
        ImagenUrl = imagenCompleta,
        StockLocal1 = stockLocal1,
        StockLocal2 = stockLocal2,
        CostoAdquisicion = p.CostoAdquisicion,
        PrecioDetal = p.PrecioDetal,
        PrecioPorMayor = p.PrecioMayor,
        Activo = p.Activo ?? estadoActivo
    };
}

    public Task GuardarProductoAsync(ProductoDto producto)
        => GuardarProductoConImagenAsync(producto, null, null, null);

    public async Task GuardarProductoConImagenAsync(
        ProductoDto producto,
        Stream? imagenStream,
        string? nombreArchivo,
        string? contentType)
    {
        AdjuntarToken();

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(producto.CategoriaId.ToString(CultureInfo.InvariantCulture)), "CategoriaId");
        form.Add(new StringContent(producto.Nombre.Trim()), "Nombre");
        form.Add(new StringContent(producto.CostoAdquisicion.ToString(CultureInfo.InvariantCulture)), "CostoAdquisicion");
        form.Add(new StringContent(producto.PrecioDetal.ToString(CultureInfo.InvariantCulture)), "PrecioDetal");
        form.Add(new StringContent(producto.PrecioPorMayor.ToString(CultureInfo.InvariantCulture)), "PrecioMayor");

        if (imagenStream is not null && !string.IsNullOrWhiteSpace(nombreArchivo))
        {
            var fileContent = new StreamContent(imagenStream);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType ?? "image/jpeg");
            form.Add(fileContent, "ImagenRuta", nombreArchivo);
        }

        HttpResponseMessage response = producto.Id == 0
            ? await _http.PostAsync("api/Producto", form)
            : await _http.PutAsync($"api/Producto/{producto.Id}", form);

        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} al guardar producto: {body}");

        NotificarCambio();
    }

    public async Task CambiarEstadoProductoAsync(int productoId, bool activo)
    {
        AdjuntarToken();
        var url = $"api/Producto/{productoId}/cambiar-estado?nuevoEstado={activo.ToString().ToLowerInvariant()}";
        var response = await _http.SendAsync(new HttpRequestMessage(HttpMethod.Patch, url));
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} al cambiar estado del producto: {body}");

        NotificarCambio();
    }

    // =========================================================================
    // 3. TRASLADOS ENTRE LOCALES -> /api/Traslado
    // =========================================================================
    public async Task<(bool Exito, string Mensaje)> RegistrarTrasladoAsync(
        int productoId,
        int sedeOrigenId,
        int sedeDestinoId,
        int cantidad,
        string usuario,
        string observacion)
    {
        if (sedeOrigenId == sedeDestinoId)
            return (false, "El local de origen y el de destino no pueden ser el mismo.");

        if (cantidad <= 0)
            return (false, "La cantidad a trasladar debe ser mayor a cero.");

        try
        {
            AdjuntarToken();

            var payload = new
            {
                sucursalOrigenId = sedeOrigenId,
                sucursalDestinoId = sedeDestinoId,
                observacion = string.IsNullOrWhiteSpace(observacion)
                    ? $"Traslado registrado por {usuario}"
                    : observacion.Trim(),
                detalles = new[]
                {
                    new
                    {
                        productoId,
                        cantidad
                    }
                }
            };

            var response = await _http.PostAsJsonAsync("api/Traslado", payload);
            var body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                return (false, $"Error {(int)response.StatusCode} al trasladar: {body}");

            NotificarCambio();
            return (true, "Traslado registrado y stock actualizado en ambos locales.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<List<TrasladoDto>> ObtenerHistorialTrasladosAsync()
    {
        AdjuntarToken();
        var response = await _http.GetAsync("api/Traslado");
        var rawJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} al consultar traslados: {rawJson}");

        var listaApi = JsonSerializer.Deserialize<List<TrasladoApiDto>>(rawJson, _jsonOptions) ?? new();
        var resultado = new List<TrasladoDto>();

        foreach (var t in listaApi)
        {
            if (t.Detalles is not null && t.Detalles.Count > 0)
            {
                foreach (var det in t.Detalles)
                {
                    resultado.Add(new TrasladoDto
                    {
                        Id = t.Id,
                        Fecha = t.FechaHora,
                        ProductoId = det.ProductoId,
                        ProductoNombre = det.ProductoNombre ?? $"Producto #{det.ProductoId}",
                        SedeOrigenId = t.SucursalOrigenNombre?.Contains("2039") == true ? 2 : 1,
                        SedeOrigenNombre = t.SucursalOrigenNombre ?? "Local 2003",
                        SedeDestinoId = t.SucursalDestinoNombre?.Contains("2039") == true ? 2 : 1,
                        SedeDestinoNombre = t.SucursalDestinoNombre ?? "Local 2039",
                        Cantidad = det.Cantidad,
                        UsuarioResponsable = t.UsuarioNombre ?? "Sistema",
                        Observacion = t.Observacion ?? string.Empty
                    });
                }
            }
            else
            {
                resultado.Add(new TrasladoDto
                {
                    Id = t.Id,
                    Fecha = t.FechaHora,
                    SedeOrigenNombre = t.SucursalOrigenNombre ?? "Local 2003",
                    SedeDestinoNombre = t.SucursalDestinoNombre ?? "Local 2039",
                    UsuarioResponsable = t.UsuarioNombre ?? "Sistema",
                    Observacion = t.Observacion ?? string.Empty
                });
            }
        }

        return resultado;
    }

    // =========================================================================
    // DTOs internos para deserializar la respuesta exacta de Swagger
    // =========================================================================
    private sealed class CategoriaApiDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public bool Activo { get; set; } = true;
    }

    private sealed class ProductoApiDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? CategoriaNombre { get; set; }
        public string? Codigo { get; set; }
        public string? ImagenRuta { get; set; }
        public decimal CostoAdquisicion { get; set; }
        public decimal PrecioDetal { get; set; }
        public decimal PrecioMayor { get; set; }
        public int StockTotal { get; set; }
        public bool? Activo { get; set; }
        public List<StockSucursalApiDto>? Stocks { get; set; }
    }

    private sealed class StockSucursalApiDto
    {
        public int SucursalId { get; set; }
        public string? SucursalNombre { get; set; }
        public int CantidadActual { get; set; }
    }

    private sealed class TrasladoApiDto
    {
        public int Id { get; set; }
        public DateTime FechaHora { get; set; }
        public string? SucursalOrigenNombre { get; set; }
        public string? SucursalDestinoNombre { get; set; }
        public string? UsuarioNombre { get; set; }
        public string? Observacion { get; set; }
        public List<DetalleTrasladoApiDto>? Detalles { get; set; }
    }

    private sealed class DetalleTrasladoApiDto
    {
        public int ProductoId { get; set; }
        public string? ProductoNombre { get; set; }
        public int Cantidad { get; set; }
    }
}
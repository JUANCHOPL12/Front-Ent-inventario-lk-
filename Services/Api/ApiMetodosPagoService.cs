using System.Net.Http.Headers;
using System.Text.Json;
using TecnologiaDigitalLK.Models;
using TecnologiaDigitalLK.Services.Interfaces;

namespace TecnologiaDigitalLK.Services.Api;

public interface IMetodosPagoService
{
    Task<List<MetodoPagoDto>> ObtenerMetodosPagoAsync();
}

public class ApiMetodosPagoService : IMetodosPagoService
{
    private readonly HttpClient _http;
    private readonly IUserSessionService _session;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ApiMetodosPagoService(HttpClient http, IUserSessionService session)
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

    public async Task<List<MetodoPagoDto>> ObtenerMetodosPagoAsync()
    {
        AdjuntarToken();
        var response = await _http.GetAsync("api/MetodosPago");
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Error {(int)response.StatusCode} en métodos de pago: {body}");

        var lista = JsonSerializer.Deserialize<List<MetodoPagoDto>>(body, _jsonOptions);
        return lista ?? new List<MetodoPagoDto>();
    }
}
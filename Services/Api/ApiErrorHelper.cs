using System.Text.Json;
using System.Text.RegularExpressions;

namespace TecnologiaDigitalLK.Services.Api;

public static class ApiErrorHelper
{
    /// <summary>
    /// Convierte respuestas JSON crudas del backend o excepciones HTTP en mensajes claros para el usuario.
    /// </summary>
    public static string LimpiarMensaje(string? mensajeCrudo)
    {
        if (string.IsNullOrWhiteSpace(mensajeCrudo))
            return "Ocurrió un error inesperado. Intenta de nuevo.";

        string texto = mensajeCrudo.Trim();

        // 1. Si viene dentro de un texto como "Error 400 al guardar categoría: {...}", extraemos el JSON
        int inicioJson = texto.IndexOf('{');
        int finJson = texto.LastIndexOf('}');

        if (inicioJson >= 0 && finJson > inicioJson)
        {
            string posibleJson = texto.Substring(inicioJson, finJson - inicioJson + 1);
            try
            {
                using var doc = JsonDocument.Parse(posibleJson);
                if (doc.RootElement.TryGetProperty("message", out var propMessage))
                {
                    var msg = propMessage.GetString();
                    if (!string.IsNullOrWhiteSpace(msg))
                        return DecodificarUnicode(msg);
                }
                if (doc.RootElement.TryGetProperty("title", out var propTitle))
                {
                    var title = propTitle.GetString();
                    if (!string.IsNullOrWhiteSpace(title))
                        return DecodificarUnicode(title);
                }
                if (doc.RootElement.TryGetProperty("error", out var propError))
                {
                    var err = propError.GetString();
                    if (!string.IsNullOrWhiteSpace(err))
                        return DecodificarUnicode(err);
                }
            }
            catch
            {
                // Si no es JSON válido, seguimos con el texto decodificado
            }
        }

        // 2. Decodificar secuencias unicode tipo \u00ED -> í, \u0027 -> '
        texto = DecodificarUnicode(texto);

        // 3. Traducir errores de red/timeout comunes a mensajes amigables
        if (texto.Contains("TaskCanceledException", StringComparison.OrdinalIgnoreCase) ||
            texto.Contains("timeout", StringComparison.OrdinalIgnoreCase))
            return "El servidor tardó demasiado en responder. Verifica que el túnel esté activo e intenta de nuevo.";

        if (texto.Contains("HttpRequestException", StringComparison.OrdinalIgnoreCase) ||
            texto.Contains("Connection refused", StringComparison.OrdinalIgnoreCase) ||
            texto.Contains("No se puede establecer una conexión", StringComparison.OrdinalIgnoreCase))
            return "No hay conexión con el servidor. Verifica tu internet y que el backend esté encendido.";

        return texto;
    }

    private static string DecodificarUnicode(string input)
    {
        return Regex.Replace(input, @"\\u(?<val>[0-9a-fA-F]{4})", match =>
            ((char)Convert.ToInt32(match.Groups["val"].Value, 16)).ToString());
    }
}
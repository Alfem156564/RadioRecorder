using RadioRecorder.Configuration;
using System.Text.Json;
using RadioRecorder.Models;

namespace RadioRecorder.Services;

/// <summary>
/// Persiste los errores en un JSON diario:
/// Recordings/Errores/{mes}-{día}/errores.json.
/// La ciudad es la clave principal y cada registro conserva sus apariciones
/// anteriores, incluso cuando se detiene y vuelve a iniciar la grabación.
/// </summary>
public static class RecordingErrorLogService
{
    private static readonly object Sync = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static void Register(RadioStation station, string message, DateTime occurredAt)
    {
        ArgumentNullException.ThrowIfNull(station);

        // El desfase solo afecta la fecha/hora lógica del registro y la carpeta del día.
        var logicalTime = occurredAt.AddHours(station.RecordingFileTimeOffsetHours);

        var city = string.IsNullOrWhiteSpace(station.City)
            ? "Sin ciudad"
            : station.City.Trim();

        var dayFolder = $"{GetSpanishMonthAbbreviation(logicalTime.Month)}-{logicalTime:dd}";
        var directory = Path.Combine(
            RecordingStorageSettings.RecordingsPath,
            "Errores",
            dayFolder);

        var filePath = Path.Combine(directory, "errores.json");

        var normalizedMessage = string.IsNullOrWhiteSpace(message)
            ? "Error sin descripción"
            : message.Trim();

        var stationName = string.IsNullOrWhiteSpace(station.Name)
            ? "Estación sin nombre"
            : station.Name.Trim();

        var abbreviation = string.IsNullOrWhiteSpace(station.Abbreviation)
            ? string.Empty
            : station.Abbreviation.Trim();

        lock (Sync)
        {
            // No se crea la carpeta ni el archivo al detener la grabación.
            // Este método solo se ejecuta cuando realmente se registra un error.
            // Si el archivo ya existe, primero se carga TODO su contenido para
            // acumular el nuevo evento sin perder los contadores ni horarios previos.
            var errorsByCity =
                new Dictionary<string, List<ErrorLogEntry>>(StringComparer.OrdinalIgnoreCase);

            if (File.Exists(filePath))
            {
                var json = File.ReadAllText(filePath);

                if (!string.IsNullOrWhiteSpace(json))
                {
                    errorsByCity =
                        JsonSerializer.Deserialize<Dictionary<string, List<ErrorLogEntry>>>(
                            json,
                            JsonOptions)
                        ?? new Dictionary<string, List<ErrorLogEntry>>(
                            StringComparer.OrdinalIgnoreCase);
                }
            }
            else
            {
                // El archivo se crea únicamente cuando se registra el primer error del día.
                Directory.CreateDirectory(directory);
            }

            var cityKey = errorsByCity.Keys.FirstOrDefault(key =>
                string.Equals(key, city, StringComparison.OrdinalIgnoreCase)) ?? city;

            if (!errorsByCity.TryGetValue(cityKey, out var cityErrors))
            {
                cityErrors = new List<ErrorLogEntry>();
                errorsByCity[cityKey] = cityErrors;
            }

            // Se identifica por siglas + estación + mensaje. Esto evita mezclar
            // emisoras diferentes que pudieran compartir nombre o mensaje.
            var existing = cityErrors.FirstOrDefault(item =>
                string.Equals(item.Abbreviation, abbreviation, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Estacion, stationName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Mensaje, normalizedMessage, StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                existing = new ErrorLogEntry
                {
                    Abbreviation = abbreviation,
                    Estacion = stationName,
                    Mensaje = normalizedMessage
                };

                cityErrors.Add(existing);
            }
            else if (string.IsNullOrWhiteSpace(existing.Abbreviation))
            {
                // Completa las siglas de registros antiguos cuando vuelvan a ocurrir.
                existing.Abbreviation = abbreviation;
            }

            existing.Numero++;
            existing.Horarios.Add(logicalTime.ToString("HH:mm:ss"));

            // Serializa el documento completo conservando los registros anteriores.
            // El temporal permite reemplazar el JSON de forma segura: nunca se pierde
            // el historial por escribir directamente sobre un archivo parcialmente.
            var serialized = JsonSerializer.Serialize(errorsByCity, JsonOptions);
            var temporaryPath = filePath + ".tmp";

            try
            {
                File.WriteAllText(temporaryPath, serialized);

                if (File.Exists(filePath))
                    File.Move(temporaryPath, filePath, true);
                else
                    File.Move(temporaryPath, filePath);
            }
            finally
            {
                // Si ocurrió una excepción, elimina el temporal incompleto.
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }
    }

    private static string GetSpanishMonthAbbreviation(int month)
    {
        string[] months =
        ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic"];

        return months[month - 1];
    }

    private sealed class ErrorLogEntry
    {
        public string Abbreviation { get; set; } = string.Empty;
        public string Estacion { get; set; } = string.Empty;
        public string Mensaje { get; set; } = string.Empty;
        public int Numero { get; set; }
        public List<string> Horarios { get; set; } = new();
    }
}

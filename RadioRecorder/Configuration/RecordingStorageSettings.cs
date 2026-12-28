using System.Text.Json;

namespace RadioRecorder.Configuration;

/// <summary>
/// Ruta persistente de almacenamiento. Se guarda fuera de bin/Debug y bin/Release,
/// por lo que permanece igual al cambiar la configuración de compilación.
/// </summary>
public static class RecordingStorageSettings
{
    private static readonly object Sync = new();

    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RadioRecorder");

    private static readonly string SettingsFile = Path.Combine(
        SettingsDirectory,
        "settings.json");

    private static string _recordingsPath = LoadPath();

    public static string RecordingsPath
    {
        get
        {
            lock (Sync)
                return _recordingsPath;
        }
    }

    public static void SetRecordingsPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("La ruta de grabaciones no puede estar vacía.", nameof(path));

        var fullPath = Path.GetFullPath(
            Environment.ExpandEnvironmentVariables(path.Trim()));

        lock (Sync)
        {
            Directory.CreateDirectory(SettingsDirectory);

            var settings = new StorageSettings
            {
                RecordingsPath = fullPath
            };

            var temporaryFile = SettingsFile + ".tmp";
            try
            {
                File.WriteAllText(
                    temporaryFile,
                    JsonSerializer.Serialize(settings, new JsonSerializerOptions
                    {
                        WriteIndented = true
                    }));

                File.Move(temporaryFile, SettingsFile, true);
                _recordingsPath = fullPath;
            }
            finally
            {
                if (File.Exists(temporaryFile))
                    File.Delete(temporaryFile);
            }
        }
    }

    private static string LoadPath()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                var json = File.ReadAllText(SettingsFile);
                var settings = JsonSerializer.Deserialize<StorageSettings>(json);

                if (!string.IsNullOrWhiteSpace(settings?.RecordingsPath))
                    return Path.GetFullPath(
                        Environment.ExpandEnvironmentVariables(settings.RecordingsPath));
            }
        }
        catch
        {
            // Si la configuración no existe o está dañada, se utiliza la ruta inicial.
        }

        return @"D:\RadioRecorder\Recordings";
    }

    private sealed class StorageSettings
    {
        public string RecordingsPath { get; set; } = string.Empty;
    }
}

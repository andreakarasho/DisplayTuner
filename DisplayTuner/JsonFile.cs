using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DisplayTuner;

static class JsonFile
{
    public static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DisplayTuner");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Null se il file manca. Un file illeggibile viene messo da parte come .bad, non cancellato.</summary>
    public static T? Load<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path) ? Parse<T>(path) : null;
        }
        catch (JsonException)
        {
            File.Move(path, path + ".bad", overwrite: true);
            return null;
        }
    }

    public static T? Parse<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);

    /// <summary>Scrive su un file temporaneo e poi scambia, così un'interruzione non lascia un file a metà.</summary>
    public static void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(value, Options));
        File.Move(path + ".tmp", path, overwrite: true);
    }
}

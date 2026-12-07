using System.Text.Json;

namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// Saved Foulborn Creator configurations, in one JSON file outside the mod's folder (a reinstall replaces that folder):
/// %LOCALAPPDATA%\LocalExile\all-the-commands\foulborn-presets.json. Each preset keeps the modifier ids and values the
/// server builds from, not display names.
/// </summary>
public sealed class PresetStore(string path)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private List<FoulbornPreset>? _presets;

    public static string DefaultPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalExile", "all-the-commands", "foulborn-presets.json");

    public string Path { get; } = path;

    /// <summary>The last load or save problem, or null.</summary>
    public string? LastError { get; private set; }

    public IReadOnlyList<FoulbornPreset> All => _presets ??= Read();

    /// <summary>Saves (or replaces, by name) a preset.</summary>
    public bool Save(FoulbornPreset preset)
    {
        var list = All.Where(p => !p.Name.Equals(preset.Name, StringComparison.OrdinalIgnoreCase)).Append(preset)
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return Write(list);
    }

    public bool Delete(string name) =>
        Write([.. All.Where(p => !p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))]);

    public FoulbornPreset? Find(string name) =>
        All.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A name not yet taken: "<paramref name="stem"/>", then "<paramref name="stem"/> (2)" and so on.</summary>
    public string FreeName(string stem)
    {
        stem = string.IsNullOrWhiteSpace(stem) ? "Preset" : stem.Trim();
        if (Find(stem) is null) return stem;
        for (int n = 2; ; n++)
            if (Find($"{stem} ({n})") is null) return $"{stem} ({n})";
    }

    private List<FoulbornPreset> Read()
    {
        try
        {
            if (!File.Exists(Path)) return [];
            return JsonSerializer.Deserialize<List<FoulbornPreset>>(File.ReadAllText(Path), Json) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            LastError = $"Presets could not be read: {ex.Message}";
            return [];
        }
    }

    private bool Write(List<FoulbornPreset> presets)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            string temp = Path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(presets, Json));
            File.Move(temp, Path, overwrite: true);
            _presets = presets;
            LastError = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastError = $"Presets could not be saved: {ex.Message}";
            return false;
        }
    }
}

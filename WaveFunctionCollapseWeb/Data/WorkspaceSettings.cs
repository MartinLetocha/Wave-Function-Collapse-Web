using System.Globalization;
using WaveFunctionCollapseWeb.Algorithm;

namespace WaveFunctionCollapseWeb.Data;

// These numbers are part of the project file format. Keep them stable across releases.
public static class Setting
{
    public const int DragSensitivity = 0;
    public const int TileLimit = 1;
    public const int Template = 2;
    public const int UseInput = 3;
    public const int Biomes = 4;
    public const int Instructions = 5;
    public const int Collapse = 6;
    public const int MaxSpeed = 7;
    public const int Speed = 8;
    public const int Seed = 9;
    public const int Replay = 10;
}

public partial class DataManager
{
    public Dictionary<int, object> settings = new()
    {
        [Setting.DragSensitivity] = 8.0,
        [Setting.TileLimit] = 20,
        [Setting.Template] = "None",
        [Setting.UseInput] = true,
        [Setting.Biomes] = false,
        [Setting.Instructions] = "Tile by tile",
        [Setting.Collapse] = "Entropy",
        [Setting.MaxSpeed] = true,
        [Setting.Speed] = 10,
        [Setting.Seed] = "00000000",
        [Setting.Replay] = 100
    };

    public event Action<int>? SettingChanged;

    // HTML number inputs supply strings, even for numeric settings.
    public bool TrySetSetting(int id, object? value)
    {
        if (value == null) return false;
        var parsed = ParseSetting(id, Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
        if (parsed == null) return false;

        settings[id] = parsed;
        ApplySetting(id, parsed);
        SettingChanged?.Invoke(id);
        return true;
    }

    private object? ParseSetting(int id, string text)
    {
        static int? WholeNumber(string text, int max) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) &&
            number >= 1 && number <= max ? number : null;

        return id switch
        {
            Setting.DragSensitivity when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
                out var sensitivity) && sensitivity is >= 0.1 and <= 100 => sensitivity,
            Setting.TileLimit => WholeNumber(text, ViewportRequest.MaxSize),
            Setting.Speed => WholeNumber(text, 400),
            Setting.Replay => WholeNumber(text, 100),
            Setting.UseInput or Setting.Biomes or Setting.MaxSpeed when bool.TryParse(text, out var enabled) => enabled,
            Setting.Template when AvailableTemplates.Contains(text) => text,
            Setting.Instructions when text is "Tile by tile" or "Directional" or "Weight" => text,
            Setting.Collapse when text is "Entropy" or "Random" or "Sequential" => text,
            Setting.Seed when text.Length <= 256 => text,
            _ => null
        };
    }

    private void ApplySetting(int id, object value)
    {
        switch (id)
        {
            case Setting.Template: ApplyInputTemplate((string)value); break;
            case Setting.UseInput: Generator.UseInput = (bool)value; break;
            case Setting.Biomes: Generator.Biomes = (bool)value; break;
            case Setting.Instructions: Generator.Instructions = (string)value; break;
            case Setting.Collapse: Generator.Collapse = (string)value; break;
            case Setting.MaxSpeed: Generator.MaxGenerationSpeed = (bool)value; break;
            case Setting.Speed: Generator.GenerationSpeed = (int)value; break;
            case Setting.Seed: Generator.Seed = (string)value; break;
            case Setting.Replay: SetOutputTimeValue((int)value); break;
        }
    }
}

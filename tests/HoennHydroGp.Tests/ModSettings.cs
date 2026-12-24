using System.Text.Json;
using ADMG101.ModApi;

namespace HoennHydroGp.Tests;

/// <summary>The mod's settings (mod.json) as they are at first, or with every number at its least or most.</summary>
/// <param name="value">Which of a number's own values to give: <c>default</c>, <c>min</c> or <c>max</c>.</param>
/// <param name="chosen">Numbers to give instead.</param>
internal sealed class ModSettings(string value, params (string Id, double Number)[] chosen) : IModSettings
{
    private readonly Dictionary<string, JsonElement> _options = JsonDocument.Parse(Courses.Read("mod.json")).RootElement
        .GetProperty("config_schema").GetProperty("options").EnumerateArray().ToDictionary(option => option.GetProperty("id").GetString()!);

    /// <summary>What to give for a setting that isn't a number, by its id.</summary>
    public Dictionary<string, string> Texts { get; } = [];

    public event Action<string>? Changed
    {
        add { }
        remove { }
    }

    public uint GetEnum(string id) => (uint)_options[id].GetProperty("options").EnumerateArray().ToList()
        .FindIndex(option => option.GetString() == GetString(id));

    public double GetNumber(string id) => chosen.Where(setting => setting.Id == id).Select(setting => (double?)setting.Number).FirstOrDefault()
        ?? _options[id].GetProperty(value).GetDouble();

    public string GetString(string id) => Texts.TryGetValue(id, out string? text) ? text : _options[id].GetProperty("default").GetString()!;
}

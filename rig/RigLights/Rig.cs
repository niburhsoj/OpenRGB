using System.Text.Json;
using System.Text.Json.Serialization;

namespace RigLights;

/// <summary>Everything the user can change. The page and the engine both work from this.</summary>
public sealed class Look
{
    public string Effect { get; set; } = "solid";
    public double Speed { get; set; } = 0.4;
    public double Brightness { get; set; } = 1;
    public bool Night { get; set; }
    /// <summary>Part id to "#rrggbb".</summary>
    public Dictionary<string, string> Colors { get; set; } = [];

    public Look Clone() => new() { Effect = Effect, Speed = Speed, Brightness = Brightness, Night = Night, Colors = new(Colors) };
}

public sealed class SavedLook
{
    public string Name { get; set; } = "";
    public Look Look { get; set; } = new();
}

public sealed class RigFile
{
    public Look Look { get; set; } = new();
    public List<SavedLook> Saved { get; set; } = [];
    /// <summary>Which fan group is plugged into each Lian Li hub channel.</summary>
    public string[] HubChannels { get; set; } = ["top", "bottom", "rear", "none"];
}

/// <summary>A physical light, and where OpenRGB finds it.</summary>
/// <param name="Phase">0..1 position used by moving effects. Must match PARTS in web/src/parts.js.</param>
public sealed record Part(string Id, double Phase, Func<RgbDevice, bool> Device, string? Zone = null);

public static class Rig
{
    public const string DefaultColor = "#ff0000";

    static Func<RgbDevice, bool> Named(string text) => d => d.Name.Contains(text, StringComparison.OrdinalIgnoreCase);

    public static readonly Part[] Parts =
    [
        new("top", 0.55, _ => false),           // hub fans are placed by HubChannels
        new("bottom", 0.10, _ => false),
        new("rear", 0.80, _ => false),
        new("loop", 0.00, Named("X570"), "D_LED"),
        new("aorus", 0.72, Named("X570"), "I/O Cover"),
        new("chipset", 0.35, Named("X570"), "PCI-E"),
        new("header", 0.45, Named("X570"), "LED_C"),
        new("gpu", 0.25, Named("RTX 3090")),
        new("ram", 0.60, Named("DRAM")),
        new("keyboard", 0.90, Named("G815")),
        new("mouse", 0.95, Named("G502")),
    ];

    public static readonly string[] FanGroups = ["top", "bottom", "rear"];

    public static bool IsHub(RgbDevice d) => d.Name.Contains("Uni Hub", StringComparison.OrdinalIgnoreCase);

    public sealed record Run(Part Part, int Start, int Count, double Offset);

    /// <summary>Splits a device's LEDs into runs that each belong to one part.</summary>
    public static List<Run> Map(RgbDevice device, string[] hubChannels, int ramStick)
    {
        var runs = new List<Run>();
        if (IsHub(device))
        {
            for (int i = 0; i < device.Zones.Length && i < hubChannels.Length; i++)
            {
                var part = Parts.FirstOrDefault(p => p.Id == hubChannels[i]);
                if (part is not null) runs.Add(new(part, device.Zones[i].LedStart, device.Zones[i].LedCount, 0));
            }
            return runs;
        }
        foreach (var part in Parts.Where(p => p.Device(device)))
        {
            if (part.Zone is null) runs.Add(new(part, 0, device.LedCount, part.Id == "ram" ? ramStick * 0.06 : 0));
            else
                foreach (var z in device.Zones.Where(z => z.Name.StartsWith(part.Zone, StringComparison.OrdinalIgnoreCase)))
                    runs.Add(new(part, z.LedStart, z.LedCount, 0));
        }
        return runs;
    }
}

public sealed class Store(string path)
{
    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    public static readonly JsonSerializerOptions Wire = new(Options) { WriteIndented = false };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RigLights", "rig.json");

    public RigFile Load()
    {
        try
        {
            if (File.Exists(path)) return Repair(JsonSerializer.Deserialize<RigFile>(File.ReadAllText(path), Options));
        }
        catch (JsonException)
        {
            File.Copy(path, path + ".broken", true);        // keep it, start fresh
        }
        return new();
    }

    /// <summary>Replaces missing or impossible values, so a hand-edited file cannot break the app.</summary>
    static RigFile Repair(RigFile? file)
    {
        file ??= new();
        file.Look = Repair(file.Look);
        file.Saved = [.. (file.Saved ?? []).Where(s => s is not null)];
        foreach (var s in file.Saved) { s.Name ??= ""; s.Look = Repair(s.Look); }
        if (file.HubChannels is not { Length: 4 } || file.HubChannels.Any(c => c is null)) file.HubChannels = new RigFile().HubChannels;
        return file;
    }

    public static Look Repair(Look? look)
    {
        look ??= new();
        look.Colors ??= [];
        if (!Effects.All.Contains(look.Effect)) look.Effect = "solid";
        look.Speed = Math.Clamp(look.Speed, 0, 1);
        look.Brightness = Math.Clamp(look.Brightness, 0, 1);
        return look;
    }

    public void Save(RigFile file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(file, Options));
        File.Move(temp, path, true);
    }
}

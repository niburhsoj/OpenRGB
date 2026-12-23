using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Xunit;

namespace RigLights.Tests;

public class EffectsTests
{
    [Fact]
    public void Matches_the_values_the_page_is_checked_against()
    {
        using var cases = JsonDocument.Parse(File.ReadAllText("effects-cases.json"));
        Assert.NotEqual(0, cases.RootElement.GetArrayLength());
        foreach (var c in cases.RootElement.EnumerateArray())
        {
            uint got = Effects.Eval(c.GetProperty("effect").GetString()!, uint.Parse(c.GetProperty("rgb").GetString()!, NumberStyles.HexNumber),
                c.GetProperty("pos").GetDouble(), c.GetProperty("t").GetDouble(), c.GetProperty("speed").GetDouble(), c.GetProperty("brightness").GetDouble());
            var want = c.GetProperty("expect");
            for (int i = 0; i < 3; i++) Assert.InRange((int)(got >> (8 * i) & 255) - want[i].GetInt32(), -1, 1);
        }
    }
}

public class StoreTests
{
    [Fact]
    public void Round_trips_and_survives_a_damaged_file()
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "rig.json");
        var store = new Store(path);
        store.Save(new RigFile { Look = new Look { Effect = "flow", Colors = { ["ram"] = "#00ff00" } }, HubChannels = ["rear", "top", "bottom", "none"] });
        var back = store.Load();
        Assert.Equal(("flow", "#00ff00", "rear"), (back.Look.Effect, back.Look.Colors["ram"], back.HubChannels[0]));
        File.WriteAllText(path, "{ not json");
        Assert.Equal("solid", store.Load().Look.Effect);
        Assert.True(File.Exists(path + ".broken"));
    }
}

public class EngineTests
{
    const uint Leds = 1050, CustomMode = 1100;
    static readonly FakeOpenRgb.Device Board = new("X570 AORUS MASTER", ("D_LED1/D_LED2", 12), ("I/O Cover", 6), ("PCI-E Accent", 1), ("LED_C1/LED_C2", 1));
    static readonly FakeOpenRgb.Device Hub = new("Lian Li Uni Hub", ("Channel 1", 4), ("Channel 2", 4), ("Channel 3", 4), ("Channel 4", 4));
    static readonly FakeOpenRgb.Device Ram = new("ENE DRAM", ("Unknown", 5));
    static readonly string[] Plugs = ["top", "bottom", "rear", "none"];

    static async Task Until(Func<bool> done, string what, int ms = 5000)
    {
        var clock = Stopwatch.StartNew();
        while (!done()) { Assert.True(clock.ElapsedMilliseconds < ms, "Timed out: " + what); await Task.Delay(15); }
    }
    static FakeOpenRgb.Received? Last(FakeOpenRgb f, int device) => f.Log.LastOrDefault(r => r.Id == Leds && r.Device == device);

    [Fact]
    public async Task Paints_each_part_its_own_color()
    {
        using var fake = new FakeOpenRgb(Board, Hub, Ram);
        using var engine = new LightEngine(fake.Port);
        engine.Apply(new Look { Colors = { ["loop"] = "#ff0000", ["aorus"] = "#00ff00", ["chipset"] = "#0000ff", ["header"] = "#ffffff", ["top"] = "#010000", ["bottom"] = "#020000", ["rear"] = "#030000", ["ram"] = "#00ff00" } }, Plugs);
        engine.Start();
        await Until(() => Last(fake, 2) is not null, "colors for every device");
        var board = Last(fake, 0)!.Colors;
        Assert.All(board[..12], c => Assert.Equal(0x0000ffu, c));
        Assert.All(board[12..18], c => Assert.Equal(0x00ff00u, c));     // true green: the engine corrects the reversed plug
        Assert.Equal(new uint[] { 0xff0000, 0xffffff }, board[18..]);
        Assert.Equal(new uint[] { 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 0, 0, 0, 0 }, Last(fake, 1)!.Colors);
        Assert.All(Last(fake, 2)!.Colors, c => Assert.Equal(0x00ff00u, c));
        var order = fake.Log.Where(r => r.Device == 0 && r.Id is Leds or CustomMode).Select(r => r.Id).ToArray();
        Assert.Equal(CustomMode, order[0]);
    }

    [Fact]
    public async Task Steady_light_repeats_once_then_stays_quiet_and_night_turns_all_off()
    {
        using var fake = new FakeOpenRgb(Board, Hub);
        using var engine = new LightEngine(fake.Port);
        var look = new Look();
        engine.Apply(look, Plugs);
        engine.Start();
        await Until(() => Last(fake, 1) is not null, "first colors");
        await Until(() => fake.Log.Count(r => r.Id == Leds && r.Device == 0) == 2 && fake.Log.Count(r => r.Id == Leds && r.Device == 1) == 2, "one repeat");
        int sent = fake.Log.Count;
        await Task.Delay(1500);
        Assert.Equal(sent, fake.Log.Count);
        look.Night = true;
        engine.Apply(look, Plugs);
        await Until(() => Last(fake, 0)!.Colors.All(c => c == 0) && Last(fake, 1)!.Colors.All(c => c == 0), "all off");
    }

    [Fact]
    public async Task Moving_effects_keep_to_each_devices_speed_limit()
    {
        using var fake = new FakeOpenRgb(Board, Hub);
        using var engine = new LightEngine(fake.Port);
        engine.Apply(new Look { Effect = "rainbow", Speed = 1 }, Plugs);
        engine.Start();
        await Until(() => Last(fake, 1) is not null, "first colors");
        fake.Log.Clear();
        await Task.Delay(2000);
        Assert.InRange(fake.Log.Count(r => r.Id == Leds && r.Device == 0), 8, 21);
        Assert.InRange(fake.Log.Count(r => r.Id == Leds && r.Device == 1), 8, 21);
    }

    [Fact]
    public Task Hub_runs_moving_effects_by_itself() => Task.WhenAll(        // side by side, because each waits for a quiet hub
        HubRuns("flow", "#0000ff", "Meteor", 3, 2),
        HubRuns("flow", "#00ff00", "Breathing", 1, 1),          // fans in two colors: Meteor cannot do that
        HubRuns("rainbow", "#0000ff", "Rainbow Wave", 2, 1));

    static async Task HubRuns(string effect, string rear, string mode, int index, int colors)
    {
        using var fake = new FakeOpenRgb(Board, Hub with { Modes = ["Custom", "Breathing", "Rainbow Wave", "Meteor"] });
        using var engine = new LightEngine(fake.Port);
        var look = new Look { Effect = effect, Speed = 1, Colors = { ["top"] = "#0000ff", ["bottom"] = "#0000ff", ["rear"] = rear } };
        engine.Apply(look, Plugs);
        engine.Start();
        const uint UpdateMode = 1101;
        await Until(() => fake.Log.Any(r => r.Id == UpdateMode), "effect started");
        var data = fake.Log.First(r => r.Id == UpdateMode).Data;
        int fields = 10 + mode.Length + 1;
        Assert.Equal((data.Length, index, mode), (BitConverter.ToInt32(data, 0), BitConverter.ToInt32(data, 4), System.Text.Encoding.UTF8.GetString(data, 10, mode.Length)));
        Assert.Equal((5, colors), (BitConverter.ToInt32(data, fields + 32), BitConverter.ToUInt16(data, fields + 48)));
        Assert.Equal(fields + 50 + 4 * colors, data.Length);
        if (mode == "Meteor") Assert.Equal((0xff0000u, 0x190000u), (BitConverter.ToUInt32(data, fields + 50), BitConverter.ToUInt32(data, fields + 54)));

        await Task.Delay(7000);     // start, the repeat, and the resend after OpenRGB loaded its profile
        fake.Log.Clear();
        await Task.Delay(2500);
        Assert.DoesNotContain(fake.Log, r => r.Device == 1 && r.Id is Leds or UpdateMode or CustomMode && r.Device == 1);
        Assert.Contains(fake.Log, r => r.Device == 0 && r.Id == Leds);          // the board keeps moving

        look.Effect = "solid";
        engine.Apply(look, Plugs);
        await Until(() => Last(fake, 1) is not null, "back to painting");
        Assert.Equal(CustomMode, fake.Log.First(r => r.Device == 1 && r.Id != 1).Id);
        Assert.Equal(0xff0000u, Last(fake, 1)!.Colors[0]);
    }

    [Fact]
    public async Task Resend_sends_everything_again()
    {
        using var fake = new FakeOpenRgb(Board, Hub);
        using var engine = new LightEngine(fake.Port);
        engine.Apply(new Look(), Plugs);
        engine.Start();
        await Until(() => fake.Log.Count(r => r.Id == CustomMode) == 4, "start and settle", 8000);
        await Task.Delay(1500);
        fake.Log.Clear();
        engine.Resend();
        await Until(() => Last(fake, 0) is not null && Last(fake, 1) is not null, "everything again");
        Assert.Equal(2, fake.Log.Count(r => r.Id == CustomMode));
    }

    [Fact]
    public async Task Comes_back_after_openrgb_restarts_and_rereads_changed_devices()
    {
        using var fake = new FakeOpenRgb(Board);
        using var engine = new LightEngine(fake.Port);
        engine.Apply(new Look(), Plugs);
        engine.Start();
        await Until(() => Last(fake, 0) is not null, "first colors");
        await fake.DeviceListUpdated();
        await Until(() => fake.Log.Count(r => r.Id == 1) == 2, "second read");
        fake.Log.Clear();
        fake.DropClient();
        await Until(() => fake.Connections == 2 && Last(fake, 0) is not null, "reconnect", 8000);
    }
}

public class ProfileFixerTests
{
    [Fact]
    public void Only_clears_the_aorus_override()
    {
        string profile = """{"profile_name":"Main","controllers":[{"name":"X570 AORUS MASTER","zones":[{"name":"I/O Cover","active_mode":1},{"name":"PCI-E Accent","active_mode":2}]},{"name":"Other","zones":[{"name":"I/O Cover","active_mode":1}]}]}""";
        var root = System.Text.Json.Nodes.JsonNode.Parse(profile)!;
        Assert.True(ProfileFixer.Fix(root));
        Assert.Equal(profile.Replace("\"I/O Cover\",\"active_mode\":1},{\"name\":\"PCI", "\"I/O Cover\",\"active_mode\":-1},{\"name\":\"PCI"), root.ToJsonString());
        Assert.False(ProfileFixer.Fix(root));
    }
}

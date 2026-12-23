using System.Diagnostics;
using Xunit;

namespace RigLights.Tests;

public class RobustnessTests
{
    static readonly FakeOpenRgb.Device Ram = new("ENE DRAM", ("Unknown", 5));
    static readonly string[] Plugs = ["top", "bottom", "rear", "none"];

    static RobustnessTests() => Log.Folder = Directory.CreateTempSubdirectory().FullName;

    static async Task Until(Func<bool> done, string what, int ms = 8000)
    {
        var clock = Stopwatch.StartNew();
        while (!done()) { Assert.True(clock.ElapsedMilliseconds < ms, "Timed out: " + what); await Task.Delay(15); }
    }

    [Fact]
    public async Task Connects_again_when_the_engine_freezes()
    {
        using var fake = new FakeOpenRgb(Ram);
        using var engine = new LightEngine(fake.Port, checkMs: 500);
        var states = new System.Collections.Concurrent.ConcurrentQueue<string>();
        engine.StatusChanged += (s, _) => states.Enqueue(s);
        engine.Start();
        await Until(() => states.Contains("online"), "online");
        fake.Frozen = true;
        await Until(() => states.Contains("offline"), "offline");
        fake.Frozen = false;
        await Until(() => states.Last() == "online" && fake.Connections >= 2, "online again");
    }

    [Fact]
    public async Task Survives_nonsense_from_the_engine_and_a_failing_listener()
    {
        using var fake = new FakeOpenRgb(Ram) { NextDescription = [1, 2, 3] };
        using var engine = new LightEngine(fake.Port);
        engine.StatusChanged += (_, _) => throw new InvalidOperationException("window is gone");
        engine.Start();
        await Until(() => fake.Log.Any(r => r.Id == 1050), "colors after a bad first answer");
        Assert.Equal(2, fake.Connections);
    }

    [Fact]
    public void Repairs_a_settings_file_with_missing_values()
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "rig.json");
        File.WriteAllText(path, """{"look":{"effect":"sparkle","colors":null,"speed":9},"saved":[null,{"name":null,"look":null}],"hubChannels":["top"]}""");
        var file = new Store(path).Load();
        Assert.Equal(("solid", 1.0, 0), (file.Look.Effect, file.Look.Speed, file.Look.Colors.Count));
        Assert.Equal("solid", Assert.Single(file.Saved).Look.Effect);
        Assert.Equal(4, file.HubChannels.Length);
    }

    static Process Cmd(string arguments) =>
        Process.Start(new ProcessStartInfo("cmd.exe", "/c " + arguments) { CreateNoWindow = true, UseShellExecute = false })!;

    [Fact]
    public async Task Guard_starts_a_crashed_engine_again_and_respects_exit()
    {
        int starts = 0;
        var guard = new Guard(() => Cmd(++starts < 3 ? "exit 5" : "exit 0"), _ => Task.CompletedTask);
        await guard.RunAsync(default).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(3, starts);
    }

    [Fact]
    public async Task Guard_gives_up_when_the_engine_keeps_crashing()
    {
        int starts = 0;
        var guard = new Guard(() => { starts++; return Cmd("exit 5"); }, _ => Task.CompletedTask) { MaxStarts = 2 };
        await guard.RunAsync(default).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(2, starts);
    }

    [Fact]
    public async Task Guard_replaces_a_frozen_engine_but_forgives_a_short_pause()
    {
        int starts = 0, checks = 0;
        Process? frozen = null;
        var guard = new Guard(
            () => ++starts == 1 ? frozen = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })! : Cmd("exit 0"),
            _ => ++checks is 1 or 3 ? Task.CompletedTask : throw new TimeoutException("no answer"))      // check 2 is only a pause
            { CheckEvery = TimeSpan.FromMilliseconds(200), FrozenAfter = TimeSpan.FromMilliseconds(700) };
        await guard.RunAsync(default).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(2, starts);
        Assert.InRange(checks, 6, 9);
    }
}

using System.Diagnostics;

namespace RigLights;

/// <summary>
/// "RigLights.exe --guard OpenRGB.exe": opens the engine and starts it again if it crashes or freezes.
/// The startup task runs this as administrator, because the engine needs that. Choosing Exit in OpenRGB ends it.
/// </summary>
public sealed class Guard(Func<Process> start, Func<CancellationToken, Task> check)
{
    public TimeSpan CheckEvery = TimeSpan.FromSeconds(20);
    public TimeSpan FrozenAfter = TimeSpan.FromSeconds(120);        // longer than finding all lights takes
    public int MaxStarts = 4;                                       // within StartWindow, then give up: something is really broken
    public TimeSpan StartWindow = TimeSpan.FromMinutes(15);

    public static void Run(string engine)
    {
        using var single = new Mutex(true, "RigLights.Guard", out bool first);
        if (!first) return;
        OpenRgbClient? client = null;
        var guard = new Guard(
            () => Process.Start(new ProcessStartInfo(engine, "--startminimized --server --server-host 127.0.0.1")
                { WorkingDirectory = Path.GetDirectoryName(engine)!, UseShellExecute = false })!,
            async ct =>
            {
                try
                {
                    if (client is null) { client = new OpenRgbClient(); await client.ConnectAsync("127.0.0.1", 6742, ct); }
                    await client.CountDevicesAsync(ct);
                }
                catch { client?.Dispose(); client = null; throw; }
            });
        guard.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
        client?.Dispose();
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var starts = new Queue<long>();
        while (true)
        {
            long now = Environment.TickCount64;
            while (starts.Count > 0 && now - starts.Peek() > StartWindow.TotalMilliseconds) starts.Dequeue();
            if (starts.Count >= MaxStarts) { Log.Write("guard: the engine keeps stopping, giving up"); return; }
            starts.Enqueue(now);

            using var engine = start();
            Log.Write($"guard: engine started, process {engine.Id}");
            if (await WatchAsync(engine, ct)) return;
            await Task.Delay(TimeSpan.FromSeconds(1), ct);
        }
    }

    /// <summary>True when the engine was closed on purpose.</summary>
    async Task<bool> WatchAsync(Process engine, CancellationToken ct)
    {
        var exited = engine.WaitForExitAsync(ct);
        long healthyAt = Environment.TickCount64;
        while (await Task.WhenAny(exited, Task.Delay(CheckEvery, ct)) != exited)
        {
            ct.ThrowIfCancellationRequested();
            string? problem = null;
            try { await check(ct); }
            catch (Exception e) when (!ct.IsCancellationRequested) { problem = e.Message; }
            engine.Refresh();
            if (problem is null && !engine.HasExited && !engine.Responding) problem = "its window does not respond";
            long now = Environment.TickCount64;
            if (problem is null) { healthyAt = now; continue; }
            if (now - healthyAt < FrozenAfter.TotalMilliseconds) continue;
            Log.Write($"guard: engine frozen ({problem}), restarting it");
            try { engine.Kill(); } catch (InvalidOperationException) { }        // it ended just now
            await engine.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(15), ct);
            return false;
        }
        await exited;
        Log.Write($"guard: engine closed with code {engine.ExitCode}");
        return engine.ExitCode == 0;
    }
}

/// <summary>A small text log for finding out later what went wrong. Two files of at most 256 KB.</summary>
public static class Log
{
    static readonly object Gate = new();
    public static string Folder { get; set; } = Path.GetDirectoryName(Store.DefaultPath)!;

    public static void Write(string text)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, "log.txt");
                if (new FileInfo(path) is { Exists: true, Length: > 256 * 1024 }) File.Move(path, Path.Combine(Folder, "log.old.txt"), true);
                using var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                file.Write(System.Text.Encoding.UTF8.GetBytes($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}\r\n"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }      // a log must never break the lights
        }
    }
}

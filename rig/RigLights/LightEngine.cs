namespace RigLights;

/// <summary>Owns the OpenRGB connection. Sends a device's colors only when they differ from the last ones sent.</summary>
public sealed class LightEngine(int port = 6742, int checkMs = 15000) : IDisposable
{
    sealed class Target
    {
        public required RgbDevice Device;
        public required List<Rig.Run> Runs;
        public required uint[] Next, Sent;
        public required long IntervalMs;
        public long DueAt, RepeatAt;
        public bool Ready;
        /// <summary>The hub effect that is running, or null while we paint its LEDs.</summary>
        public string? Own;
    }

    readonly CancellationTokenSource stop = new();
    readonly SemaphoreSlim wake = new(0, 1);
    readonly object gate = new();
    Look look = new();
    string[] hub = ["top", "bottom", "rear", "none"];
    (int channel, long until) flash = (-1, 0);
    bool remap;
    long resendAt;
    string lastSaid = "";
    Task? loop;

    public event Action<string, RgbDevice[]>? StatusChanged;
    public static double Now => (DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds % 86400;     // shared clock with the page

    public void Start() => loop ??= Task.Run(RunAsync);

    public void Apply(Look next, string[] channels)
    {
        lock (gate)
        {
            look = next.Clone();
            if (!hub.SequenceEqual(channels)) { hub = [.. channels]; remap = true; }
        }
        Wake();
    }

    /// <summary>Blinks one hub channel white so the user can see which fans it is.</summary>
    public void Flash(int channel)
    {
        lock (gate) flash = (channel, Environment.TickCount64 + 3000);
        Wake();
    }

    /// <summary>Sends everything again soon: a light that lost power or reconnected has forgotten its colors.</summary>
    public void Resend()
    {
        lock (gate) resendAt = Environment.TickCount64 + 2000;       // give it time to come back
        Wake();
    }

    void Wake() { try { wake.Release(); } catch (SemaphoreFullException) { } }

    async Task RunAsync()
    {
        var ct = stop.Token;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var client = new OpenRgbClient { ReplyTimeout = TimeSpan.FromMilliseconds(Math.Min(checkMs, 10000)) };
                await client.ConnectAsync("127.0.0.1", port, ct);
                Say("connected");
                await DriveAsync(client, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e)     // whatever it was, connect again: this loop must never end by itself
            {
                Say($"not connected: {e.GetType().Name}: {e.Message}");
                Report("offline", []);
            }
            try { await Task.Delay(2000, ct); } catch (OperationCanceledException) { return; }
        }
    }

    void Say(string text)
    {
        if (text == lastSaid) return;       // the engine may be closed for hours
        lastSaid = text;
        Log.Write(text);
    }

    void Report(string status, RgbDevice[] devices)
    {
        try { StatusChanged?.Invoke(status, devices); }
        catch (Exception e) { Say("status: " + e.Message); }
    }

    async Task DriveAsync(OpenRgbClient client, CancellationToken ct)
    {
        RgbDevice[] devices = [];
        List<Target> targets = [];
        long readAt = 0, settleAt = 0, checkAt = Environment.TickCount64 + checkMs;
        bool reload = true;

        while (!ct.IsCancellationRequested)
        {
            await client.PumpAsync(ct);
            long now = Environment.TickCount64;
            if (client.DevicesChanged && !reload) { reload = true; readAt = now + 400; }        // let a burst of changes finish

            if (now >= checkAt)     // notices a frozen engine, and a device change it did not announce
            {
                checkAt = now + checkMs;
                if (await client.CountDevicesAsync(ct) != devices.Length) reload = true;
            }

            if (reload && now >= readAt)
            {
                reload = false;
                devices = await client.ReadDevicesAsync(ct);
                targets = Build(devices);
                settleAt = now + 4000;      // OpenRGB loads its own profile after detection; send ours once more after that
                Say("lights: " + string.Join(", ", devices.Select(d => d.Name)));
                Report(devices.Length == 0 ? "starting" : "online", devices);
            }

            Look current; (int channel, long until) blink; bool rebuild;
            lock (gate)
            {
                current = look; blink = flash; rebuild = remap; remap = false;
                if (resendAt != 0) { settleAt = resendAt; resendAt = 0; }
            }
            if (rebuild) targets = Build(devices);
            if (settleAt != 0 && now >= settleAt) { settleAt = 0; foreach (var t in targets) t.Ready = false; }

            bool moving = !current.Night && Effects.Moves(current.Effect);
            bool blinking = now < blink.until;
            double time = Now;
            foreach (var target in targets)
            {
                bool own = moving && !blinking && Rig.IsHub(target.Device) && HubEffects.Supports(target.Device, current.Effect);
                if ((moving || own) && target.Ready && now < target.DueAt) continue;
                if (own) { await RunOwnEffectAsync(client, target, current, now, ct); continue; }
                if (target.Own is not null) { target.Own = null; target.Ready = false; }        // back to painting it ourselves
                Paint(target, current, time, blinking ? blink.channel : -1, now);
                bool same = target.Ready && target.Next.AsSpan().SequenceEqual(target.Sent);
                bool repeat = same && target.RepeatAt != 0 && now >= target.RepeatAt;
                if (same && !repeat) continue;
                if (!target.Ready) await client.SetCustomModeAsync(target.Device.Index, ct);
                await client.UpdateLedsAsync(target.Device.Index, target.Next, ct);
                (target.Next, target.Sent) = (target.Sent, target.Next);
                target.Ready = true;
                target.DueAt = now + target.IntervalMs;
                target.RepeatAt = repeat ? 0 : now + 1000;      // once more when it holds still, in case the light missed it
            }
            await wake.WaitAsync(moving ? 25 : blinking ? 100 : 500, ct);
        }
    }

    /// <summary>
    /// The fan hub drops off USB when it gets a steady stream of colors, however slow. So it runs moving effects itself:
    /// a few messages per change, then silence. The price is that the fans do not move in step with the other lights.
    /// </summary>
    static async Task RunOwnEffectAsync(OpenRgbClient client, Target target, Look look, long now, CancellationToken ct)
    {
        Array.Clear(target.Next);
        foreach (var run in target.Runs)
            target.Next.AsSpan(run.Start, run.Count).Fill(Effects.Eval("solid", Effects.Parse(look.Colors.GetValueOrDefault(run.Part.Id)), 0, 0, 0, look.Brightness));
        var (mode, speed, colors, paint) = HubEffects.Choose(target.Device, look, target.Next);
        string wanted = $"{mode.Name} {speed} {(colors is null && !paint ? "" : string.Join(',', target.Next))}";
        bool same = target.Ready && target.Own == wanted;
        bool repeat = same && target.RepeatAt != 0 && now >= target.RepeatAt;
        if (same && !repeat) return;
        await client.UpdateModeAsync(target.Device.Index, mode, speed, colors, ct);
        if (paint) await client.UpdateLedsAsync(target.Device.Index, target.Next, ct);
        target.Own = wanted;
        target.Ready = true;
        target.DueAt = now + 700;           // while a slider moves, do not flood the hub
        target.RepeatAt = repeat ? 0 : now + 1500;
    }

    List<Target> Build(RgbDevice[] devices)
    {
        string[] channels;
        lock (gate) channels = hub;
        var list = new List<Target>();
        int stick = 0;
        foreach (var d in devices)
        {
            bool ram = d.Name.Contains("DRAM");
            var runs = Rig.Map(d, channels, ram ? stick++ : 0);
            if (runs.Count == 0 || d.LedCount == 0) continue;
            // The fan hub resets itself when it is kept busy; most other devices are on slow buses.
            int interval = Rig.IsHub(d) ? 150 : d.Name.Contains("G815") ? 50 : 100;
            list.Add(new Target { Device = d, Runs = runs, Next = new uint[d.LedCount], Sent = new uint[d.LedCount], IntervalMs = interval });
        }
        return list;
    }

    static void Paint(Target target, Look look, double t, int blinkChannel, long now)
    {
        Array.Clear(target.Next);
        if (blinkChannel >= 0 && Rig.IsHub(target.Device) && blinkChannel < target.Device.Zones.Length)
        {
            var z = target.Device.Zones[blinkChannel];
            if (now / 300 % 2 == 0) target.Next.AsSpan(z.LedStart, z.LedCount).Fill(0xffffff);
            return;
        }
        if (look.Night) return;
        foreach (var run in target.Runs)
        {
            uint rgb = Effects.Parse(look.Colors.GetValueOrDefault(run.Part.Id));
            for (int i = 0; i < run.Count; i++)
                target.Next[run.Start + i] = Effects.Eval(look.Effect, rgb,
                    run.Part.Phase + run.Offset + 0.25 * i / run.Count, t, look.Speed, look.Brightness);
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        try { loop?.Wait(1000); } catch (AggregateException) { }
    }
}

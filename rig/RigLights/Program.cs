namespace RigLights;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--fix-profiles", var folder]) { ProfileFixer.FixFolder(folder); return; }

        using var single = new Mutex(true, "RigLights.Single", out bool first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "RigLights.Show");
        if (!first) { show.Set(); return; }         // already running: bring that one forward

        // --port N: use another OpenRGB server (or none, to try the window without touching the lights)
        int at = Array.IndexOf(args, "--port");
        int port = at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out int p) ? p : 6742;

        ApplicationConfiguration.Initialize();
        using var app = new TrayApp(startHidden: args.Contains("--tray"), port);
        var waiter = new Thread(() => { while (show.WaitOne()) app.ShowWindow(); }) { IsBackground = true };
        waiter.Start();
        Application.Run(app);
    }
}

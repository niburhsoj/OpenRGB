namespace RigLights;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--fix-profiles", var folder]) { ProfileFixer.FixFolder(folder); return; }

        if (args is ["--guard", var engine]) { Guard.Run(engine); return; }

        using var single = new Mutex(true, "RigLights.Single", out bool first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "RigLights.Show");
        if (!first) { show.Set(); return; }         // already running: bring that one forward

        // --port N: use another OpenRGB server (or none, to try the window without touching the lights)
        int at = Array.IndexOf(args, "--port");
        int port = at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out int p) ? p : 6742;

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);       // log it and keep the lights running
        Application.ThreadException += (_, e) => Log.Write("error: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("crash: " + e.ExceptionObject);
        using var app = new TrayApp(startHidden: args.Contains("--tray"), port);
        var waiter = new Thread(() => { while (show.WaitOne()) app.ShowWindow(); }) { IsBackground = true };
        waiter.Start();
        Application.Run(app);
    }
}

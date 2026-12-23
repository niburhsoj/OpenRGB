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

        ApplicationConfiguration.Initialize();
        using var app = new TrayApp(startHidden: args.Contains("--tray"));
        var waiter = new Thread(() => { while (show.WaitOne()) app.ShowWindow(); }) { IsBackground = true };
        waiter.Start();
        Application.Run(app);
    }
}

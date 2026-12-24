using System.Text.Json;

namespace RigLights;

/// <summary>Lives in the tray and keeps effects running. The 3D window only exists while it is open.</summary>
sealed class TrayApp : ApplicationContext
{
    readonly Store store = new(Store.DefaultPath);
    readonly RigFile file;
    readonly LightEngine engine;
    readonly NotifyIcon tray;
    readonly SynchronizationContext ui;
    readonly System.Windows.Forms.Timer saveSoon = new() { Interval = 600 };
    readonly DeviceWatcher watcher;
    MainWindow? window;
    string status = "offline";
    object[] deviceSummary = [];

    public TrayApp(bool startHidden, int port)
    {
        engine = new LightEngine(port);
        using var context = new Control();
        context.CreateControl();
        ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        file = store.Load();
        saveSoon.Tick += (_, _) => { saveSoon.Stop(); if (!TrySave()) saveSoon.Start(); };

        var menu = new ContextMenuStrip();
        menu.Opening += (_, e) => { FillMenu(menu); e.Cancel = false; };
        tray = new NotifyIcon { Text = "Rig Lights", Icon = LoadIcon(SystemInformation.SmallIconSize), ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };

        engine.StatusChanged += (s, devices) => ui.Post(_ =>
        {
            status = s;
            deviceSummary = [.. devices.Select(d => new { name = d.Name, leds = d.LedCount })];
            SendStatus();
        }, null);
        engine.Apply(file.Look, file.HubChannels);
        engine.Start();
        watcher = new DeviceWatcher(engine.Resend);
        if (!startHidden) ShowWindow();
    }

    public static Icon LoadIcon(Size size)
    {
        using var s = typeof(TrayApp).Assembly.GetManifestResourceStream("app.ico")!;
        return new Icon(s, size);
    }

    public void ShowWindow() => ui.Post(_ =>
    {
        if (window is null)
        {
            window = new MainWindow(OnMessage);
            window.FormClosed += (s, _) => { if (window == s) window = null; };
            window.Crashed += () => { window?.Close(); ShowWindow(); };
            window.Show();
        }
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
    }, null);

    void FillMenu(ContextMenuStrip menu)
    {
        menu.Items.Clear();
        menu.Items.Add("Open Rig Lights", null, (_, _) => ShowWindow());
        if (status == "offline" && File.Exists(EnginePath)) menu.Items.Add("Start OpenRGB", null, (_, _) => StartEngine());
        menu.Items.Add(new ToolStripSeparator());
        foreach (var saved in file.Saved)
            menu.Items.Add(saved.Name, null, (_, _) => { file.Look = saved.Look.Clone(); Changed(); SendState(); });
        if (file.Saved.Count > 0) menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Night (all off)", null, (_, _) => { file.Look.Night = !file.Look.Night; Changed(); SendState(); }) { Checked = file.Look.Night });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
    }

    static string EnginePath => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "engine", "OpenRGB.exe"));

    /// <summary>For when OpenRGB was closed. Windows asks for permission, because it needs administrator rights.</summary>
    static void StartEngine()
    {
        try
        {
            using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, $"--guard \"{EnginePath}\"") { UseShellExecute = true, Verb = "runas" });
        }
        catch (System.ComponentModel.Win32Exception e) { Log.Write("engine not started: " + e.Message); }      // the user chose No
    }

    bool TrySave()
    {
        try { store.Save(file); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("could not save: " + e.Message); return false; }
    }

    void Changed()
    {
        engine.Apply(file.Look, file.HubChannels);
        saveSoon.Stop();
        saveSoon.Start();
    }

    void OnMessage(JsonElement m)
    {
        switch (m.GetProperty("type").GetString())
        {
            case "ready": SendState(); SendStatus(); break;
            case "look": file.Look = Store.Repair(m.GetProperty("look").Deserialize<Look>(Store.Wire)); Changed(); break;
            case "saved": file.Saved = m.GetProperty("saved").Deserialize<List<SavedLook>>(Store.Wire) ?? file.Saved; Changed(); break;
            case "hub": file.HubChannels = m.GetProperty("hubChannels").Deserialize<string[]>(Store.Wire) ?? file.HubChannels; Changed(); break;
            case "flash": engine.Flash(m.GetProperty("channel").GetInt32()); break;
        }
    }

    void SendState() => window?.Send(new { type = "state", look = file.Look, saved = file.Saved, hubChannels = file.HubChannels });
    void SendStatus() => window?.Send(new { type = "status", status, devices = deviceSummary });

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (saveSoon.Enabled) TrySave();
            saveSoon.Dispose();
            watcher.DestroyHandle();
            tray.Visible = false;
            tray.Dispose();
            engine.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>Hidden window that hears when Windows adds or removes a device, or wakes from sleep.</summary>
sealed class DeviceWatcher : NativeWindow
{
    const int WM_POWERBROADCAST = 0x218, PBT_APMRESUMEAUTOMATIC = 0x12, WM_DEVICECHANGE = 0x219, DBT_DEVNODES_CHANGED = 7;
    readonly Action changed;

    public DeviceWatcher(Action changed)
    {
        this.changed = changed;
        CreateHandle(new CreateParams { Caption = "Rig Lights device watcher" });
    }

    protected override void WndProc(ref Message m)
    {
        if ((m.Msg == WM_DEVICECHANGE && m.WParam == DBT_DEVNODES_CHANGED) || (m.Msg == WM_POWERBROADCAST && m.WParam == PBT_APMRESUMEAUTOMATIC)) changed();
        base.WndProc(ref m);
    }
}

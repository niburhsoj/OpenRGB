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
        saveSoon.Tick += (_, _) => { saveSoon.Stop(); store.Save(file); };

        var menu = new ContextMenuStrip();
        menu.Opening += (_, e) => { FillMenu(menu); e.Cancel = false; };
        tray = new NotifyIcon { Text = "Rig Lights", Icon = LoadIcon(), ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };

        engine.StatusChanged += (s, devices) => ui.Post(_ =>
        {
            status = s;
            deviceSummary = [.. devices.Select(d => new { name = d.Name, leds = d.LedCount })];
            SendStatus();
        }, null);
        engine.Apply(file.Look, file.HubChannels);
        engine.Start();
        if (!startHidden) ShowWindow();
    }

    public static Icon LoadIcon()
    {
        using var s = typeof(TrayApp).Assembly.GetManifestResourceStream("app.ico")!;
        return new Icon(s, SystemInformation.SmallIconSize);
    }

    public void ShowWindow() => ui.Post(_ =>
    {
        if (window is null)
        {
            window = new MainWindow(OnMessage);
            window.FormClosed += (_, _) => window = null;
            window.Show();
        }
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
    }, null);

    void FillMenu(ContextMenuStrip menu)
    {
        menu.Items.Clear();
        menu.Items.Add("Open Rig Lights", null, (_, _) => ShowWindow());
        menu.Items.Add(new ToolStripSeparator());
        foreach (var saved in file.Saved)
            menu.Items.Add(saved.Name, null, (_, _) => { file.Look = saved.Look.Clone(); Changed(); SendState(); });
        if (file.Saved.Count > 0) menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Night (all off)", null, (_, _) => { file.Look.Night = !file.Look.Night; Changed(); SendState(); }) { Checked = file.Look.Night });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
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
            case "look": file.Look = m.GetProperty("look").Deserialize<Look>(Store.Wire) ?? file.Look; Changed(); break;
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
            if (saveSoon.Enabled) store.Save(file);
            saveSoon.Dispose();
            tray.Visible = false;
            tray.Dispose();
            engine.Dispose();
        }
        base.Dispose(disposing);
    }
}

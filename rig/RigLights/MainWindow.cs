using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace RigLights;

sealed class MainWindow : Form
{
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(12, 13, 16) };
    readonly Action<JsonElement> onMessage;

    /// <summary>The browser part died; only a new window can bring it back.</summary>
    public event Action? Crashed;

    public MainWindow(Action<JsonElement> onMessage)
    {
        this.onMessage = onMessage;
        Text = "Rig Lights";
        Icon = TrayApp.LoadIcon(SystemInformation.IconSize);  // the taskbar uses the large one; the title bar picks its own size
        BackColor = Color.FromArgb(12, 13, 16);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(LogicalToDeviceUnits(1280), LogicalToDeviceUnits(800));
        MinimumSize = new Size(LogicalToDeviceUnits(760), LogicalToDeviceUnits(560));
        Controls.Add(web);
        int dark = 1;
        _ = DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        try
        {
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigLights", "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, data);
            await web.EnsureCoreWebView2Async(environment);
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or ObjectDisposedException or InvalidOperationException)
        {
            if (!IsDisposed) MessageBox.Show(this, "The window could not open: " + ex.Message, "Rig Lights");
            return;
        }
        var core = web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.SetVirtualHostNameToFolderMapping("rig.local", Path.Combine(AppContext.BaseDirectory, "web"), CoreWebView2HostResourceAccessKind.Deny);
        core.NavigationStarting += (_, a) => a.Cancel = !a.Uri.StartsWith("https://rig.local/", StringComparison.Ordinal);
        core.NewWindowRequested += (_, a) => a.Handled = true;
        core.WebMessageReceived += (_, a) =>
        {
            using var doc = JsonDocument.Parse(a.WebMessageAsJson);
            onMessage(doc.RootElement);
        };
        core.ProcessFailed += (_, a) =>
        {
            Log.Write($"3D view: {a.ProcessFailedKind}, {a.Reason}");
            if (a.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) BeginInvoke(() => Crashed?.Invoke());
            else if (a.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) BeginInvoke(core.Reload);
        };
        core.Navigate("https://rig.local/index.html");
    }

    public void Send(object message)
    {
        if (!IsDisposed && web.CoreWebView2 is { } core) core.PostWebMessageAsJson(JsonSerializer.Serialize(message, Store.Wire));
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

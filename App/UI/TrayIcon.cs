using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace NetPilot.UI;

internal sealed class TrayIcon : IDisposable
{
    readonly Icon icon;
    readonly Forms.NotifyIcon notification = new();
    readonly Forms.ContextMenuStrip menu = new();

    public TrayIcon(string language, Action restore, Action exit)
    {
        using var stream = Application.GetResourceStream(
            new Uri("/NetPilot;component/NetPilot.ico", UriKind.Relative)).Stream;
        using var source = new Icon(stream, 32, 32);
        icon = (Icon)source.Clone();
        try
        {
            menu.Items.Add(language == "en" ? "Open NetPilot" : "Открыть NetPilot", null, (_, _) => restore());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(language == "en" ? "Exit" : "Выход", null, (_, _) => exit());
            notification.Text = "NetPilot";
            notification.Icon = icon;
            notification.ContextMenuStrip = menu;
            notification.MouseClick += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left) restore();
            };
            notification.Visible = true;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        notification.Visible = false;
        notification.Dispose();
        menu.Dispose();
        icon.Dispose();
    }
}

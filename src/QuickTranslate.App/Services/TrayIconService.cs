using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;

namespace QuickTranslate.App.Services;

/// <summary>Ícone na bandeja do sistema (NotifyIcon do Windows Forms, sem dependências externas).</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly Icon _ownedIcon;

    public TrayIconService(Action openSettings, Action exit, Func<string> status)
    {
        using var stream = System.Windows.Application.GetResourceStream(
            new Uri("pack://application:,,,/Assets/QuickTranslate.ico"))!.Stream;
        _ownedIcon = new Icon(stream);

        var menu = new ContextMenuStrip();
        var title = new ToolStripMenuItem("QuickTranslate") { Enabled = false };
        var statusItem = new ToolStripMenuItem("") { Enabled = false };
        menu.Items.Add(title);
        menu.Items.Add(statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Abrir configurações", null, (_, _) => openSettings());
        menu.Items.Add("Sair", null, (_, _) => exit());
        menu.Opening += (_, _) => statusItem.Text = status();

        _icon = new NotifyIcon
        {
            Icon = _ownedIcon,
            Text = "QuickTranslate",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) openSettings();
        };
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _ownedIcon.Dispose();
    }
}

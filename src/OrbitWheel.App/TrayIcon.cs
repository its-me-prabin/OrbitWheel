using System.Drawing;
using System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace OrbitWheel.App;

/// <summary>Tray icon and menu (PRD: Tray menu): Open drop window, Jobs, Pause wheel, Settings, Help, Exit.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _pauseHour = new("Pause wheel for 1 hour");
    private readonly Forms.ToolStripMenuItem _pauseRestart = new("Pause wheel until restart");
    private readonly Forms.ToolStripMenuItem _resume = new("Resume wheel") { Visible = false };

    public TrayIcon(App app)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open drop window", null, (_, _) => app.ShowActionList([], "drop-window"));
        menu.Items.Add("Jobs", null, (_, _) => app.ShowJobs());
        menu.Items.Add(new Forms.ToolStripSeparator());
        _pauseHour.Click += (_, _) => app.SetPaused(TimeSpan.FromHours(1));
        _pauseRestart.Click += (_, _) => app.SetPaused(null);
        _resume.Click += (_, _) => app.Resume();
        menu.Items.Add(_pauseHour);
        menu.Items.Add(_pauseRestart);
        menu.Items.Add(_resume);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Settings", null, (_, _) => app.ShowSettings());
        menu.Items.Add("Help", null, (_, _) => app.ShowHelp());
        menu.Items.Add("Exit", null, (_, _) => app.Shutdown());

        menu.Opening += (_, _) => StyleMenu(menu);

        _icon = new Forms.NotifyIcon
        {
            Icon = CreateIcon(),
            Text = "Orbit Wheel",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) app.ShowActionList([], "drop-window");
        };
    }

    /// <summary>The wheel's light or dark colors for the menu (left as Windows draws it in high contrast).</summary>
    private static void StyleMenu(Forms.ContextMenuStrip menu)
    {
        if (System.Windows.SystemParameters.HighContrast)
        {
            menu.RenderMode = Forms.ToolStripRenderMode.System;
            return;
        }

        var c = OrbitStyle.MenuColors();
        menu.Renderer = new Forms.ToolStripProfessionalRenderer(new MenuColorTable(c.Back, c.Hover, c.Border)) { RoundedEdges = false };
        menu.BackColor = c.Back;
        menu.ForeColor = c.Text;
        menu.ShowImageMargin = false;
        menu.Padding = new Forms.Padding(2, 4, 2, 4);
        foreach (Forms.ToolStripItem item in menu.Items)
        {
            item.ForeColor = c.Text;
            item.Padding = new Forms.Padding(4, 3, 4, 3);
        }
    }

    private sealed class MenuColorTable(Color back, Color hover, Color border) : Forms.ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => back;
        public override Color MenuBorder => border;
        public override Color MenuItemBorder => hover;
        public override Color MenuItemSelected => hover;
        public override Color MenuItemSelectedGradientBegin => hover;
        public override Color MenuItemSelectedGradientEnd => hover;
        public override Color ImageMarginGradientBegin => back;
        public override Color ImageMarginGradientMiddle => back;
        public override Color ImageMarginGradientEnd => back;
        public override Color SeparatorDark => border;
        public override Color SeparatorLight => back;
    }

    public void SetPausedState(bool paused)
    {
        _pauseHour.Visible = !paused;
        _pauseRestart.Visible = !paused;
        _resume.Visible = paused;
        _icon.Text = paused ? "Orbit Wheel (paused)" : "Orbit Wheel";
    }

    public void Notify(string title, string text, bool isError) =>
        _icon.ShowBalloonTip(5000, title, text, isError ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }

    /// <summary>Draws the tray icon: a ring with an orbiting dot.</summary>
    public static Icon CreateIcon(int size = 32)
    {
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            var s = size / 32f;
            using var ring = new Pen(Color.FromArgb(0, 103, 192), 3.2f * s);
            g.DrawEllipse(ring, 5 * s, 5 * s, 22 * s, 22 * s);
            using var hub = new SolidBrush(Color.FromArgb(0, 103, 192));
            g.FillEllipse(hub, 12.5f * s, 12.5f * s, 7 * s, 7 * s);
            using var dot = new SolidBrush(Color.FromArgb(255, 185, 0));
            g.FillEllipse(dot, 20.5f * s, 2.5f * s, 8 * s, 8 * s);
        }

        return Icon.FromHandle(bmp.GetHicon());
    }
}

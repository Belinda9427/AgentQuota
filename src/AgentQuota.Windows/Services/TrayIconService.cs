using System.Drawing;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace AgentQuota.Windows.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Icon _icon;

    public TrayIconService(Action openDashboard, Action refresh, Action toggleFloating, Action exit)
    {
        _icon = CreateIcon();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开额度看板", null, (_, _) => openDashboard());
        menu.Items.Add("立即刷新", null, (_, _) => refresh());
        menu.Items.Add("显示 / 隐藏浮标", null, (_, _) => toggleFloating());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 AgentQuota", null, (_, _) => exit());

        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "AgentQuota - AI 额度监控",
            Icon = _icon,
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => openDashboard();
    }

    private static Icon CreateIcon()
    {
        var executable = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(executable) && File.Exists(executable))
        {
            try
            {
                using var embedded = Icon.ExtractAssociatedIcon(executable);
                if (embedded is not null)
                {
                    return (Icon)embedded.Clone();
                }
            }
            catch (ArgumentException)
            {
            }
        }

        return CreateFallbackIcon();
    }

    private static Icon CreateFallbackIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            using var background = new SolidBrush(Color.FromArgb(28, 31, 38));
            graphics.FillEllipse(background, 1, 1, 30, 30);
            using var accent = new Pen(Color.FromArgb(53, 199, 163), 3);
            graphics.DrawArc(accent, 5, 5, 22, 22, -80, 285);
            using var font = new Font("Segoe UI", 13, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(Color.White);
            var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            graphics.DrawString("Q", font, textBrush, new RectangleF(1, 0, 30, 31), format);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _icon.Dispose();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}

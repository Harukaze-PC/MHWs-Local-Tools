using System;
using System.Drawing;
using System.Windows.Forms;

internal partial class AppForm
{
    Size initialClientAt96;
    Rectangle previousWorkArea;
    bool moving, workAreaCheckPending;

    Size SizeForWorkArea(Rectangle work, bool useDesignSize)
    {
        Size desired = Size;
        if (!useDesignSize && desired.Width <= work.Width && desired.Height <= work.Height) return desired;
        if (useDesignSize) {
            double scale = DeviceDpi / 96d;
            double growth = 1d;
            if (FormBorderStyle == FormBorderStyle.Sizable && MaximizeBox) {
                // Give resizable workspaces additional room on large desktops, in logical pixels.
                growth = Math.Max(1d, Math.Min(1.2d,
                    Math.Min(work.Width / (1600d * scale), work.Height / (900d * scale))));
            }
            desired = new Size((int)Math.Round(initialClientAt96.Width * scale * growth) + Width - ClientSize.Width,
                (int)Math.Round(initialClientAt96.Height * scale * growth) + Height - ClientSize.Height);
        }
        int capWidth = Math.Max(MinimumSize.Width, (int)(work.Width * 0.92));
        int capHeight = Math.Max(MinimumSize.Height, (int)(work.Height * 0.90));
        return new Size(Math.Min(work.Width, Math.Max(MinimumSize.Width, Math.Min(desired.Width, capWidth))),
            Math.Min(work.Height, Math.Max(MinimumSize.Height, Math.Min(desired.Height, capHeight))));
    }

    void CheckNewWorkArea()
    {
        if (initialLayoutPending || previousWorkArea.IsEmpty || moving || IsDisposed || !IsHandleCreated) return;
        var work = Screen.FromControl(this).WorkingArea;
        if (work == previousWorkArea) return;
        previousWorkArea = work;
        RestoreMinimumForMonitor();
        if (WindowState != FormWindowState.Normal) return;
        Size size = SizeForWorkArea(work, false);
        Bounds = new Rectangle(Math.Max(work.Left, Math.Min(Left, work.Right - size.Width)),
            Math.Max(work.Top, Math.Min(Top, work.Bottom - size.Height)), size.Width, size.Height);
    }

    void QueueWorkAreaCheck()
    {
        if (initialLayoutPending || previousWorkArea.IsEmpty || moving || workAreaCheckPending ||
            !IsHandleCreated || Disposing || IsDisposed || Screen.FromControl(this).WorkingArea == previousWorkArea) return;
        workAreaCheckPending = true;
        BeginInvoke((Action)delegate {
            workAreaCheckPending = false;
            CheckNewWorkArea();
        });
    }

    protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); QueueWorkAreaCheck(); }
    protected override void OnResizeBegin(EventArgs e) { moving = true; base.OnResizeBegin(e); }
    protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); moving = false; CheckNewWorkArea(); }
}

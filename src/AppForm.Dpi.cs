using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal partial class AppForm
{
    const int WmDpiChanged = 0x02E0;
    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr hwnd);

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { internal int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    static extern IntPtr SendDpiChange(IntPtr hwnd, int message, IntPtr dpi, ref NativeRect suggested);

    Size minimumAt96;
    bool dpiLayoutPending;

    void RestoreMinimumForMonitor()
    {
        var work = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(work.Width, DeskTheme.Pixels(this, minimumAt96.Width)),
            Math.Min(work.Height, DeskTheme.Pixels(this, minimumAt96.Height)));
    }

    static void LayoutChildrenFirst(Control container)
    {
        foreach (Control child in container.Controls)
            if (child.HasChildren) LayoutChildrenFirst(child);
        container.PerformLayout();
    }

    void AlignNewWindowDpi()
    {
        // A dialog born on a secondary display may never get a monitor transition.
        // Its HWND is correctly sized by Windows but the Framework starts at the primary DPI.
        if (Environment.OSVersion.Version < new Version(10, 0, 14393)) return;
        int actual = (int)GetDpiForWindow(Handle);
        int previous = DeviceDpi;
        if (actual <= 0 || previous <= 0 || actual == previous) return;
        var client = ClientSize;
        var target = new NativeRect { Left = Left, Top = Top,
            Right = Left + Width - client.Width + (int)Math.Round(client.Width * (double)actual / previous),
            Bottom = Top + Height - client.Height + (int)Math.Round(client.Height * (double)actual / previous) };
        SendDpiChange(Handle, WmDpiChanged, new IntPtr(actual | (actual << 16)), ref target);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg != WmDpiChanged || initialLayoutPending) {
            base.WndProc(ref message);
            if (message.Msg == 0x007E || message.Msg == 0x001A) QueueWorkAreaCheck(); // display or work-area settings
            return;
        }

        // The Framework can promote the current window size to its minimum while
        // applying the suggested monitor bounds. Restore the design minimum after that pass.
        var fonts = new Dictionary<Control, Font>();
        DeskTypography.Capture(this, fonts);
        MinimumSize = Size.Empty;
        try { base.WndProc(ref message); }
        finally {
            AutoScaleDimensions = CurrentAutoScaleDimensions;
            DeskTypography.Apply(fonts, DeviceDpi);
            RestoreMinimumForMonitor();
            // Child HWNDs receive their own DPI notifications around the parent message.
            // Re-measure nested auto-sized rows after all children have their final fonts.
            if (!dpiLayoutPending && IsHandleCreated && !Disposing) {
                dpiLayoutPending = true;
                BeginInvoke((Action)delegate {
                    dpiLayoutPending = false;
                    if (!IsDisposed && !Disposing) { CheckNewWorkArea(); LayoutChildrenFirst(this); }
                });
            }
        }
    }
}

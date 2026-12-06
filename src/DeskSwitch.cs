using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// A native checkbox with a sliding thumb. CheckBox owns focus, accessibility, mnemonic
// handling and the state change; the short transition only affects its painting.
internal sealed class DeskSwitch : CheckBox
{
    readonly Timer slide = new Timer { Interval = 16 };
    readonly Stopwatch watch = new Stopwatch();
    double from, position;

    internal DeskSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        slide.Tick += (s, e) => {
            double t = DeskTheme.SelectionProgress(watch);
            position = from + ((Checked ? 1 : 0) - from) * t;
            if (t >= 1 || !Visible) slide.Stop();
            Invalidate();
        };
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        if (slide != null) {
            slide.Stop();
            if (IsHandleCreated && Visible && !Disposing && DeskTheme.MotionEnabled()) {
                from = position;
                watch.Restart();
                slide.Start();
            } else position = Checked ? 1 : 0;
        }
        base.OnCheckedChanged(e);
        Invalidate();
    }

    int TrackHeight { get { return Math.Max(DeskTheme.Pixels(this, 14), (int)Math.Ceiling(Font.GetHeight(DeskTypography.SystemDpi))); } }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int height = TrackHeight;
        var label = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        var size = new Size(label.Width + height * 2 + height / 2 + Padding.Horizontal + 4,
            Math.Max(height, label.Height) + Padding.Vertical + 4);
        Size native = base.GetPreferredSize(proposedSize);
        return new Size(Math.Max(native.Width, size.Width), Math.Max(native.Height, size.Height));
    }

    static void FillTrack(Graphics g, Brush brush, Rectangle bounds)
    {
        int diameter = bounds.Height;
        g.FillEllipse(brush, bounds.Left, bounds.Top, diameter, diameter);
        g.FillEllipse(brush, bounds.Right - diameter, bounds.Top, diameter, diameter);
        g.FillRectangle(brush, bounds.Left + diameter / 2, bounds.Top, bounds.Width - diameter + 1, diameter);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
        Color background = BackColor;
        for (Control parent = Parent; background.A < 255 && parent != null; parent = parent.Parent)
            background = parent.BackColor;
        e.Graphics.Clear(background.A == 255 ? background : DeskTheme.Canvas);
        int height = TrackHeight;
        var track = new Rectangle(Width - Padding.Right - 2 - height * 2, (Height - height) / 2, height * 2, height);
        var textBounds = new Rectangle(Padding.Left + 2, 0, Math.Max(0, track.Left - Padding.Left - height / 2), Height);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding;
        if (!UseMnemonic) flags |= TextFormatFlags.NoPrefix;
        else if (!ShowKeyboardCues) flags |= TextFormatFlags.HidePrefix;
        TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, Enabled ? DeskTheme.Ink : SystemColors.GrayText, flags);
        var smoothing = e.Graphics.SmoothingMode;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color color = !Enabled ? DeskTheme.Border : Checked ? DeskTheme.Accent : DeskTheme.Muted;
        using (var brush = new SolidBrush(color)) FillTrack(e.Graphics, brush, track);
        int margin = Math.Max(2, height / 7);
        int thumb = height - 2 * margin;
        double value = slide.Enabled ? position : (Checked ? 1 : 0);
        int x = track.Left + margin + (int)Math.Round((track.Width - 2 * margin - thumb) * value);
        using (var brush = new SolidBrush(DeskTheme.Surface)) e.Graphics.FillEllipse(brush, x, track.Top + margin, thumb, thumb);
        e.Graphics.SmoothingMode = smoothing;
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) slide.Dispose();
        base.Dispose(disposing);
    }
}

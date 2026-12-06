using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class DeskTheme
{
    internal static int Pixels(Control control, int logicalPixels)
    {
        return (int)Math.Round(logicalPixels * control.DeviceDpi / 96d);
    }

    static Color Tone(int rgb, Color system)
    {
        return SystemInformation.HighContrast ? system : Color.FromArgb((int)(0xff000000u | (uint)rgb));
    }

    internal static readonly Color Canvas = Tone(0xF7F5EB, SystemColors.Control);
    internal static readonly Color Surface = Tone(0xFFFDF6, SystemColors.Window);
    internal static readonly Color Tint = Tone(0xE9EEE3, SystemColors.Control);
    internal static readonly Color SaveHeader = Tone(0xEEECDD, SystemColors.Control);
    internal static readonly Color Selected = Tone(0xD8E6D8, SystemColors.Highlight);
    internal static readonly Color Border = Tone(0xCCCABB, SystemColors.WindowFrame);
    internal static readonly Color TabBorder = Tone(0x859389, SystemColors.WindowFrame);
    internal static readonly Color Ink = Tone(0x202E26, SystemColors.WindowText);
    internal static readonly Color Muted = Tone(0x526258, SystemColors.ControlText);
    internal static readonly Color Forest = Tone(0x203F33, SystemColors.ControlText);
    internal static readonly Color Accent = Tone(0x28513F, SystemColors.Highlight);
    internal static readonly Color OnAccent = Tone(0xFFFFFF, SystemColors.HighlightText);
    internal static readonly Color Gold = Tone(0x795C27, SystemColors.WindowText);
    internal static readonly Color GoldTint = Tone(0xF3ECD9, SystemColors.Window);
    internal static readonly Font Body = new Font("Microsoft YaHei UI", 10.5f);
    internal static readonly Font Heading = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
    internal static readonly Font Title = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold);
    internal static readonly Font Caption = new Font("Microsoft YaHei UI", 9.5f);
    internal static readonly Font Stat = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold);

    internal static Font FontFor(Control owner, Font designFont)
    {
        return DeskTypography.ForDpi(owner.DeviceDpi, designFont);
    }
    internal static readonly Color SelectionText = Tone(0x17382C, SystemColors.HighlightText);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    static extern bool ReadSystemFlag(uint action, uint unused, out int value, uint flags);

    internal static bool MotionEnabled()
    {
        int value;
        // SPI_GETCLIENTAREAANIMATION includes the Windows accessibility setting for animations.
        return !SystemInformation.HighContrast && !SystemInformation.TerminalServerSession &&
            ReadSystemFlag(0x1042, 0, out value, 0) && value != 0;
    }

    // Quadratic ease-out, shared by the selected row and the sliding tab underline.
    internal static double SelectionProgress(Stopwatch watch)
    {
        double remaining = Math.Max(0, 1 - watch.Elapsed.TotalMilliseconds / 150);
        return 1 - remaining * remaining;
    }

    internal static void AnimateSelection(DataGridView grid)
    {
        var timer = new Timer { Interval = 16 };
        var watch = new Stopwatch();
        int row = -1;
        Color highlight = Selected;
        grid.CurrentCellChanged += delegate {
            int next = grid.CurrentCell == null ? -1 : grid.CurrentCell.RowIndex;
            if (next == row) return;
            bool animate = row >= 0 && next >= 0 && grid.ContainsFocus && grid.Visible && MotionEnabled();
            row = next;
            timer.Stop();
            highlight = Selected;
            if (animate) { watch.Restart(); highlight = Tint; timer.Start(); }
        };
        timer.Tick += delegate {
            double t = SelectionProgress(watch);
            double left = 1 - t;
            highlight = Color.FromArgb(Selected.R + (int)((Tint.R - Selected.R) * left),
                Selected.G + (int)((Tint.G - Selected.G) * left), Selected.B + (int)((Tint.B - Selected.B) * left));
            if (t >= 1 || !grid.Visible) timer.Stop();
            if (row >= 0 && row < grid.RowCount && grid.Visible) grid.InvalidateRow(row);
        };
        grid.CellFormatting += (s, e) => {
            if (timer.Enabled && e.RowIndex == row) e.CellStyle.SelectionBackColor = highlight;
        };
        grid.RowPostPaint += (s, e) => {
            if (e.RowIndex != row || (e.State & DataGridViewElementStates.Selected) == 0) return;
            int width = Math.Max(2, Pixels(grid, 3));
            using (var brush = new SolidBrush(SystemInformation.HighContrast ? SystemColors.HighlightText : Accent))
                e.Graphics.FillRectangle(brush, e.RowBounds.Left, e.RowBounds.Top + 1, width, e.RowBounds.Height - 2);
        };
        grid.Disposed += delegate { timer.Dispose(); };
    }

    internal static void StyleOption(CheckBox option)
    {
        option.AutoSize = true;
        option.Padding = new Padding(7, 4, 7, 4);
        option.UseVisualStyleBackColor = false;
        if (option is DeskSwitch) {
            option.ForeColor = Ink;
            option.BackColor = Color.Transparent;
            return;
        }
        Action update = () => {
            option.BackColor = option.Checked && option.Enabled ? Tint : Canvas;
            option.ForeColor = option.Enabled ? Forest : Muted;
        };
        update();
        option.CheckedChanged += (s, e) => update();
        option.EnabledChanged += (s, e) => update();
    }

    internal static void StyleButton(Button button, bool primary = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.Cursor = Cursors.Hand;
        button.UseVisualStyleBackColor = false;
        Action update = () => {
            button.BackColor = !button.Enabled ? Canvas : primary ? Accent : Surface;
            button.ForeColor = !button.Enabled ? Muted : primary ? OnAccent : Forest;
            button.FlatAppearance.BorderColor = primary && button.Enabled ? Accent : Border;
        };
        update();
        button.EnabledChanged += (s, e) => update();
        button.FlatAppearance.MouseOverBackColor = primary ? Tone(0x37654F, SystemColors.Highlight) : Tint;
        button.FlatAppearance.MouseDownBackColor = primary ? Tone(0x193A2C, SystemColors.Highlight) : Selected;
    }

    internal static void StyleGrid(DataGridView grid)
    {
        grid.BackgroundColor = Surface;
        grid.BorderStyle = BorderStyle.None;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.GridColor = Tone(0xE2E2D8, SystemColors.WindowFrame);
        grid.ColumnHeadersDefaultCellStyle.BackColor = Tint;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Forest;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Tint;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Forest;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 2, 4, 2);
        // Let both headers and cells inherit the live grid font when switching displays.
        grid.ColumnHeadersDefaultCellStyle.Font = null;
        grid.DefaultCellStyle.Font = grid.Font;
        grid.FontChanged += delegate { grid.DefaultCellStyle.Font = grid.Font; };
        grid.DefaultCellStyle.BackColor = Surface;
        grid.DefaultCellStyle.ForeColor = Ink;
        grid.DefaultCellStyle.SelectionBackColor = Selected;
        grid.DefaultCellStyle.SelectionForeColor = SelectionText;
        grid.DefaultCellStyle.Padding = new Padding(4, 0, 3, 0);
        grid.AlternatingRowsDefaultCellStyle.BackColor = Tone(0xF7F7EF, SystemColors.Window);
        grid.RowTemplate.Height = Math.Max(grid.RowTemplate.Height, grid.Font.Height + 9);
    }
}

internal sealed class DeskTabs : TabControl
{
    Font selectedFont;
    readonly Timer slide = new Timer { Interval = 16 };
    readonly Stopwatch watch = new Stopwatch();
    Rectangle start, indicator;
    int previous = -1;
    int hoveredTab = -1;

    internal DeskTabs()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SizeMode = TabSizeMode.Fixed;
        Padding = new Point(19, 7);
        slide.Tick += (s, e) => {
            if (!Visible || DeskTheme.SelectionProgress(watch) >= 1) slide.Stop();
            Invalidate(new Rectangle(0, 0, Width, Math.Max(0, DisplayRectangle.Top)));
        };
    }

    protected override void OnFontChanged(EventArgs e)
    {
        if (selectedFont != null) selectedFont.Dispose();
        selectedFont = null;
        base.OnFontChanged(e);
        FitTabText();
        Invalidate();
    }

    void FitTabText()
    {
        if (!IsHandleCreated || Disposing || TabCount == 0) return;
        if (selectedFont == null) selectedFont = new Font(Font, Font.Style | FontStyle.Bold);
        int width = 0, height = 0;
        using (var graphics = CreateGraphics()) {
            foreach (TabPage page in TabPages) {
                var text = TextRenderer.MeasureText(graphics, page.Text, selectedFont, Size.Empty,
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                width = Math.Max(width, text.Width); height = Math.Max(height, text.Height);
            }
        }
        var size = new Size(width + DeskTheme.Pixels(this, 22), height + DeskTheme.Pixels(this, 10));
        if (ItemSize != size) ItemSize = size;
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); FitTabText(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); FitTabText(); }
    protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); FitTabText(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (selectedFont == null) selectedFont = new Font(Font, Font.Style | FontStyle.Bold);
        e.Graphics.Clear(DeskTheme.Canvas);
        Rectangle page = DisplayRectangle;
        using (var surface = new SolidBrush(DeskTheme.Surface))
            e.Graphics.FillRectangle(surface, 0, page.Top - 1, Width, Height - page.Top + 1);
        int inset = Math.Max(2, DeskTheme.Pixels(this, 2));
        for (int i = 0; i < TabCount; i++) {
            Rectangle tab = GetTabRect(i);
            tab.Inflate(-inset, -inset);
            tab.Height = Math.Min(tab.Height, page.Top - inset - tab.Top);
            if (tab.Width <= 0 || tab.Height <= 0) continue;
            bool active = i == SelectedIndex;
            bool hover = i == hoveredTab && Enabled;
            Color fill = active ? DeskTheme.Selected : hover ? DeskTheme.Tint : DeskTheme.Canvas;
            Color text = active ? DeskTheme.SelectionText : hover ? DeskTheme.Forest : DeskTheme.Ink;
            using (var background = new SolidBrush(fill)) e.Graphics.FillRectangle(background, tab);
            if (active) indicator = new Rectangle(tab.Left, tab.Bottom - inset, tab.Width, inset);
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            if (!ShowKeyboardCues) flags |= TextFormatFlags.HidePrefix;
            TextRenderer.DrawText(e.Graphics, TabPages[i].Text, active ? selectedFont : Font, tab, text, flags);
            if (active && Focused && ShowFocusCues) {
                tab.Inflate(-2 * inset, -2 * inset);
                ControlPaint.DrawFocusRectangle(e.Graphics, tab, text, fill);
            }
        }
        if (SelectedIndex >= 0 && indicator.Width > 0) {
            if (slide.Enabled) {
                double t = DeskTheme.SelectionProgress(watch);
                indicator.X = (int)Math.Round(start.X + (indicator.X - start.X) * t);
                indicator.Width = (int)Math.Round(start.Width + (indicator.Width - start.Width) * t);
            }
            using (var rule = new SolidBrush(SystemInformation.HighContrast ? SystemColors.HighlightText : DeskTheme.Accent))
                e.Graphics.FillRectangle(rule, indicator);
        }
        base.OnPaint(e);
    }

    void SetHoveredTab(int index)
    {
        if (hoveredTab == index) return;
        if (hoveredTab >= 0 && hoveredTab < TabCount) Invalidate(GetTabRect(hoveredTab));
        hoveredTab = index;
        if (index >= 0) Invalidate(GetTabRect(index));
        Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hovered = -1;
        for (int i = 0; i < TabCount; i++)
            if (GetTabRect(i).Contains(e.Location)) { hovered = i; break; }
        SetHoveredTab(hovered);
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHoveredTab(-1); }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        if (slide != null && !Disposing && !IsDisposed) {
            slide.Stop();
            if (previous >= 0 && SelectedIndex >= 0 && previous != SelectedIndex && Visible &&
                indicator.Width > 0 && IsHandleCreated && DeskTheme.MotionEnabled()) {
                start = indicator;
                watch.Restart();
                slide.Start();
            }
            previous = SelectedIndex;
        }
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            slide.Dispose();
            if (selectedFont != null) { selectedFont.Dispose(); selectedFont = null; }
        }
        base.Dispose(disposing);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
}

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class SkillEffectTips
{
    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        internal int Left, Top, Right, Bottom;
        internal Rectangle Bounds { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ComboInfo
    {
        internal int Size;
        internal Rect Item, Button;
        internal int ButtonState;
        internal IntPtr Combo, Edit, List;
    }

    [DllImport("user32.dll")]
    static extern bool GetComboBoxInfo(IntPtr window, ref ComboInfo info);
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")]
    static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")]
    static extern bool ScreenToClient(IntPtr window, ref Point point);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    static extern IntPtr Send(IntPtr window, int message, IntPtr index, IntPtr coordinates);
    [DllImport("gdi32.dll")]
    static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetTextExtentPoint32(IntPtr dc, string text, int length, out Size size);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    static extern IntPtr GetItemRect(IntPtr window, int message, IntPtr index, out Rect rect);

    static IntPtr DropList(ComboBox combo)
    {
        if (!combo.IsHandleCreated || !combo.DroppedDown) return IntPtr.Zero;
        var info = new ComboInfo { Size = Marshal.SizeOf(typeof(ComboInfo)) };
        return GetComboBoxInfo(combo.Handle, ref info) ? info.List : IntPtr.Zero;
    }

    internal static int ComboIndexAt(ComboBox combo, Point screenPoint)
    {
        if (!combo.IsHandleCreated) return -1;
        if (!combo.DroppedDown)
            return combo.ClientRectangle.Contains(combo.PointToClient(screenPoint)) ? combo.SelectedIndex : -1;

        IntPtr list = DropList(combo);
        Point point = screenPoint;
        Rect client, row;
        if (list == IntPtr.Zero || !ScreenToClient(list, ref point) || !GetClientRect(list, out client) ||
            !client.Bounds.Contains(point)) return -1;
        const int itemFromPoint = 0x1a9, itemRect = 0x198;
        var packed = new IntPtr((point.Y << 16) | (point.X & 0xffff));
        int hit = Send(list, itemFromPoint, IntPtr.Zero, packed).ToInt32();
        int index = hit & 0xffff;
        // LB_ITEMFROMPOINT also returns the nearest row for blank space below the last item.
        if ((hit >> 16) != 0 || index >= combo.Items.Count ||
            GetItemRect(list, itemRect, new IntPtr(index), out row).ToInt64() == -1) return -1;
        return row.Bounds.Contains(point) ? index : -1;
    }

    internal static int TextIndexAt(TextBox box, Point point)
    {
        if (!box.IsHandleCreated || !box.ClientRectangle.Contains(point) || box.TextLength == 0) return -1;
        string text = box.Text;
        int nearest = box.GetCharIndexFromPosition(point);
        // Windows may round the right half of a glyph to the following caret position.
        for (int i = Math.Min(nearest, text.Length - 1); i >= 0 && i >= nearest - 1; i--)
        {
            if (char.IsWhiteSpace(text[i])) continue;
            Point start = box.GetPositionFromCharIndex(i);
            if (point.Y < start.Y || point.X < start.X) continue;
            Size glyph = EditGlyphSize(box,text[i]);
            if (point.Y >= start.Y + glyph.Height) continue;
            Point next = i + 1 < text.Length ? box.GetPositionFromCharIndex(i + 1) : start;
            int width = next.Y == start.Y && next.X > start.X ? next.X - start.X :
                glyph.Width;
            if (point.X < start.X + width) return i;
        }
        return -1;
    }

    static Size EditGlyphSize(TextBox box, char letter)
    {
        // The EDIT window may use a monitor-corrected HFONT different from the
        // managed Font. Hit-test the same character cell that Windows painted.
        string text = letter.ToString();
        var font = Send(box.Handle,0x0031,IntPtr.Zero,IntPtr.Zero);
        using (var graphics = box.CreateGraphics()) {
            var dc = graphics.GetHdc();
            var previous = font == IntPtr.Zero ? IntPtr.Zero : SelectObject(dc,font);
            try {
                Size size;
                if (GetTextExtentPoint32(dc,text,text.Length,out size)) return size;
            }
            finally {
                if (previous != IntPtr.Zero) SelectObject(dc,previous);
                graphics.ReleaseHdc(dc);
            }
            return TextRenderer.MeasureText(graphics,text,box.Font,Size.Empty,TextFormatFlags.NoPadding);
        }
    }

    internal static void BindCombo(ComboBox combo, Func<int, string> name, Func<int, int> level)
    {
        BindCombo(combo, i => Describe(name(i), level(i)));
    }

    internal static void BindCombo(ComboBox combo, Func<int, string> description)
    {
        Func<int, string> item = i => i >= 0 && i < combo.Items.Count ? description(i) : null;
        var binding = new Binding(combo, p => item(ComboIndexAt(combo, p)), () => item(combo.SelectedIndex));
        combo.DropDown += delegate { binding.BeginTracking(); };
        combo.DropDownClosed += delegate { binding.Reset(); };
    }

    internal static void BindList(ListBox list, Func<int, string> name, Func<int, int> level)
    {
        Func<int, string> item = i => i >= 0 && i < list.Items.Count ? Describe(name(i), level(i)) : null;
        new Binding(list, p => {
            Point client = list.PointToClient(p);
            if (!list.ClientRectangle.Contains(client)) return null;
            int index = list.IndexFromPoint(client);
            return index >= 0 && list.GetItemRectangle(index).Contains(client) ? item(index) : null;
        }, () => item(list.SelectedIndex));
    }

    internal static void BindText(TextBox box)
    {
        Func<int, string> describe = i => {
            string text = box.Text;
            if (i < 0 || i >= text.Length) return null;
            string name = SkillEffects.NameAt(text, i);
            return String.IsNullOrEmpty(name) ? null : Describe(name, SkillEffects.LevelAt(text, i, name));
        };
        new Binding(box, p => describe(TextIndexAt(box, box.PointToClient(p))), () => {
            int i = box.SelectionStart;
            return describe(i) ?? (i > 0 ? describe(i - 1) : null);
        });
    }

    internal static void BindLabel(Control label, Func<string> name, Func<int> level)
    {
        Func<string> description = () => Describe(name(), level());
        new Binding(label, p => label.ClientRectangle.Contains(label.PointToClient(p)) ? description() : null, description);
    }

    internal static void BindGrid(DataGridView grid)
    {
        new Binding(grid, null, () => {
            var cell = grid.CurrentCell;
            if (cell == null) return null;
            string tip = cell.ToolTipText;
            return !String.IsNullOrEmpty(tip) ? tip : grid.Rows[cell.RowIndex].Cells[0].ToolTipText;
        });
    }

    static string Describe(string name, int level)
    {
        return String.IsNullOrEmpty(name) ? null : SkillEffects.Describe(name, level);
    }

    sealed class Binding
    {
        const TextFormatFlags Format = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        readonly Control control;
        readonly Func<Point, string> hover;
        readonly Func<string> current;
        Timer timer;
        ToolTip tip;
        string pending, displayed;
        int since;
        bool keyboard;
        Size size;

        internal Binding(Control control, Func<Point, string> hover, Func<string> current)
        {
            this.control = control;
            this.hover = hover;
            this.current = current;
            if (hover != null) {
                control.MouseEnter += delegate { BeginTracking(); };
                control.MouseMove += delegate { BeginTracking(); };
                control.MouseLeave += delegate { if (!DropOpen() && !keyboard) Reset(); };
            }
            control.HelpRequested += (s, e) => { if (ShowCurrent()) e.Handled = true; };
            control.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.F1 && ShowCurrent()) { e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape && keyboard) Reset();
            };
            control.Leave += delegate { if (!DropOpen()) Reset(); };
            control.VisibleChanged += delegate { if (!control.Visible) Reset(); };
            control.HandleDestroyed += delegate {
                if (timer != null) timer.Stop();
                if (tip != null) { tip.Dispose(); tip = null; }
                pending = displayed = null;
                keyboard = false;
            };
            control.Disposed += delegate {
                if (timer != null) timer.Dispose();
                if (tip != null) tip.Dispose();
            };
        }

        bool DropOpen()
        {
            var combo = control as ComboBox;
            return combo != null && combo.IsHandleCreated && combo.DroppedDown;
        }

        internal void BeginTracking()
        {
            if (!control.IsHandleCreated || control.Disposing || control.IsDisposed || !control.Visible) return;
            if (keyboard) Reset();
            if (timer == null) {
                timer = new Timer { Interval = 110 };
                timer.Tick += delegate { Track(); };
            }
            if (!timer.Enabled) { timer.Start(); Track(); }
        }

        void Track()
        {
            Point mouse = Control.MousePosition;
            if (!control.IsHandleCreated || !control.Visible || !control.Enabled ||
                (!DropOpen() && !control.ClientRectangle.Contains(control.PointToClient(mouse)))) { Reset(); return; }
            string next = hover(mouse);
            if (!String.Equals(next, pending, StringComparison.Ordinal)) {
                Hide();
                pending = next;
                since = Environment.TickCount;
            }
            if (!String.IsNullOrEmpty(next) && displayed == null && unchecked(Environment.TickCount - since) >= 350)
                Show(next, mouse);
        }

        bool ShowCurrent()
        {
            if (!control.IsHandleCreated || control.Disposing || control.IsDisposed) return false;
            string text = current();
            if (String.IsNullOrEmpty(text)) { Reset(); return false; }
            Reset();
            keyboard = true;
            Show(text, control.PointToScreen(new Point(0, control.Height)));
            return true;
        }

        void Show(string text, Point reference)
        {
            var area = Screen.FromPoint(reference).WorkingArea;
            int pad = DeskTheme.Pixels(control,8), verticalPad = DeskTheme.Pixels(control,6);
            int width = Math.Max(DeskTheme.Pixels(control,80), Math.Min(DeskTheme.Pixels(control,460), area.Width-3*pad));
            size = TextRenderer.MeasureText(text, control.Font, new Size(width-2*pad, Int32.MaxValue), Format);
            size = new Size(Math.Min(width, size.Width+2*pad),size.Height+2*verticalPad);
            if (tip == null) {
                tip = new ToolTip { ShowAlways = true, UseFading = false, UseAnimation = false, OwnerDraw = true };
                tip.Popup += (s, e) => e.ToolTipSize = size;
                tip.Draw += (s, e) => {
                    e.DrawBackground(); e.DrawBorder();
                    var bounds = Rectangle.Inflate(e.Bounds,-DeskTheme.Pixels(control,8),-DeskTheme.Pixels(control,6));
                    TextRenderer.DrawText(e.Graphics, e.ToolTipText, control.Font, bounds, SystemColors.InfoText, Format);
                };
            }
            Rectangle origin = control.RectangleToScreen(control.ClientRectangle);
            var combo = control as ComboBox;
            Rect drop;
            if (combo != null && DropOpen() && GetWindowRect(DropList(combo), out drop)) origin = drop.Bounds;
            int x = origin.Right + 8, y = reference.Y + 8;
            if (x + size.Width > area.Right) {
                x = origin.Left - size.Width - 8;
                if (x < area.Left) { x = reference.X + 15; y = reference.Y + 24; }
            }
            var anchor = new Point(Math.Max(area.Left, Math.Min(x, area.Right - size.Width)),
                Math.Max(area.Top, Math.Min(y, area.Bottom - size.Height)));
            tip.Show(text, control, control.PointToClient(anchor), 20000);
            displayed = text;
        }

        void Hide()
        {
            if (displayed != null && tip != null && control.IsHandleCreated && !control.Disposing && !control.IsDisposed)
                tip.Hide(control);
            displayed = null;
        }

        internal void Reset()
        {
            if (timer != null) timer.Stop();
            Hide();
            pending = null;
            keyboard = false;
        }
    }
}

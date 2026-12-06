using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class DisplayScalingAudit
{
    [DllImport("user32.dll")]
    static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);

    [DllImport("user32.dll")]
    static extern bool AreDpiAwarenessContextsEqual(IntPtr first, IntPtr second);

    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    static extern int GetLogFont(IntPtr font, int count, IntPtr result);

    sealed class Probe : AppForm
    {
        internal readonly Panel Ruler = new Panel { Size = new Size(192, 96), Location = new Point(16, 16) };
        internal readonly Panel Canvas = new Panel { Dock = DockStyle.Fill };
        internal readonly Label Section = new Label { Text = "装备与技能", Font = DeskTheme.Heading };
        internal readonly DeskTextBox Detail = new DeskTextBox { Text = "会心击【属性】 Lv1", Multiline = true };
        internal readonly DataGridView Grid = new DataGridView { Font = DeskTheme.Body };
        internal Probe()
        {
            Font = DeskTheme.Body;
            ClientSize = new Size(400, 300);
            MinimumSize = new Size(250, 178);
            ShowInTaskbar = false;
            Opacity = 0;
            Canvas.Controls.Add(Ruler);
            DeskTheme.StyleGrid(Grid);
            Grid.Columns.Add("skills", "技能");
            Ruler.Controls.AddRange(new Control[] { Section, Detail, Grid });
            Controls.Add(Canvas);
        }
    }

    static bool CorrectType(Probe form)
    {
        int dpi = form.DeviceDpi;
        int expectedPixels = (int)Math.Round(DeskTheme.Body.SizeInPoints * dpi / 72);
        var buffer = Marshal.AllocHGlobal(92);
        int pixels;
        try {
            var font = SendMessage(form.Detail.Handle, 0x0031, IntPtr.Zero, IntPtr.Zero);
            if (GetLogFont(font, 92, buffer) == 0) return false;
            pixels = Math.Abs(Marshal.ReadInt32(buffer));
        } finally { Marshal.FreeHGlobal(buffer); }
        double heading = form.Section.Font.SizeInPoints * DeskTypography.SystemDpi / dpi;
        double grid = form.Grid.Columns[0].HeaderCell.InheritedStyle.Font.SizeInPoints * DeskTypography.SystemDpi / dpi;
        Console.WriteLine("At {0} DPI: edit pixels={1}, expected={2}; logical heading={3:F1}pt, header={4:F1}pt.",
            dpi, pixels, expectedPixels, heading, grid);
        return Math.Abs(pixels - expectedPixels) <= 1 && Math.Abs(heading - DeskTheme.Heading.SizeInPoints) < .1 &&
            Math.Abs(grid - DeskTheme.Body.SizeInPoints) < .1;
    }

    static bool DialogMatches(Probe owner, Probe dialog, int dpi, bool checkOpeningBounds = false)
    {
        bool matched = false;
        using (var timer = new Timer { Interval = 100 }) {
            timer.Tick += delegate {
                timer.Stop();
                Console.WriteLine("Dialog: Windows={0}, managed={1}, child={2}, ruler={3}",
                    GetDpiForWindow(dialog.Handle), dialog.DeviceDpi, dialog.Ruler.DeviceDpi, dialog.Ruler.Size);
                matched = CorrectType(dialog) && GetDpiForWindow(dialog.Handle) == dpi && dialog.DeviceDpi == dpi &&
                    dialog.Ruler.DeviceDpi == dpi && dialog.Ruler.Size == new Size(dpi * 2, dpi);
                if (checkOpeningBounds) {
                    var work = Screen.FromControl(owner).WorkingArea;
                    matched = matched && work.Contains(dialog.Bounds) &&
                        dialog.Width <= Math.Floor(work.Width * .92) && dialog.Height <= Math.Floor(work.Height * .90);
                    Console.WriteLine("Usable desktop {0}, initial window {1}.", work, dialog.Bounds);
                }
                dialog.Close();
            };
            timer.Start();
            dialog.ShowDialog(owner);
        }
        return matched;
    }

    [STAThread]
    static int Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var probe = new Probe())
        using (var reused = new Probe { StartPosition = FormStartPosition.CenterParent })
        {
            probe.Show();
            Application.DoEvents();
            int dpi = (int)GetDpiForWindow(probe.Handle);
            bool perMonitor = AreDpiAwarenessContextsEqual(
                GetWindowDpiAwarenessContext(probe.Handle), new IntPtr(-4));
            var expected = new Size(dpi * 2, dpi);
            var original = probe.Size;
            for (int i = 0; i < 3; i++) {
                probe.Size = original + new Size(80, 60);
                probe.Size = original;
                Application.DoEvents();
            }
            Console.WriteLine("PerMonitorV2={0}, Windows DPI={1}, WinForms DPI={2}, ruler={3}, expected={4}",
                perMonitor, dpi, probe.DeviceDpi, probe.Ruler.Size, expected);
            if (!perMonitor || dpi != probe.DeviceDpi || probe.Ruler.Size != expected) return 1;
            var initialScreen = Screen.FromControl(probe);
            var screens = new System.Collections.Generic.List<Screen>(Screen.AllScreens);
            screens.Add(initialScreen);
            foreach (var screen in screens) {
                probe.Location = screen.WorkingArea.Location + new Size(60, 60);
                Application.DoEvents();
                int currentDpi = (int)GetDpiForWindow(probe.Handle);
                var size = new Size(currentDpi * 4, currentDpi * 3);
                probe.ClientSize = size;
                Application.DoEvents();
                Console.WriteLine("{0} at {1} DPI: client={2}, canvas={3}, ruler={4}, minimum={5}", screen.DeviceName,
                    currentDpi, probe.ClientSize, probe.Canvas.Size, probe.Ruler.Size, probe.MinimumSize);
                if (!CorrectType(probe) || probe.DeviceDpi != currentDpi || probe.Canvas.Size != probe.ClientSize ||
                    probe.MinimumSize.Width > size.Width || probe.MinimumSize.Height > size.Height ||
                    probe.Ruler.Size != new Size(currentDpi * 2, currentDpi)) return 1;
                using (var dialog = new Probe { StartPosition = FormStartPosition.CenterParent })
                    if (!DialogMatches(probe, dialog, currentDpi)) return 1;
                using (var large = new Probe { ClientSize = new Size(2000, 1500), StartPosition = FormStartPosition.CenterParent })
                    if (!DialogMatches(probe, large, currentDpi, true)) return 1;
                if (!DialogMatches(probe, reused, currentDpi)) return 1;
            }
            return 0;
        }
    }
}

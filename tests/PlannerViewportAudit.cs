using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Run once with the product's DPI configuration and once with "96" on a scaled display.
internal static class PlannerViewportAudit
{
    [DllImport("user32.dll")]
    static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Explicit, Size = 92)]
    struct LogFont { [FieldOffset(0)] internal int Height; }
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    static extern int ReadFont(IntPtr handle, int bytes, out LogFont font);

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls) {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    static T Named<T>(Control root, string name) where T : Control
    {
        return root.Controls.Find(name, true).OfType<T>().Single();
    }

    static Button Button(Form form, string text)
    {
        return Descendants(form).OfType<Button>().Single(b => b.Text == text);
    }

    static void VerifyVisibleControls(Form form)
    {
        Application.DoEvents();
        foreach (var control in Descendants(form).Where(c => c.Visible &&
            (c is ButtonBase || c is ComboBox || c is TextBox || c is ListBox || c is DataGridView ||
             c is Label && c.AutoSize && c.Text.Length > 0))) {
            for (Control parent = control.Parent; parent != null; parent = parent.Parent) {
                var scroll = parent as Panel;
                if (scroll != null && scroll.AutoScroll) scroll.ScrollControlIntoView(control);
            }
            var bounds = control.Parent.RectangleToScreen(control.Bounds);
            var visible = bounds;
            for (Control parent = control.Parent; parent != null; parent = parent.Parent)
                visible.Intersect(parent.RectangleToScreen(parent.ClientRectangle));
            int height = bounds.Height;
            if (control is Label || control is DataGridView || control is ListBox || control is TextBox && ((TextBox)control).Multiline)
                height = Math.Min(height, 2 * control.Font.Height);
            Check(bounds.Height >= control.Font.Height && visible.Width >= bounds.Width - 1 && visible.Height >= height - 1,
                form.Text + " " + form.Size + " clips " + control.Name + " " + control.Text + " " + bounds + " into " + visible +
                "; parent " + control.Parent.RectangleToScreen(control.Parent.ClientRectangle) + "; form " + form.RectangleToScreen(form.ClientRectangle));
            if (control is ButtonBase || control is ComboBox)
                foreach (Control other in control.Parent.Controls)
                    if (other != control && other.Visible && (other is ButtonBase || other is ComboBox || other is TextBox))
                        Check(!control.Bounds.IntersectsWith(other.Bounds), control.Name + " overlaps " + other.Name);
        }
    }

    static void Resize(Form form, int width, int height)
    {
        form.ClientSize = new Size(DeskTheme.Pixels(form, width), DeskTheme.Pixels(form, height));
        Application.DoEvents();
    }

    static void CheckTabCaptions(TabControl tabs)
    {
        using (var graphics = tabs.CreateGraphics())
        using (var selectedFont = new Font(tabs.Font, tabs.Font.Style | FontStyle.Bold)) {
            for (int i = 0; i < tabs.TabCount; i++) {
                var tab = tabs.GetTabRect(i);
                int inset = DeskTheme.Pixels(tabs, 2);
                tab.Inflate(-inset, -inset);
                var text = TextRenderer.MeasureText(graphics, tabs.TabPages[i].Text, selectedFont, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                Check(tab.Width >= text.Width && tab.Height >= text.Height,
                    "Clipped tab caption " + tabs.TabPages[i].Text + ": " + tab.Size + " for " + text);
            }
        }
    }

    static void CheckFont(Control control, Font expectedRole)
    {
        var expected = DeskTheme.FontFor(control, expectedRole);
        Check(Math.Abs(control.Font.SizeInPoints - expected.SizeInPoints) < .1f &&
            control.Font.Style == expected.Style, control.Name + " uses the wrong font on " + control.DeviceDpi + " DPI");
        if (control is ComboBox || control is ListBox) {
            LogFont native;
            var handle = SendMessage(control.Handle, 0x0031, IntPtr.Zero, IntPtr.Zero);
            int expectedPixels = (int)Math.Round(expectedRole.SizeInPoints * control.DeviceDpi / 72d);
            Check(ReadFont(handle, Marshal.SizeOf(typeof(LogFont)), out native) > 0 &&
                Math.Abs(Math.Abs(native.Height) - expectedPixels) <= 1, control.Name + " native font " + native.Height +
                " should be " + -expectedPixels + " at " + control.DeviceDpi + " DPI; managed pt=" + control.Font.SizeInPoints);
            using (var graphics = control.CreateGraphics()) {
                int glyph = TextRenderer.MeasureText(graphics, "装备", control.Font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Height;
                int row = control is ComboBox ? ((ComboBox)control).ItemHeight : ((ListBox)control).ItemHeight;
                Check(row >= glyph, control.Name + " text needs " + glyph + " pixels; item is " + row);
            }
        }
    }

    static void CheckFreshPlannerFonts(Screen screen)
    {
        using (var owner = new AppForm { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual }) {
            owner.Location = screen.WorkingArea.Location + new Size(40, 40); owner.Show(); Application.DoEvents();
            var request = PlanRules.MakeRequest(null, null);
            var pieces = Enumerable.Range(0, 7).Select(p => request.Candidates[p].First()).ToArray();
            var current = PlanRules.Create(pieces, null, request.Jewels, request.Goals);
            foreach (var planner in new Form[] { new PlannerForm(null, null), new PlannerEditor(request),
                new PlannerLocksForm(request, current), new PlannerExtrasForm(request, current) })
                using (planner)
                using (var timer = new System.Windows.Forms.Timer { Interval = 60 }) {
                    planner.Opacity = 0; planner.ShowInTaskbar = false;
                    Exception failure = null;
                    timer.Tick += delegate {
                        timer.Stop();
                        try {
                            Check(Screen.FromControl(planner).DeviceName == screen.DeviceName &&
                                planner.DeviceDpi == owner.DeviceDpi, "Planner first opened on the wrong display");
                            if (planner is PlannerForm || planner is PlannerEditor) {
                                CheckFont(Named<ComboBox>(planner, "goalWeaponType"), DeskTheme.Body);
                                CheckFont(Named<ComboBox>(planner, "goalWeapon"), DeskTheme.Body);
                            }
                            if (planner is PlannerForm) {
                                CheckFont(Named<ListBox>(planner, "goalSkills"), DeskTheme.Body);
                                CheckFont(Named<ListBox>(planner, "goalCategories"), DeskTheme.Body);
                                CheckFont(Named<ComboBox>(planner, "goalLevel"), DeskTheme.Body);
                                CheckFont(Named<Label>(planner, "goalEffect"), DeskTheme.Caption);
                                CheckFont(Named<Label>(planner, "detailMatchCount"), DeskTheme.Stat);
                                Named<TextBox>(planner, "goalFilter").Text = "体术"; Button(planner, "添加 / 更新").PerformClick();
                                var search = Button(planner, "搜索配装"); search.PerformClick();
                                var elapsed = Stopwatch.StartNew();
                                while (!search.Enabled && elapsed.ElapsedMilliseconds < 30000) { Application.DoEvents(); Thread.Sleep(10); }
                                var candidates = Named<DataGridView>(planner, "plannerCandidates");
                                Check(candidates.Visible && candidates.Rows.Count > 1, "Expected several visible candidates");
                                CheckFont(candidates, DeskTheme.Body);
                                var equipment = Named<DataGridView>(planner, "detailEquipment");
                                CheckFont(equipment, DeskTheme.Body);
                                var part = equipment.Columns[0];
                                using (var graphics = equipment.CreateGraphics()) {
                                    int text = TextRenderer.MeasureText(graphics, part.HeaderText, equipment.Font, Size.Empty,
                                        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                                    Check(part.Width >= text + part.HeaderCell.InheritedStyle.Padding.Horizontal + DeskTheme.Pixels(equipment, 16),
                                        "The equipment part header is too narrow for its native text and insets");
                                }
                            } else if (planner is PlannerEditor) {
                                CheckFont(Named<ListBox>(planner, "plannerParts"), DeskTheme.Body);
                                CheckFont(Named<DataGridView>(planner, "plannerSkillTotals"), DeskTheme.Body);
                            } else if (planner is PlannerLocksForm) {
                                CheckFont(Named<ComboBox>(planner, "plannerLock1"), DeskTheme.Body);
                            } else if (planner is PlannerExtrasForm) {
                                CheckFont(Named<ComboBox>(planner, "extraSkillCategory"), DeskTheme.Body);
                                CheckFont(Descendants(planner).OfType<ListBox>().Single(), DeskTheme.Body);
                            }
                        }
                        catch (Exception error) { failure = error; }
                        finally { planner.Close(); }
                    };
                    timer.Start(); planner.ShowDialog(owner);
                    if (failure != null) throw failure;
                }
            Console.WriteLine("Fresh planner fonts matched on " + screen.Bounds.Size + " at " + owner.DeviceDpi + " DPI.");
            owner.Close();
        }
    }

    static void CheckDialogs(PlanRequest plan, PlanResult current)
    {
        foreach (var dialog in new Form[] { new PlannerLocksForm(plan, current), new PlannerExtrasForm(plan, current) })
            using (dialog) {
                dialog.Opacity = 0; dialog.ShowInTaskbar = false; dialog.Show();
                foreach (var size in new[] { new Size(780, 455), new Size(530, 340), new Size(810, 390) }) {
                    Resize(dialog, size.Width, size.Height);
                    VerifyVisibleControls(dialog);
                }
                dialog.Close();
            }
    }

    static void CheckCustomSlots(PlannerForm form, ComboBox weapon)
    {
        weapon.SelectedIndex = 1;
        Exception failure = null;
        bool visited = false;
        using (var timer = new System.Windows.Forms.Timer { Interval = 30 }) {
            timer.Tick += delegate {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "自定武器孔位");
                if (dialog == null) return;
                timer.Stop();
                try {
                    Check(dialog.DeviceDpi == form.DeviceDpi, "Socket dialog has a different DPI from its owner");
                    VerifyVisibleControls(dialog);
                    Check(Descendants(dialog).OfType<ComboBox>().Count(c => c.Visible) == 3, "Missing weapon socket selector");
                    visited = true;
                }
                catch (Exception e) { failure = e; }
                finally { dialog.Close(); }
            };
            timer.Start(); Named<Button>(form, "planWeaponConfigure").PerformClick();
        }
        if (failure != null) throw failure;
        Check(visited, "Socket dialog did not open");
    }

    static void MoveAcrossDisplays(PlannerForm form, DataGridView candidates)
    {
        var origin = Screen.FromControl(form);
        var bounds = form.Bounds;
        foreach (var screen in Screen.AllScreens.Where(s => s.DeviceName != origin.DeviceName).Concat(new[] { origin })) {
            form.Location = new Point(screen.WorkingArea.Left + 30, screen.WorkingArea.Top + 30);
            Application.DoEvents();
            Resize(form, 650, 370);
            if (Named<RadioButton>(form, "plannerResultPage").Visible)
                Named<RadioButton>(form, "plannerResultPage").Checked = true;
            Check(form.Controls[0].Size == form.ClientSize, "Root layout kept the previous monitor's size");
            VerifyVisibleControls(form);
            Check(candidates.CurrentCell.RowIndex == 1, "Moving to another monitor changed the selected candidate");
            Console.WriteLine("After moving to " + screen.DeviceName + ": " + form.DeviceDpi + " DPI.");
        }
        form.Bounds = bounds;
    }

    static void Run()
    {
        using (var form = new PlannerForm(null, null)) {
            form.Opacity = 0; form.ShowInTaskbar = false; form.Show(); Application.DoEvents();
            Console.WriteLine("Planner viewport DPI: " + form.DeviceDpi);
            var edit = Named<RadioButton>(form, "plannerInputPage");
            var results = Named<RadioButton>(form, "plannerResultPage");
            var weapon = Named<ComboBox>(form, "goalWeapon");
            var filter = Named<TextBox>(form, "goalFilter");
            var skills = Named<ListBox>(form, "goalSkills");
            var effect = Named<Label>(form, "goalEffect");
            var target = Descendants(form).OfType<DataGridView>().Single(g => g.Columns[0].HeaderText == "目标");
            var rows = Named<DataGridView>(form, "plannerCandidates");
            var search = Button(form, "搜索配装");
            CheckCustomSlots(form, weapon);
            weapon.SelectedIndex = 2;
            filter.Text = "体术"; Button(form, "添加 / 更新").PerformClick();
            string longSkill = PlannerCatalog.SkillCaps.Keys.Where(s => SkillCatalog.Category(s) != "武器特有效果")
                .OrderByDescending(s => SkillEffects.Summary(s, 1).Length).First();
            filter.Text = longSkill;
            Check(skills.SelectedItem as string == longSkill, "Long skill was unavailable");
            foreach (var size in new[] { new Size(1150, 700), new Size(850, 470), new Size(510, 315), new Size(930, 410) }) {
                Resize(form, size.Width, size.Height);
                if (edit.Visible) edit.Checked = true;
                VerifyVisibleControls(form);
                Check(effect.Height + 1 >= effect.GetPreferredSize(new Size(effect.Width, 0)).Height,
                    "Selected effect text was clipped at " + size + ": " + effect.Text);
                Check(skills.ClientSize.Height >= 2 * skills.ItemHeight && Named<ComboBox>(form, "planGogGroup").Visible,
                    "Skill list or Gog selectors disappeared during resize");
            }
            Resize(form, 540, 375);
            Check(edit.Visible && edit.Checked, "Narrow windows should expose the work area selector");
            var status = Named<Label>(form, "plannerSearchStatus");
            status.Text = String.Concat(Enumerable.Repeat("暂存不适用的目标技能，切回原武器会恢复。", 30));
            Application.DoEvents();
            Check(((Panel)status.Parent).VerticalScroll.Visible && status.Parent.Height < status.Height,
                "A long status message should scroll inside its own area: label " + status.Size + ", viewport " + status.Parent.Size);
            search.PerformClick();
            Check(results.Checked && Button(form, "取消").Visible, "Cancel is unavailable from compact results");
            var elapsed = Stopwatch.StartNew();
            while (!search.Enabled && elapsed.ElapsedMilliseconds < 30000) { Application.DoEvents(); Thread.Sleep(10); }
            Check(rows.Rows.Count > 1 && target.Rows.Count == 1, "Real search did not preserve the target or candidates");
            rows.CurrentCell = rows.Rows[1].Cells[0];
            var tabs = Named<TabControl>(form, "detailTabs");
            foreach (var size in new[] { new Size(1120, 410), new Size(540, 375), new Size(1120, 700) }) {
                Resize(form, size.Width, size.Height);
                if (results.Visible) results.Checked = true;
                for (int page = 0; page < tabs.TabCount; page++) { tabs.SelectedIndex = page; VerifyVisibleControls(form); }
                CheckTabCaptions(tabs);
                Check(rows.CurrentCell.RowIndex == 1, "Resizing changed the selected candidate");
            }
            MoveAcrossDisplays(form, rows);
            var plan = PlanRules.MakeRequest(null, null);
            var pieces = Enumerable.Range(0, 7).Select(p => plan.Candidates[p].First()).ToArray();
            CheckDialogs(plan, PlanRules.Create(pieces, null, plan.Jewels, plan.Goals));
            form.Close();
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        try {
            if (args.Contains("96")) SetThreadDpiAwarenessContext(new IntPtr(-1));
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Run(); Console.WriteLine("Resize, scrolling, skill text, candidate selection and planner dialogs passed.");
            CheckFreshPlannerFonts(Screen.AllScreens.FirstOrDefault(s => s.Bounds.Size == new Size(1920, 1080)) ?? Screen.PrimaryScreen);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}

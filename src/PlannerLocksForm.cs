using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class PlannerLocksForm : AppForm
{
    static readonly string[] Parts = { "", "头部", "胸部", "腕部", "腰部", "腿部", "护石" };
    readonly PlanRequest request;
    readonly ComboBox[] choices = new ComboBox[7];
    readonly TextBox filter = new DeskTextBox { Name = "lockFilter", Dock = DockStyle.Fill, AccessibleName = "筛选装备名、技能或套装" };
    readonly Label status = new Label { AutoSize = true, ForeColor = DeskTheme.Forest, Anchor = AnchorStyles.Left };
    readonly Dictionary<PlanPiece, string> descriptions = new Dictionary<PlanPiece, string>();
    bool populating;
    internal PlanPiece[] Locked { get; private set; }

    internal PlannerLocksForm(PlanRequest request, PlanResult current)
    {
        this.request = request;
        Locked = (PlanPiece[])request.Locked.Clone();
        Text = "锁定装备"; Font = DeskTheme.Body; BackColor = DeskTheme.Canvas; ForeColor = DeskTheme.Ink;
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(695, 415); MinimumSize = new Size(465, 320);
        var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(14) };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 2; i++) page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(page);
        page.Controls.Add(new Label { Text = "锁定的装备会出现在每套搜索结果中，珠子仍可自动调整。", AutoSize = true,
            Dock = DockStyle.Top, Font = DeskTheme.Caption, ForeColor = DeskTheme.Muted, Margin = new Padding(0, 0, 0, 8) }, 0, 0);
        var search = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        search.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); search.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        search.Controls.Add(new Label { Text = "搜装备或技能", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        search.Controls.Add(filter, 1, 0); page.Controls.Add(search, 0, 1);

        var rows = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 6, Margin = new Padding(0, 6, 0, 0) };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int part = 1; part <= 6; part++) {
            int slot = part;
            rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rows.Controls.Add(new Label { Text = Parts[part], AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 8, 4) }, 0, part - 1);
            var picker = new DropdownPicker { Name = "plannerLock" + part, AccessibleName = "锁定" + Parts[part],
                Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, IntegralHeight = false, DropDownHeight = 330,
                FormattingEnabled = true };
            foreach (var piece in request.Candidates[part])
                if (piece != null && !descriptions.ContainsKey(piece)) descriptions.Add(piece, Describe(piece));
            picker.Format += (s, e) => {
                var piece = e.ListItem as PlanPiece;
                if (piece != null) e.Value = descriptions[piece];
            };
            picker.DropDown += delegate {
                using (var graphics = picker.CreateGraphics()) {
                    int textWidth = picker.Items.Cast<object>().Max(item =>
                        TextRenderer.MeasureText(graphics, picker.GetItemText(item), picker.Font).Width);
                    int available = Screen.FromControl(picker).WorkingArea.Width;
                    picker.DropDownWidth = Math.Min(available, Math.Max(picker.Width, textWidth + SystemInformation.VerticalScrollBarWidth +
                        DeskTheme.Pixels(picker, 12)));
                    picker.DropDownHeight = Math.Min(Screen.FromControl(picker).WorkingArea.Height / 2, DeskTheme.Pixels(picker, 330));
                }
            };
            picker.SelectedIndexChanged += (s, e) => {
                if (populating) return;
                Locked[slot] = picker.SelectedItem as PlanPiece;
                UpdateStatus();
            };
            choices[part] = picker;
            rows.Controls.Add(picker, 1, part - 1);
            var resultPiece = current == null ? null : current.Pieces[part];
            if (resultPiece != null && request.Candidates[part].Any(p => Available(p) && p.Key == resultPiece.Key)) {
                var use = Button("使用方案中的" + Parts[part], "useResultLock" + part);
                use.Click += (s, e) => {
                    Locked[slot] = request.Candidates[slot].First(p => p.Key == resultPiece.Key);
                    FilterChoices();
                };
                rows.Controls.Add(use, 2, part - 1);
            }
        }
        var scroll = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, AutoScroll = true };
        var fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize)); fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fields.Controls.Add(rows, 0, 0); fields.Controls.Add(status, 0, 1);
        scroll.Controls.Add(fields); page.Controls.Add(scroll, 0, 2);

        var footer = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 4, AutoSize = true, Margin = Padding.Empty };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var clear = Button("清空锁定", "clearPlannerLocks");
        clear.Click += (s, e) => { Array.Clear(Locked, 1, 6); FilterChoices(); };
        var cancel = Button("取消", "cancelPlannerLocks"); cancel.DialogResult = DialogResult.Cancel;
        var apply = Button("应用锁定", "applyPlannerLocks", true); apply.DialogResult = DialogResult.OK;
        footer.Controls.Add(clear, 0, 0); footer.Controls.Add(cancel, 2, 0); footer.Controls.Add(apply, 3, 0);
        page.Controls.Add(footer, 0, 3); AcceptButton = apply; CancelButton = cancel;
        filter.TextChanged += (s, e) => FilterChoices();
        FilterChoices();
    }

    static bool Available(PlanPiece piece) { return piece != null && piece.Key != "empty:" + piece.Part; }

    static string Describe(PlanPiece piece)
    {
        var details = piece.Skills.Select(s => s.Key + " Lv" + s.Value).Concat(piece.Sets.Keys).ToList();
        if (piece.Slots.Count > 0)
            details.Add(String.Join("/", piece.Slots.Select(s => (s.Weapon ? "武" : "防") + s.Level)));
        return piece.Name + (details.Count > 0 ? "　·　" + String.Join("、", details) : "");
    }

    void FilterChoices()
    {
        string text = filter.Text.Trim();
        populating = true;
        try {
            for (int part = 1; part <= 6; part++) {
                var box = choices[part];
                var selected = Locked[part];
                box.BeginUpdate();
                try {
                    box.Items.Clear();
                    box.Items.Add("不限，自动选择");
                    foreach (var piece in request.Candidates[part])
                        if (Available(piece) && (piece == selected || descriptions[piece].IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0))
                            box.Items.Add(piece);
                    box.SelectedIndex = selected == null ? 0 : Math.Max(0, box.Items.IndexOf(selected));
                }
                finally { box.EndUpdate(); }
            }
        }
        finally { populating = false; }
        UpdateStatus();
    }

    void UpdateStatus()
    {
        status.Text = "已锁定 " + Locked.Skip(1).Count(p => p != null) + " / 6 个部位";
    }

    static Button Button(string text, string name, bool primary = false)
    {
        var button = new Button { Text = text, Name = name, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(7, 2, 7, 2), Anchor = AnchorStyles.Right };
        DeskTheme.StyleButton(button, primary);
        return button;
    }
}

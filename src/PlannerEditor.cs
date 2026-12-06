using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class PlannerEditor : AppForm
{
    static readonly string[] Parts = { "武器", "头部", "胸部", "腕部", "腰部", "腿部", "护石" };
    readonly PlanRequest request;
    readonly PlanPiece[] pieces = new PlanPiece[7];
    readonly bool[] keepForged = new bool[7];
    readonly Dictionary<int, int> mounted = new Dictionary<int, int>();
    readonly Dictionary<int, PlanJewel> jewels;
    readonly PlannerWeaponPicker weapon = new PlannerWeaponPicker();

    readonly ListBox parts = new ListBox { Name = "plannerParts", Dock = DockStyle.Top, IntegralHeight = false, HorizontalScrollbar = true };
    readonly TextBox filter = new DeskTextBox { Name = "plannerPieceFilter", Dock = DockStyle.Fill };
    readonly ComboBox equipment = Picker("plannerPiece");
    readonly CheckBox useTranscendedArmor = new DeskSwitch { Name = "manualUseTranscendedArmor", Text = "使用极限强化防具",
        Checked = true, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(6, 3, 3, 3) };
    readonly CheckBox transcend = new CheckBox { Name = "manualArmorTranscend", Text = "此件按极限强化满级计算",
        AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 4, 3, 0) };
    readonly TableLayoutPanel filterRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
    readonly Label pieceDetails = Caption("");
    readonly GroupBox socketBox = new GroupBox { Text = "装饰品", Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
    readonly TableLayoutPanel sockets = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
    readonly TextBox jewelFilter = new DeskTextBox { Name = "plannerJewelFilter", Dock = DockStyle.Fill, AccessibleName = "按珠子或技能名筛选" };
    readonly TableLayoutPanel jewelFilterRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
    readonly Label summary = Caption(""), copyStatus = Caption("");
    readonly DataGridView totals = new DataGridView { Name = "plannerSkillTotals", Dock = DockStyle.Fill, ReadOnly = true,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false,
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    bool updating;
    int part;

    sealed class Choice<T> where T : class
    {
        internal T Value;
        internal string Text;
        public override string ToString() { return Text; }
    }

    internal PlannerEditor(PlanRequest request)
    {
        this.request = request;
        jewels = request.Jewels.ToDictionary(j => j.Id);
        pieces[0] = weapon.Weapon;
        for (int i = 1; i < pieces.Length; i++) pieces[i] = PlanRules.Empty(i);

        Name = "plannerEditor"; Text = "手动配装"; Font = DeskTheme.Body; ForeColor = DeskTheme.Ink;
        BackColor = DeskTheme.Canvas; AutoScaleMode = AutoScaleMode.Dpi; StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false; MinimizeBox = false; MinimumSize = new Size(620, 360); ClientSize = new Size(1030, 670);
        var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Padding = new Padding(12) };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48)); page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize)); page.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(page);
        page.Controls.Add(weapon, 0, 0); page.SetColumnSpan(weapon, 2);
        var gearHeader = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty, ColumnCount = 2 };
        gearHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); gearHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var leftTitle = Caption("装备部位"); leftTitle.Font = DeskTheme.Heading;
        DeskTheme.StyleOption(useTranscendedArmor);
        gearHeader.Controls.Add(leftTitle, 0, 0); gearHeader.Controls.Add(useTranscendedArmor, 1, 0); page.Controls.Add(gearHeader, 0, 1);
        var rightTitle = Caption("技能与套装"); rightTitle.Font = DeskTheme.Heading; page.Controls.Add(rightTitle, 1, 1);
        var scrolling = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = DeskTheme.Surface, Padding = new Padding(5) };
        page.Controls.Add(scrolling, 0, 2);
        var left = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(4) };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); scrolling.Controls.Add(left);
        // The table can reflow again after the scroll panel measures it, especially when a
        // vertical scrollbar appears. Publish its settled extent after the current layout pass.
        bool scrollLayoutPending = false;
        EventHandler updateScrollExtent = delegate {
            if (scrollLayoutPending || !scrolling.IsHandleCreated || scrolling.IsDisposed) return;
            scrollLayoutPending = true;
            scrolling.BeginInvoke((MethodInvoker)delegate {
                scrollLayoutPending = false;
                if (!scrolling.IsDisposed) {
                    scrolling.AutoScrollMinSize = new Size(0, left.Height + scrolling.Padding.Vertical);
                    scrolling.PerformLayout();
                }
            });
        };
        left.SizeChanged += updateScrollExtent;
        scrolling.ClientSizeChanged += updateScrollExtent;
        scrolling.HandleCreated += updateScrollExtent;
        parts.DrawMode = DrawMode.OwnerDrawFixed;
        DeskNativeFont.Bind(parts);
        parts.DrawItem += DrawPart;
        parts.HandleCreated += delegate { SizePartList(); };
        parts.SizeChanged += delegate { SizePartList(); };
        parts.FontChanged += delegate { SizePartList(); };
        parts.DpiChangedAfterParent += delegate { SizePartList(); };
        scrolling.ClientSizeChanged += delegate { SizePartList(); };
        parts.AccessibleName = "选择编辑部位"; left.Controls.Add(parts);
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterRow.Controls.Add(Caption("筛选装备"), 0, 0); filter.AccessibleName = "按装备、技能或套装名筛选"; filterRow.Controls.Add(filter, 1, 0);
        left.Controls.Add(filterRow); equipment.AccessibleName = "选择装备"; left.Controls.Add(equipment);
        left.Controls.Add(transcend); left.Controls.Add(pieceDetails);
        sockets.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); sockets.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        jewelFilterRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); jewelFilterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        jewelFilterRow.Controls.Add(Caption("筛选珠子"), 0, 0); jewelFilterRow.Controls.Add(jewelFilter, 1, 0);
        var socketContent = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true };
        socketContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        socketContent.Controls.Add(jewelFilterRow); socketContent.Controls.Add(sockets);
        socketBox.Controls.Add(socketContent); left.Controls.Add(socketBox);
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = DeskTheme.Surface, Padding = new Padding(5) };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); page.Controls.Add(right, 1, 2); right.Controls.Add(summary, 0, 0);
        DeskTheme.StyleGrid(totals); totals.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        totals.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        AddColumn("名称", 31); AddColumn("当前", 30); AddColumn("来源", 39);
        SkillEffectTips.BindGrid(totals);
        right.Controls.Add(totals, 0, 1);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        page.Controls.Add(actions, 0, 3); page.SetColumnSpan(actions, 2);
        var copy = new Button { Name = "copyManualPlan", Text = "复制配装", AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2) };
        DeskTheme.StyleButton(copy, true);
        var close = new Button { Name = "closeManualPlan", Text = "返回", AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, DialogResult = DialogResult.Cancel, Padding = new Padding(4, 2, 4, 2) };
        DeskTheme.StyleButton(close); CancelButton = close;
        copyStatus.Anchor = AnchorStyles.Left;
        actions.Controls.Add(copy); actions.Controls.Add(close); actions.Controls.Add(copyStatus);
        copy.Click += delegate {
            try { Clipboard.SetText(PlannerBuildText.Describe(Current(), request.Jewels)); copyStatus.Text = "已复制配装明细。"; }
            catch (System.Runtime.InteropServices.ExternalException) { copyStatus.Text = "剪贴板被占用，请重试。"; }
        };
        weapon.WeaponChanged += delegate {
            if (!SamePiece(pieces[0], weapon.Weapon)) {
                part = 0; updating = true; filter.Clear(); jewelFilter.Clear(); updating = false;
            }
            ReplacePiece(0, weapon.Weapon); RefreshAll();
        };
        parts.SelectedIndexChanged += delegate {
            if (updating || parts.SelectedIndex < 0) return;
            part = parts.SelectedIndex; updating = true; filter.Clear(); jewelFilter.Clear(); updating = false; RefreshPiece();
        };
        filter.TextChanged += delegate { if (!updating && part != 0) RefreshEquipment(); };
        jewelFilter.TextChanged += delegate { if (!updating) RefreshSocketChoices(); };
        SkillEffectTips.BindCombo(equipment, index => {
            var choice = (Choice<PlanPiece>)equipment.Items[index];
            return choice.Value == null ? "" : ChoiceTip(choice.Text, choice.Value.Skills.Concat(choice.Value.Sets));
        });
        equipment.SelectedIndexChanged += delegate {
            var choice = equipment.SelectedItem as Choice<PlanPiece>;
            if (updating || choice == null || part == 0 || SamePiece(choice.Value, pieces[part])) return;
            keepForged[part] = false;
            ReplacePiece(part, ArmorForSelection(part, choice.Value)); RefreshAll();
        };
        useTranscendedArmor.CheckedChanged += delegate {
            for (int i = 1; i <= 5; i++)
            {
                var forged = request.Candidates[i].Find(p => SamePiece(p, pieces[i]));
                if (forged != null) ReplacePiece(i, ArmorForSelection(i, forged));
            }
            RefreshAll();
        };
        transcend.CheckedChanged += delegate {
            if (updating || !useTranscendedArmor.Checked) return;
            var choice = equipment.SelectedItem as Choice<PlanPiece>;
            if (choice == null || part < 1 || part > 5) return;
            keepForged[part] = !transcend.Checked;
            ReplacePiece(part, ArmorForSelection(part, choice.Value));
            RefreshAll();
        };
        RefreshAll();
    }

    static ComboBox Picker(string name)
    {
        var picker = new DropdownPicker { Name = name, Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList,
            IntegralHeight = false };
        WeaponThumbnails.ConfigureTextPicker(picker);
        picker.DropDown += delegate {
            var area = Screen.FromControl(picker).WorkingArea;
            picker.DropDownWidth = Math.Min(area.Width, picker.DropDownWidth);
            picker.DropDownHeight = Math.Min(area.Height / 2, DeskTheme.Pixels(picker, 325));
        };
        return picker;
    }

    void DrawPart(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= parts.Items.Count) return;
        e.DrawBackground();
        TextRenderer.DrawText(e.Graphics, parts.GetItemText(parts.Items[e.Index]), e.Font, e.Bounds,
            e.ForeColor, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }

    void SizePartList()
    {
        if (!parts.IsHandleCreated || parts.Disposing) return;
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int itemHeight, width;
        using (var graphics = parts.CreateGraphics()) {
            itemHeight = TextRenderer.MeasureText(graphics, "部位", parts.Font, Size.Empty, flags).Height +
                DeskTheme.Pixels(parts, 2);
            width = parts.Items.Cast<object>().Select(item => TextRenderer.MeasureText(graphics,
                item.ToString(), parts.Font, Size.Empty, flags).Width).DefaultIfEmpty(0).Max();
        }
        if (parts.ItemHeight != itemHeight) parts.ItemHeight = itemHeight;
        int border = SystemInformation.Border3DSize.Height * 2;
        if (parts.HorizontalExtent != width) parts.HorizontalExtent = width;
        var viewport = parts.Parent == null ? null : parts.Parent.Parent;
        int visibleRows = viewport == null ? Parts.Length :
            Math.Max(3, Math.Min(Parts.Length, viewport.ClientSize.Height / (2 * itemHeight)));
        int listWidth = parts.Width - border - (visibleRows < Parts.Length ? SystemInformation.VerticalScrollBarWidth : 0);
        int height = itemHeight * visibleRows + border +
            (width > listWidth ? SystemInformation.HorizontalScrollBarHeight : 0);
        if (parts.Height != height) parts.Height = height;
        if (parts.SelectedIndex >= 0 && parts.IsHandleCreated) {
            int rows = Math.Max(1, parts.ClientSize.Height / itemHeight);
            if (parts.SelectedIndex < parts.TopIndex) parts.TopIndex = parts.SelectedIndex;
            else if (parts.SelectedIndex >= parts.TopIndex + rows) parts.TopIndex = parts.SelectedIndex - rows + 1;
        }
    }

    static Label Caption(string text)
    {
        return new Label { Text = text, AutoSize = true, Dock = DockStyle.Top, ForeColor = DeskTheme.Forest,
            Margin = new Padding(3, 5, 3, 5), UseMnemonic = false };
    }

    void AddColumn(string text, int weight)
    {
        totals.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = text, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            FillWeight = weight, SortMode = DataGridViewColumnSortMode.NotSortable });
    }

    static bool SamePiece(PlanPiece first, PlanPiece second)
    {
        return first == second || (first != null && second != null && first.Key == second.Key);
    }

    static string Bonuses(Dictionary<string, int> values, string unit)
    {
        return string.Join("、", values.Where(p => p.Value > 0).Select(p => p.Key + " " + unit + p.Value));
    }

    static string Description(PlanPiece piece)
    {
        if (piece == null) return "";
        return string.Join("　", new[] { Bonuses(piece.Skills, "Lv."), Bonuses(piece.Sets, "+") }.Where(s => s.Length > 0));
    }

    static string ChoiceTip(string title, IEnumerable<KeyValuePair<string, int>> bonuses)
    {
        return string.Join(Environment.NewLine, new[] { title }.Concat(bonuses.Select(p => SkillEffects.AtLevel(p.Key, p.Value)))
            .Where(text => !string.IsNullOrEmpty(text)));
    }

    PlanPiece ArmorForSelection(int slot, PlanPiece forged)
    {
        return useTranscendedArmor.Checked && !keepForged[slot] ? PlannerCatalog.Transcended(forged) : forged;
    }

    void ReplacePiece(int slot, PlanPiece next)
    {
        pieces[slot] = next;
        PlanRules.RefitJewels(next, mounted, jewels);
    }

    void RefreshAll() { RefreshPartList(); RefreshPiece(); RefreshTotals(); }

    void RefreshPartList()
    {
        updating = true;
        parts.BeginUpdate(); parts.Items.Clear();
        for (int i = 0; i < pieces.Length; i++)
            parts.Items.Add(Parts[i] + "　" + PlannerBuildText.EquipmentName(pieces[i]));
        parts.SelectedIndex = part; parts.EndUpdate();
        SizePartList();
        updating = false;
    }

    void RefreshEquipment()
    {
        updating = true; equipment.BeginUpdate(); equipment.Items.Clear();
        var current = pieces[part];
        var empty = PlanRules.Empty(part);
        equipment.Items.Add(new Choice<PlanPiece> { Value = empty, Text = "（未装备）" });
        string query = filter.Text.Trim();
        int selected = 0;
        foreach (var piece in request.Candidates[part])
        {
            if (piece == null || SamePiece(piece, empty)) continue;
            string details = Description(piece), text = piece.Name + (details == "" ? "" : "　" + details);
            bool isCurrent = SamePiece(piece, current);
            if (!isCurrent && text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
            int index = equipment.Items.Add(new Choice<PlanPiece> { Value = piece, Text = text });
            if (isCurrent) selected = index;
        }
        equipment.SelectedIndex = selected;
        equipment.EndUpdate(); updating = false;
    }

    void RefreshPiece()
    {
        var current = pieces[part];
        filterRow.Visible = equipment.Visible = part != 0;
        if (part != 0) RefreshEquipment();
        var choice = equipment.SelectedItem as Choice<PlanPiece>;
        updating = true;
        transcend.Visible = useTranscendedArmor.Checked && part >= 1 && part <= 5 && choice != null && PlannerCatalog.Transcended(choice.Value) != choice.Value;
        transcend.Checked = PlannerCatalog.IsTranscended(current);
        updating = false;
        pieceDetails.Text = part == 0 || SamePiece(current, PlanRules.Empty(part)) ? "" :
            (part < 6 ? "防御 " + current.Defense + "　" : "") + Description(current);
        pieceDetails.Visible = pieceDetails.Text.Length > 0;
        jewelFilterRow.Visible = current.Slots.Count > 0;
        BuildSocketRows();
        RefreshSocketChoices();
    }

    void BuildSocketRows()
    {
        sockets.SuspendLayout();
        foreach (Control control in sockets.Controls.Cast<Control>().ToArray()) control.Dispose();
        sockets.RowStyles.Clear(); sockets.RowCount = 0;
        var piece = pieces[part];
        if (piece == null || piece.Slots.Count == 0)
        {
            var empty = Caption("此部位没有插槽"); sockets.Controls.Add(empty, 0, 0); sockets.SetColumnSpan(empty, 2);
        }
        else for (int slot = 0; slot < piece.Slots.Count; slot++)
        {
            var socket = piece.Slots[slot]; int index = slot;
            var label = Caption((socket.Weapon ? "武器" : "防具") + " " + socket.Level + "级");
            var picker = Picker("plannerSocket" + slot); picker.AccessibleName = Parts[part] + "第" + (slot + 1) + "孔";
            SkillEffectTips.BindCombo(picker, i => {
                var choice = (Choice<PlanJewel>)picker.Items[i];
                return choice.Value == null ? "" : ChoiceTip(choice.Text, choice.Value.Skills);
            });
            sockets.Controls.Add(label, 0, slot); sockets.Controls.Add(picker, 1, slot);
            picker.SelectedIndexChanged += delegate {
                var choice = picker.SelectedItem as Choice<PlanJewel>;
                if (updating || choice == null) return;
                int key = part * 10 + index;
                if (choice.Value == null) mounted.Remove(key);
                else mounted[key] = choice.Value.Id;
                RefreshSocketChoices(); RefreshTotals();
            };
        }
        sockets.ResumeLayout();
    }

    void RefreshSocketChoices()
    {
        var piece = pieces[part]; if (piece == null) return;
        var used = mounted.Values.GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        string query = jewelFilter.Text.Trim();
        updating = true;
        for (int i = 0; i < piece.Slots.Count; i++)
        {
            int key = part * 10 + i, selected;
            bool occupied = mounted.TryGetValue(key, out selected);
            var picker = (ComboBox)sockets.GetControlFromPosition(1, i);
            picker.BeginUpdate(); picker.Items.Clear(); picker.Items.Add(new Choice<PlanJewel> { Text = "（空孔）" }); int chosen = 0;
            foreach (var jewel in request.Jewels.Where(j => PlanRules.Fits(piece.Slots[i], j)).OrderBy(j => j.Name, StringComparer.CurrentCulture))
            {
                int count; used.TryGetValue(jewel.Id, out count);
                int available = jewel.Count - count + (occupied && selected == jewel.Id ? 1 : 0);
                if (available <= 0) continue;
                string text = jewel.Name + "　" + Bonuses(jewel.Skills, "Lv.") + "　可用 " + available;
                if ((!occupied || selected != jewel.Id) && text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                int added = picker.Items.Add(new Choice<PlanJewel> { Value = jewel, Text = text });
                if (occupied && selected == jewel.Id) chosen = added;
            }
            picker.SelectedIndex = chosen; picker.EndUpdate();
        }
        updating = false;
    }

    internal PlanResult Current() { return PlanRules.Create(pieces, mounted, request.Jewels, null); }

    void RefreshTotals()
    {
        var result = Current();
        copyStatus.Text = "";
        summary.Text = "防具防御 " + result.Defense + "　·　空孔 " + (pieces.Sum(p => p.Slots.Count) - mounted.Count);
        totals.Rows.Clear();
        foreach (var pair in result.Skills.OrderBy(p => p.Key)) AddTotal(pair.Key, pair.Value, false);
        foreach (var pair in result.Sets.OrderBy(p => p.Key)) AddTotal(pair.Key, pair.Value, true);
        totals.ClearSelection();
    }

    void AddTotal(string name, int level, bool set)
    {
        var sources = new List<string>();
        for (int i = 0; i < pieces.Length; i++)
        {
            var piece = pieces[i]; int value;
            if (piece != null && (set ? piece.Sets : piece.Skills).TryGetValue(name, out value) && value > 0)
                sources.Add(Parts[i] + " +" + value);
        }
        if (!set)
            foreach (var copies in mounted.OrderBy(p => p.Key).GroupBy(p => jewels[p.Value]))
            {
                int value;
                if (copies.Key.Skills.TryGetValue(name, out value) && value > 0)
                    sources.Add(copies.Key.Name + " +" + (value * copies.Count()));
            }
        string current = set ? PlannerBuildText.SetCount(name, level) : "Lv." + level;
        int index = totals.Rows.Add(name, current, string.Join("、", sources));
        var cells = totals.Rows[index].Cells;
        string effect = SkillEffects.Describe(name, level);
        cells[0].ToolTipText = cells[1].ToolTipText = effect;
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class PlannerWeaponPicker : TableLayoutPanel
{
    readonly ComboBox weaponType = Choice(), weaponName = Choice();
    readonly ComboBox series = Choice(), group = Choice();
    readonly Label weaponInfo = Caption(), gogWeaponInfo = Caption();
    readonly TableLayoutPanel rolls = Table(5, 1);
    readonly Button configure = ActionButton("设置孔位");
    readonly List<PlanPiece> weaponChoices = new List<PlanPiece>();
    readonly Dictionary<string, PlanPiece> gogDrafts = new Dictionary<string, PlanPiece>();
    bool syncing;

    internal event EventHandler WeaponChanged;
    internal string WeaponType { get { return weaponType.Text; } }
    internal PlanPiece Weapon { get; private set; }
    internal bool IsCustomOrUnspecified { get { return weaponName.SelectedIndex < 2; } }

    internal PlannerWeaponPicker()
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Font = DeskTheme.Body;
        Margin = new Padding(0, 6, 0, 8);
        ColumnCount = 4;
        RowCount = 3;
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(new Label { Text = "使用武器", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0) }, 0, 0);
        weaponType.Name = "goalWeaponType";
        weaponType.AccessibleName = "武器种类";
        weaponName.Name = "goalWeapon";
        weaponName.AccessibleName = "具体武器";
        configure.Name = "planWeaponConfigure";
        WeaponThumbnails.ConfigureWeaponPicker(weaponType);
        WeaponThumbnails.ConfigureTextPicker(weaponName);
        weaponType.FontChanged += delegate { SizeTypeColumn(); };
        SizeTypeColumn();
        Controls.Add(weaponType, 1, 0);
        Controls.Add(weaponName, 2, 0);
        var trailing = Flow();
        trailing.WrapContents = false;
        trailing.Anchor = AnchorStyles.Left; trailing.Dock = DockStyle.None;
        gogWeaponInfo.Anchor = AnchorStyles.Left;
        trailing.Controls.Add(configure);
        trailing.Controls.Add(gogWeaponInfo);
        Controls.Add(trailing, 3, 0);
        Controls.Add(weaponInfo, 1, 1);
        SetColumnSpan(weaponInfo, 3);

        rolls.BackColor = DeskTheme.Tint;
        rolls.Padding = new Padding(8, 2, 8, 2);
        rolls.Margin = new Padding(0, 2, 0, 0);
        rolls.AutoSize = true;
        rolls.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        rolls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rolls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        rolls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rolls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        rolls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rolls.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        AddRoll(0, "系列词条", "planGogSeries", series, PlannerCatalog.Series);
        AddRoll(2, "组合词条", "planGogGroup", group, PlannerCatalog.Groups);
        var note = Caption();
        note.Text = "各计 1 件"; note.Anchor = AnchorStyles.Left;
        note.Margin = new Padding(8, 0, 0, 0);
        rolls.Controls.Add(note, 4, 0);
        Controls.Add(rolls, 0, 2);
        SetColumnSpan(rolls, 4);

        weaponType.SelectedIndexChanged += delegate { if (!syncing) FillWeapons(); };
        weaponName.SelectedIndexChanged += delegate { if (!syncing) SelectWeapon(); };
        configure.Click += delegate { ConfigureSlots(); };
        weaponType.Items.AddRange(BuildFit.Weapons);
        weaponType.SelectedIndex = 0;
    }

    void SizeTypeColumn()
    {
        int label = BuildFit.Weapons.Max(name => TextRenderer.MeasureText(name, weaponType.Font).Width);
        ColumnStyles[1].Width = Math.Max(126, label + weaponType.ItemHeight + SystemInformation.VerticalScrollBarWidth + 20);
    }

    void SetWeapon(PlanPiece piece)
    {
        Weapon = piece;
        string sockets = piece.Slots.Count == 0 ? "无孔" : String.Join(" / ", piece.Slots.Select(s => "武" + s.Level));
        var texts = new List<string> { "孔位  " + sockets };
        if (piece.Skills.Count > 0) texts.Add(String.Join("、", piece.Skills.OrderByDescending(s => s.Value)
            .ThenBy(s => s.Key).Select(s => s.Key + " Lv" + s.Value)));
        bool gog = PlannerCatalog.IsGog(piece);
        SuspendLayout();
        try {
            string info = String.Join("    ·    ", texts);
            configure.Visible = weaponName.SelectedIndex == 1;
            gogWeaponInfo.Visible = rolls.Visible = gog;
            weaponInfo.Visible = !gog;
            if (gog) gogWeaponInfo.Text = info;
            else weaponInfo.Text = weaponName.SelectedIndex == 0 ?
                "当前只计算防具和护石。选择具体武器可计入它的技能和孔位。" : info;
        }
        finally { ResumeLayout(true); }
        if (WeaponChanged != null) WeaponChanged(this, EventArgs.Empty);
    }

    void FillWeapons()
    {
        string type = weaponType.Text;
        syncing = true;
        try {
            weaponName.Items.Clear();
            weaponChoices.Clear();
            var unspecified = PlanRules.Empty(0);
            unspecified.Name = "暂不计入武器";
            weaponChoices.Add(unspecified);
            weaponChoices.Add(new PlanPiece { Part = 0, Key = "custom:" + type, Name = "自定武器孔位", WeaponType = type });
            weaponChoices.AddRange(PlannerCatalog.Weapons.Where(p => p.WeaponType == type).OrderByDescending(PlannerCatalog.IsGog).ThenBy(p => p.Name));
            foreach (var piece in weaponChoices) weaponName.Items.Add((PlannerCatalog.IsGog(piece) ? "巨戟龙 · " : "") + piece.Name);
            weaponName.SelectedIndex = 0;
        }
        finally { syncing = false; }
        SelectWeapon();
    }

    void SelectWeapon()
    {
        if (weaponName.SelectedIndex < 0) return;
        var selected = weaponChoices[weaponName.SelectedIndex];
        if (PlannerCatalog.IsGog(selected)) {
            PlanPiece saved;
            if (gogDrafts.TryGetValue(selected.Key, out saved)) selected = saved;
            syncing = true;
            try {
                foreach (var pick in new[] { series, group })
                    pick.SelectedItem = selected.Sets.Keys.FirstOrDefault(key => pick.Items.Contains(key)) ?? pick.Items[0];
            }
            finally { syncing = false; }
        }
        SetWeapon(selected);
    }

    void AddRoll(int column, string label, string name, ComboBox pick, string[] names)
    {
        pick.Name = name; pick.AccessibleName = "巨戟龙" + label;
        WeaponThumbnails.ConfigureTextPicker(pick);
        pick.Items.Add("请选择（可留空）");
        pick.Items.AddRange(names.OrderBy(s => s).ToArray());
        pick.SelectedIndex = 0;
        SkillEffectTips.BindCombo(pick, i => i > 0 && i < pick.Items.Count ? pick.Items[i] as string : null, i => 0);
        pick.SelectedIndexChanged += delegate { if (!syncing) ApplyRolls(); };
        rolls.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left,
            ForeColor = DeskTheme.Forest, Margin = new Padding(column == 0 ? 0 : 8, 0, 4, 0) }, column, 0);
        rolls.Controls.Add(pick, column + 1, 0);
    }

    void ApplyRolls()
    {
        if (weaponName.SelectedIndex < 0) return;
        var basis = weaponChoices[weaponName.SelectedIndex];
        if (!PlannerCatalog.IsGog(basis)) return;
        if (series.SelectedIndex <= 0 && group.SelectedIndex <= 0) {
            gogDrafts.Remove(basis.Key);
            SetWeapon(basis);
            return;
        }
        var piece = CopyWeapon(basis);
        if (series.SelectedIndex > 0) piece.Sets[series.Text] = 1;
        if (group.SelectedIndex > 0) piece.Sets[group.Text] = 1;
        gogDrafts[basis.Key] = piece;
        SetWeapon(piece);
    }

    static PlanPiece CopyWeapon(PlanPiece basis)
    {
        return new PlanPiece { Part = 0, Name = basis.Name, Key = basis.Key, WeaponType = basis.WeaponType,
            Defense = basis.Defense, Skills = new Dictionary<string, int>(basis.Skills),
            Sets = new Dictionary<string, int>(basis.Sets), Slots = new List<PlanSlot>(basis.Slots) };
    }

    void ConfigureSlots()
    {
        if (weaponName.SelectedIndex != 1) return;
        using (var dialog = new Form { Text = "自定武器孔位", StartPosition = FormStartPosition.CenterParent, Font = DeskTheme.Body, ForeColor = DeskTheme.Ink, BackColor = DeskTheme.Canvas, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, AutoScaleMode = AutoScaleMode.Dpi, ClientSize = new Size(430, 167) }) {
            var table = Table(2, 3);
            table.Padding = new Padding(14);
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var caption = Caption();
            caption.Text = "按游戏里的顺序选择孔位等级，空孔位选“无”。";
            table.Controls.Add(caption, 0, 0);
            table.SetColumnSpan(caption, 2);
            var slots = new List<ComboBox>();
            var slotRow = Flow();
            for (int i = 0; i < 3; i++) {
                var slot = Choice();
                slot.Dock = DockStyle.None;
                slot.Width = 78;
                slot.Items.AddRange(new[] { "无", "Lv 1", "Lv 2", "Lv 3" });
                slot.SelectedIndex = i < Weapon.Slots.Count ? Weapon.Slots[i].Level : 0;
                slots.Add(slot);
                slotRow.Controls.Add(slot);
            }
            table.Controls.Add(new Label { Text = "武器孔", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            table.Controls.Add(slotRow, 1, 1);
            var actions = Flow();
            actions.FlowDirection = FlowDirection.RightToLeft;
            var ok = ActionButton("应用", true);
            var cancel = ActionButton("取消");
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.Add(ok);
            actions.Controls.Add(cancel);
            table.Controls.Add(actions, 0, 2);
            table.SetColumnSpan(actions, 2);
            dialog.Controls.Add(table);
            dialog.AcceptButton = ok;
            dialog.CancelButton = cancel;
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
            var piece = CopyWeapon(weaponChoices[weaponName.SelectedIndex]);
            foreach (var slot in slots) if (slot.SelectedIndex > 0) piece.Slots.Add(new PlanSlot { Weapon = true, Level = slot.SelectedIndex });
            SetWeapon(piece);
        }
    }

    static ComboBox Choice()
    {
        return new DropdownPicker { Anchor = AnchorStyles.Left | AnchorStyles.Right, DropDownStyle = ComboBoxStyle.DropDownList,
            IntegralHeight = false, DropDownHeight = 310, Margin = new Padding(2, 3, 4, 3) };
    }

    static Button ActionButton(string text, bool primary = false)
    {
        var button = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(2, 2, 4, 2) };
        DeskTheme.StyleButton(button, primary);
        return button;
    }

    static Label Caption()
    {
        return new Label { AutoSize = true, Font = DeskTheme.Caption, ForeColor = DeskTheme.Muted, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(2, 3, 0, 1) };
    }

    static TableLayoutPanel Table(int columns, int rows)
    {
        return new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows, Margin = Padding.Empty, Padding = Padding.Empty };
    }

    static FlowLayoutPanel Flow()
    {
        return new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
    }

}

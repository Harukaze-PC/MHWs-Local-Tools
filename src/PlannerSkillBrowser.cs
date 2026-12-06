using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class PlannerSkillBrowser : TableLayoutPanel
{
    const string Ordinary = "普通技能", Series = "套装技能", Group = "组合技能";
    readonly RadioButton ordinary = Section("goalOrdinary", Ordinary), series = Section("goalSeries", Series),
        group = Section("goalGroup", Group);
    readonly ListBox categories = List("goalCategories", "用途分类"), skills = List("goalSkills", "可选技能");
    readonly TextBox filter = new DeskTextBox { Name = "goalFilter", AccessibleName = "搜索技能名称或效果", Dock = DockStyle.Fill };
    readonly Label heading = Header("用途分类"), empty = new Label { Text = "没有匹配的技能", Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter, ForeColor = DeskTheme.Muted, BackColor = DeskTheme.Surface };
    readonly Panel listPanel = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
    readonly string[] options = SkillCatalog.BrowseOrder.Where(n => PlannerCatalog.SkillCaps.ContainsKey(n) ||
        PlannerCatalog.SetThresholds.ContainsKey(n)).ToArray();
    string browsingCategory;
    string weaponType;
    PlanPiece selectedWeapon;
    bool refreshing;

    internal string SelectedSkill { get { return skills.SelectedItem as string; } }
    internal int MinimumBrowseHeight
    {
        get {
            var measured = GetRowHeights();
            int sections = ordinary.PreferredSize.Height + ordinary.Margin.Vertical;
            int query = filter.GetPreferredSize(Size.Empty).Height + filter.Margin.Vertical;
            if (measured.Length >= 2) { sections = Math.Max(sections, measured[0]); query = Math.Max(query, measured[1]); }
            return sections + query + 3 * Math.Max(categories.ItemHeight, skills.ItemHeight) +
                SystemInformation.HorizontalScrollBarHeight + DeskTheme.Pixels(this, 8);
        }
    }
    string CurrentSection { get { return series.Checked ? Series : group.Checked ? Group : Ordinary; } }
    internal event EventHandler SkillChanged, AddRequested;

    internal PlannerSkillBrowser()
    {
        Dock = DockStyle.Fill; ColumnCount = 2; RowCount = 3; Margin = Padding.Empty;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 39));
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 61));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var sections = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, AutoSize = true,
            Margin = new Padding(0, 0, 0, 2), AccessibleName = "技能类型" };
        foreach (var button in new[] { ordinary, series, group }) {
            sections.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            sections.Controls.Add(button);
        }
        Controls.Add(sections, 0, 0); SetColumnSpan(sections, 2);
        var search = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
        search.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        search.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var label = Header("搜名称或效果");
        label.Anchor = AnchorStyles.Left; label.Margin = new Padding(0, 0, 6, 0);
        filter.Margin = new Padding(0, 1, 0, 3);
        search.Controls.Add(label, 0, 0); search.Controls.Add(filter, 1, 0);
        Controls.Add(heading, 0, 1); Controls.Add(search, 1, 1);
        categories.Margin = new Padding(0, 0, 5, 0);
        Controls.Add(categories, 0, 2);
        listPanel.Controls.Add(skills); listPanel.Controls.Add(empty); Controls.Add(listPanel, 1, 2);
        empty.Visible = false;
        skills.FormattingEnabled = true;
        skills.Format += (s, e) => {
            string name = (string)e.ListItem;
            int[] thresholds;
            if (PlannerCatalog.SetThresholds.TryGetValue(name, out thresholds))
                e.Value = name + "  ·  " + String.Join(" / ", thresholds) + " 件";
            else if (filter.Text.Trim().Length != 0) e.Value = name + "  ·  " + SkillCatalog.Category(name);
        };
        foreach (var button in new[] { ordinary, series, group })
            button.CheckedChanged += (s, e) => { if (!refreshing && ((RadioButton)s).Checked) ShowSection(null); };
        categories.SelectedIndexChanged += (s, e) => {
            if (refreshing || categories.SelectedItem == null) return;
            browsingCategory = (string)categories.SelectedItem;
            RefreshSkills(null, true);
        };
        filter.TextChanged += (s, e) => { if (!refreshing) RefreshSkills(null, false); };
        skills.SelectedIndexChanged += (s, e) => { if (!refreshing) OnSkillChanged(); };
        skills.MouseDoubleClick += (s, e) => {
            int i = skills.IndexFromPoint(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0 && skills.GetItemRectangle(i).Contains(e.Location)) RequestAdd();
        };
        skills.KeyDown += (s, e) => {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true; RequestAdd();
        };
        SetWeaponContext(null, null);
        ordinary.Checked = true;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        // Native lists can scroll back to the first row when a shown window gets shorter.
        KeepSelectionVisible(categories);
        KeepSelectionVisible(skills);
    }

    static void KeepSelectionVisible(ListBox list)
    {
        if (list == null || !list.IsHandleCreated || list.SelectedIndex < 0 || list.ClientSize.Height < list.ItemHeight) return;
        int rows = list.ClientSize.Height / list.ItemHeight;
        if (list.SelectedIndex < list.TopIndex) list.TopIndex = list.SelectedIndex;
        else if (list.SelectedIndex >= list.TopIndex + rows) list.TopIndex = list.SelectedIndex - rows + 1;
    }

    internal void BindEffects(Func<int> level)
    {
        SkillEffectTips.BindList(skills, i => (string)skills.Items[i], i => i == skills.SelectedIndex ? level() : 0);
    }

    internal void SelectForEdit(string name)
    {
        var category = SkillCatalog.Category(name);
        refreshing = true;
        try {
            if (category == Series) series.Checked = true;
            else if (category == Group) group.Checked = true;
            else { ordinary.Checked = true; browsingCategory = category; }
        }
        finally { refreshing = false; }
        ShowSection(name);
    }

    internal void SetWeaponContext(string type, PlanPiece weapon)
    {
        weaponType = type;
        selectedWeapon = weapon;
        string selected = SelectedSkill;
        refreshing = true;
        try {
            categories.Items.Clear();
            categories.Items.AddRange(SkillCatalog.Categories.Where(c => c != Series && c != Group &&
                options.Any(n => SkillCatalog.Category(n) == c && PlannerCatalog.SkillAppliesToWeapon(n, type, weapon))).ToArray());
            if (browsingCategory == null || !categories.Items.Contains(browsingCategory))
                browsingCategory = categories.Items.Count > 0 ? (string)categories.Items[0] : null;
        }
        finally { refreshing = false; }
        RefreshSkills(selected, false, true);
    }

    void ShowSection(string name)
    {
        bool showCategories = CurrentSection == Ordinary;
        SuspendLayout();
        categories.Visible = showCategories;
        SetColumn(listPanel, showCategories ? 1 : 0);
        SetColumnSpan(listPanel, showCategories ? 1 : 2);
        RefreshSkills(name, true);
        ResumeLayout(true);
    }

    void RefreshSkills(string select, bool clearFilter, bool preserveLevel = false)
    {
        refreshing = true;
        skills.BeginUpdate();
        try {
            if (clearFilter) filter.Clear();
            string query = filter.Text.Trim();
            string section = CurrentSection;
            categories.SelectedItem = section == Ordinary && query.Length == 0 ? browsingCategory : null;
            var matches = options.Where(name => {
                string category = SkillCatalog.Category(name);
                bool inSection = section == Ordinary ? PlannerCatalog.SkillCaps.ContainsKey(name) &&
                    (query.Length != 0 || category == browsingCategory) : category == section;
                return inSection && PlannerCatalog.SkillAppliesToWeapon(name, weaponType, selectedWeapon) &&
                    SkillEffects.Matches(name, query);
            });
            if (query.Length > 0) matches = matches.OrderBy(name => name.Equals(query, StringComparison.OrdinalIgnoreCase) ? 0 :
                (name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 2));
            string[] names = matches.ToArray();
            skills.Items.Clear();
            skills.Items.AddRange(names);
            skills.SelectedIndex = names.Length == 0 ? -1 : Math.Max(0, Array.IndexOf(names, select));
            heading.Text = section == Ordinary ? "用途分类" : section + "（" + names.Length + "）";
            empty.Visible = names.Length == 0;
        }
        finally { skills.EndUpdate(); refreshing = false; }
        if (!preserveLevel || SelectedSkill != select) OnSkillChanged();
    }

    void RequestAdd() { if (SelectedSkill != null && AddRequested != null) AddRequested(this, EventArgs.Empty); }
    void OnSkillChanged() { if (SkillChanged != null) SkillChanged(this, EventArgs.Empty); }

    static Label Header(string text)
    {
        return new Label { AutoSize = true, Text = text, Font = DeskTheme.Caption, ForeColor = DeskTheme.Forest,
            Margin = new Padding(0, 3, 0, 3), Anchor = AnchorStyles.Left };
    }

    static ListBox List(string name, string title)
    {
        var list = new ListBox { Name = name, AccessibleName = title, Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true,
            BorderStyle = BorderStyle.FixedSingle, BackColor = DeskTheme.Surface, ForeColor = DeskTheme.Ink, Margin = Padding.Empty };
        DeskNativeFont.Bind(list);
        return list;
    }

    static RadioButton Section(string name, string title)
    {
        var button = new RadioButton { Name = name, Text = title, Appearance = Appearance.Button, Dock = DockStyle.Fill,
            AutoSize = true, TextAlign = ContentAlignment.MiddleCenter, FlatStyle = FlatStyle.Flat,
            ForeColor = DeskTheme.Forest, BackColor = DeskTheme.Surface, Margin = new Padding(0, 0, 2, 0) };
        button.FlatAppearance.BorderColor = DeskTheme.Border;
        button.FlatAppearance.CheckedBackColor = DeskTheme.Selected;
        button.CheckedChanged += (s, e) => button.ForeColor = button.Checked ? DeskTheme.SelectionText : DeskTheme.Forest;
        return button;
    }
}

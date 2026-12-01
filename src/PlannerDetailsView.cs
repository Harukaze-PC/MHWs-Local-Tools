using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class PlannerDetailsView : UserControl
{
    static readonly string[] Parts = { "武器", "头部", "胸部", "腕部", "腰部", "腿部", "护石" };
    readonly TableLayoutPanel content = new TableLayoutPanel();
    readonly Label empty = new Label(), achievement = new Label(), stats = new Label();
    readonly DeskTabs tabs = new DeskTabs();
    readonly DataGridView equipment = Grid("detailEquipment"), goals = Grid("detailGoals"), skills = Grid("detailSkills");
    readonly bool[] populated = new bool[3];
    PlanResult build;
    PlanRequest request;
    Dictionary<int, PlanJewel> jewels;
    const TextFormatFlags ChipText = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    sealed class SocketToken
    {
        internal PlanSlot Slot;
        internal string Level, Name;
        internal int Width, BadgeWidth;
        internal Point Location;
        internal bool Empty;
        internal string Text { get { return Level + " " + Name; } }
    }

    internal PlannerDetailsView()
    {
        Name = "plannerDetails"; AccessibleName = "配装明细"; Dock = DockStyle.Fill;
        Font = DeskTheme.Body; ForeColor = DeskTheme.Ink; BackColor = DeskTheme.Surface;
        content.Dock = DockStyle.Fill; content.ColumnCount = 1; content.RowCount = 2; content.Margin = Padding.Empty;
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize)); content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(content);

        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1,
            Padding = new Padding(8, 5, 8, 5), Margin = new Padding(0, 0, 0, 4) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        achievement.Name = "detailAchievement"; achievement.AutoSize = true; achievement.Dock = DockStyle.Fill;
        achievement.TextAlign = ContentAlignment.MiddleLeft; achievement.Font = DeskTheme.Heading; achievement.Margin = Padding.Empty;
        stats.Name = "detailStats"; stats.Anchor = AnchorStyles.Right; stats.AutoSize = true;
        stats.ForeColor = DeskTheme.Muted; stats.Font = DeskTheme.Caption; stats.Margin = new Padding(8, 0, 0, 0);
        header.Controls.Add(achievement, 0, 0); header.Controls.Add(stats, 1, 0); content.Controls.Add(header, 0, 0);

        tabs.Name = "detailTabs"; tabs.AccessibleName = "明细分类"; tabs.Dock = DockStyle.Fill;
        tabs.Margin = Padding.Empty; tabs.Padding = new Point(10, 3);
        AddPage("装备与装珠", equipment); AddPage("目标技能", goals); AddPage("技能与套装", skills);
        content.Controls.Add(tabs, 0, 1);
        Column(equipment, "部位", 15); Column(equipment, "装备", 39); Column(equipment, "孔位与装饰珠", 46);
        equipment.Columns[0].MinimumWidth = TextRenderer.MeasureText("部位", equipment.Font).Width + equipment.Font.Height + 8;
        equipment.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        Column(goals, "目标技能", 38); Column(goals, "要求", 15); Column(goals, "当前 / 目标", 25); Column(goals, "进度", 22);
        Column(skills, "技能 / 套装", 33); Column(skills, "当前", 28); Column(skills, "来源", 39);
        equipment.Columns[0].DefaultCellStyle.ForeColor = DeskTheme.Forest;
        equipment.ColumnWidthChanged += (s, e) => {
            if (e.Column.Index == 2)
                foreach (DataGridViewRow row in equipment.Rows) LayoutSockets(row.Cells[2]);
        };
        equipment.CellPainting += PaintSockets;
        tabs.SelectedIndexChanged += delegate { PopulatePage(); };

        empty.Name = "detailEmpty"; empty.Text = "选择候选方案后，可查看装备和装珠。";
        empty.Font = DeskTheme.Caption; empty.TextAlign = ContentAlignment.MiddleCenter;
        empty.BackColor = DeskTheme.Canvas; empty.ForeColor = DeskTheme.Muted; empty.Dock = DockStyle.Fill;
        Controls.Add(empty); content.Visible = false;
    }

    static DataGridView Grid(string name)
    {
        var grid = new DataGridView { Name = name, Dock = DockStyle.Fill, Margin = Padding.Empty, ReadOnly = true,
            RowHeadersVisible = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, Font = DeskTheme.Caption };
        DeskTheme.StyleGrid(grid);
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True; grid.DefaultCellStyle.Padding = new Padding(4, 3, 4, 3);
        grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        SkillEffectTips.BindGrid(grid);
        return grid;
    }

    static void Column(DataGridView grid, string name, int weight)
    {
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = name, FillWeight = weight,
            SortMode = DataGridViewColumnSortMode.NotSortable });
    }

    void AddPage(string title, DataGridView grid)
    {
        var page = new TabPage(title) { BackColor = DeskTheme.Surface, Padding = Padding.Empty };
        grid.AccessibleName = title; page.Controls.Add(grid); tabs.TabPages.Add(page);
    }

    internal void ShowBuild(PlanResult result, PlanRequest plan)
    {
        build = result; request = plan;
        Array.Clear(populated, 0, populated.Length);
        equipment.Rows.Clear(); goals.Rows.Clear(); skills.Rows.Clear();
        empty.Visible = result == null; content.Visible = result != null;
        if (result == null) { achievement.Text = stats.Text = ""; return; }
        jewels = plan.Jewels.ToDictionary(j => j.Id);
        var missing = plan.Goals.Where(g => PlanRules.Actual(result, g) < g.Level).OrderByDescending(g => g.Required).ToList();
        var first = missing.FirstOrDefault();
        achievement.Text = first == null ? (plan.Goals.Count == 0 ? "当前配装" : "全部目标达成") :
            (first.Required ? "必需" : "偏好") + " · " + first.Name + " 差 " + (first.Level - PlanRules.Actual(result, first)) + (first.IsSet ? " 件" : " 级") +
            (missing.Count > 1 ? "（共 " + missing.Count + " 项待补）" : "");
        achievement.ForeColor = first == null ? DeskTheme.Forest : DeskTheme.Gold;
        achievement.Parent.BackColor = first == null ? DeskTheme.Tint : DeskTheme.GoldTint;
        int free = result.Pieces.Where(p => p != null).Sum(p => p.Slots.Count) - result.Mounted.Count;
        stats.Text = "防御 " + result.Defense + "　·　空孔 " + free;
        PopulatePage();
    }

    void PopulatePage()
    {
        int page = tabs.SelectedIndex;
        if (build == null || page < 0 || populated[page]) return;
        populated[page] = true;
        if (page == 0) FillEquipment();
        else if (page == 1) FillGoals();
        else FillSkills();
    }

    void FillEquipment()
    {
        for (int part = 0; part < build.Pieces.Length; part++)
        {
            var piece = build.Pieces[part];
            var state = new List<string>();
            if (piece != null && request.Locked[part] != null && request.Locked[part].Key == piece.Key) state.Add("已锁定");
            if (PlannerCatalog.IsTranscended(piece)) state.Add("极限强化满级");
            string name = piece == null ? "空" : piece.Name;
            if (part == 0 && piece != null && !String.IsNullOrEmpty(piece.WeaponType)) name += "（" + piece.WeaponType + "）";
            if (state.Count > 0) name += "　" + String.Join(" · ", state);
            var sockets = new List<SocketToken>();
            var jewelTips = new List<string>();
            if (piece != null)
                for (int i = 0; i < piece.Slots.Count; i++)
                {
                    var slot = piece.Slots[i];
                    int id; PlanJewel jewel = null;
                    if (build.Mounted.TryGetValue(part * 10 + i, out id)) jewels.TryGetValue(id, out jewel);
                    sockets.Add(new SocketToken { Slot = slot, Level = (slot.Weapon ? "武" : "防") + slot.Level,
                        Name = jewel == null ? "空" : jewel.Name, Empty = jewel == null });
                    if (jewel != null) jewelTips.Add(jewel.Name + Environment.NewLine + Effects(jewel.Skills));
                }
            var row = equipment.Rows[equipment.Rows.Add(Parts[part], name, "无孔")];
            if (sockets.Count == 0) row.Cells[2].Style.ForeColor = DeskTheme.Muted;
            else { row.Cells[2].Tag = sockets; LayoutSockets(row.Cells[2]); }
            if (piece != null) row.Cells[1].ToolTipText = Effects(piece.Skills.Concat(piece.Sets));
            row.Cells[2].ToolTipText = String.Join(Environment.NewLine + Environment.NewLine, jewelTips.Distinct());
        }
        equipment.ClearSelection();
    }

    void LayoutSockets(DataGridViewCell cell)
    {
        var tokens = cell.Tag as List<SocketToken>;
        if (tokens == null) return;
        Font font = equipment.Font;
        int available = cell.OwningColumn.Width - equipment.DefaultCellStyle.Padding.Horizontal - 5;
        int x = 0, y = 0;
        var lines = new List<string>();
        foreach (var token in tokens)
        {
            token.BadgeWidth = TextRenderer.MeasureText(token.Level, font, Size.Empty, ChipText).Width + 6;
            token.Width = token.BadgeWidth + 3 + TextRenderer.MeasureText(token.Name, font, Size.Empty, ChipText).Width;
            if (x > 0 && x + token.Width > available) { x = 0; y += font.Height; }
            if (x == 0) lines.Add(token.Text);
            else lines[lines.Count - 1] += "　" + token.Text;
            token.Location = new Point(x, y);
            x += token.Width + 8;
        }
        string text = String.Join(Environment.NewLine, lines);
        if (!String.Equals(cell.Value as string, text, StringComparison.Ordinal)) cell.Value = text;
    }

    void PaintSockets(object sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 2) return;
        var tokens = equipment.Rows[e.RowIndex].Cells[2].Tag as List<SocketToken>;
        if (tokens == null) return;
        var bounds = e.CellBounds;
        var padding = e.CellStyle.Padding;
        if (tokens.Any(t => t.Width + padding.Horizontal + 5 > bounds.Width)) return;
        e.Paint(e.ClipBounds, e.PaintParts & ~DataGridViewPaintParts.ContentForeground);
        int height = e.CellStyle.Font.Height;
        int top = bounds.Y + (bounds.Height - (tokens[tokens.Count - 1].Location.Y + height)) / 2;
        var labelStyle = ChipText | TextFormatFlags.VerticalCenter;
        bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
        foreach (var token in tokens)
        {
            int x = bounds.Left + padding.Left + 1 + token.Location.X;
            int y = top + token.Location.Y;
            var badge = new Rectangle(x, y + 1, token.BadgeWidth, height - 1);
            Color fill = token.Slot.Weapon ? DeskTheme.GoldTint : DeskTheme.Tint;
            Color ink = token.Slot.Weapon ? DeskTheme.Gold : DeskTheme.Forest;
            using (var brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, badge);
            TextRenderer.DrawText(e.Graphics, token.Level, e.CellStyle.Font, badge, ink, labelStyle | TextFormatFlags.HorizontalCenter);
            var name = new Rectangle(x + token.BadgeWidth + 3, y, token.Width - token.BadgeWidth - 2, height);
            Color color = selected ? e.CellStyle.SelectionForeColor : token.Empty ? DeskTheme.Muted : DeskTheme.Ink;
            TextRenderer.DrawText(e.Graphics, token.Name, e.CellStyle.Font, name, color, labelStyle);
        }
        e.Handled = true;
    }

    static string Effects(IEnumerable<KeyValuePair<string, int>> entries)
    {
        return String.Join(Environment.NewLine, entries.Select(p => SkillEffects.AtLevel(p.Key, p.Value)).Where(s => s.Length > 0));
    }

    void FillGoals()
    {
        foreach (var goal in request.Goals.OrderBy(g => PlanRules.Actual(build, g) >= g.Level).ThenByDescending(g => g.Required))
        {
            int actual = PlanRules.Actual(build, goal), gap = goal.Level - actual;
            string unit = goal.IsSet ? " 件" : " 级";
            var row = goals.Rows[goals.Rows.Add(goal.Name, goal.Required ? "必需" : "偏好", actual + " / " + goal.Level + unit,
                gap > 0 ? "差 " + gap + unit : "已达成")];
            row.Cells[3].Style.ForeColor = gap > 0 ? DeskTheme.Gold : DeskTheme.Forest;
            row.Cells[3].Style.BackColor = gap > 0 ? DeskTheme.GoldTint : DeskTheme.Tint;
            string effect = SkillEffects.Describe(goal.Name, actual);
            foreach (DataGridViewCell cell in row.Cells) cell.ToolTipText = effect;
        }
        goals.ClearSelection();
    }

    void FillSkills()
    {
        foreach (var skill in build.Skills.OrderByDescending(p => p.Value).ThenBy(p => p.Key))
            AddSkill(skill, false);
        foreach (var set in build.Sets.OrderByDescending(p => p.Value).ThenBy(p => p.Key))
            AddSkill(set, true);
        skills.ClearSelection();
    }

    void AddSkill(KeyValuePair<string, int> skill, bool set)
    {
        var sources = new List<string>();
        for (int part = 0; part < build.Pieces.Length; part++)
        {
            int value;
            var piece = build.Pieces[part];
            if (piece != null && (set ? piece.Sets : piece.Skills).TryGetValue(skill.Key, out value))
                sources.Add(Parts[part] + " +" + value);
        }
        if (!set)
            foreach (var copies in build.Mounted.Values.GroupBy(id => id))
            {
                PlanJewel jewel; int value;
                if (jewels.TryGetValue(copies.Key, out jewel) && jewel.Skills.TryGetValue(skill.Key, out value))
                    sources.Add(jewel.Name + " +" + value * copies.Count());
            }
        var row = skills.Rows[skills.Rows.Add(skill.Key, set ? PlannerBuildText.SetCount(skill.Key, skill.Value) : "Lv " + skill.Value,
            String.Join("、", sources))];
        string effect = SkillEffects.Describe(skill.Key, skill.Value);
        foreach (DataGridViewCell cell in row.Cells) cell.ToolTipText = effect;
    }
}

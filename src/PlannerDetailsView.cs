using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class PlannerDetailsView : UserControl
{
    static readonly string[] Parts = { "武器", "头部", "胸部", "腕部", "腰部", "腿部", "护石" };
    readonly TableLayoutPanel content = new TableLayoutPanel();
    readonly Panel viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
    readonly TableLayoutPanel frame = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
    readonly Label empty = new Label(), achievement = new Label(), stats = new Label(), requiredProgress = new Label();
    readonly Label matchCount = new Label(), matchTitle = new Label(), footer = new Label();
    readonly RowStyle candidatesRow = new RowStyle(SizeType.Absolute, 0);
    DataGridView candidates;
    readonly DeskTabs tabs = new DeskTabs();
    readonly DataGridView equipment = Grid("detailEquipment"), goals = Grid("detailGoals"), skills = Grid("detailSkills");
    readonly bool[] populated = new bool[3];
    int equipmentLineHeight;
    PlanResult build;
    PlanRequest request;
    Dictionary<int, PlanJewel> jewels;
    const TextFormatFlags ChipText = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    sealed class SocketToken
    {
        internal PlanSlot Slot;
        internal string Level, Name;
        internal int Width, BadgeWidth, LineHeight;
        internal Point Location;
        internal bool Empty;
        internal string Text { get { return Level + " " + Name; } }
    }

    internal PlannerDetailsView()
    {
        Name = "plannerDetails"; AccessibleName = "配装明细"; Dock = DockStyle.Fill;
        ForeColor = DeskTheme.Ink; BackColor = DeskTheme.Surface;
        content.Dock = DockStyle.Fill; content.ColumnCount = 1; content.RowCount = 2; content.Margin = Padding.Empty;
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize)); content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        frame.RowStyles.Add(new RowStyle(SizeType.AutoSize)); frame.RowStyles.Add(candidatesRow);
        frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); viewport.Controls.Add(frame); Controls.Add(viewport);
        var metrics = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Top, AutoSize = true,
            BackColor = DeskTheme.Tint, Margin = new Padding(0, 0, 0, 5), Padding = new Padding(4, 2, 3, 2) };
        AddMetric(metrics, 0, matchTitle, "满足必需目标的候选", matchCount, "detailMatchCount");
        AddMetric(metrics, 1, new Label(), "本套已达成的必需目标", requiredProgress, "detailRequired");
        AddMetric(metrics, 2, new Label(), "当前防御", stats, "detailStats");
        metrics.CellPaint += (s, e) => {
            if (e.Column < 1) return;
            using (var line = new Pen(DeskTheme.Border))
                e.Graphics.DrawLine(line, e.CellBounds.Left, e.CellBounds.Top + 6, e.CellBounds.Left, e.CellBounds.Bottom - 6);
        };
        frame.Controls.Add(metrics, 0, 0);
        var detailArea = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        frame.Controls.Add(detailArea, 0, 2); detailArea.Controls.Add(content);

        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1,
            Padding = new Padding(5, 2, 5, 2), Margin = new Padding(0, 0, 0, 3) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        achievement.Name = "detailAchievement"; achievement.AutoSize = true; achievement.Dock = DockStyle.Fill;
        achievement.TextAlign = ContentAlignment.MiddleLeft; achievement.Font = DeskTheme.Caption; achievement.Margin = Padding.Empty;
        header.Controls.Add(achievement, 0, 0); content.Controls.Add(header, 0, 0);

        tabs.Name = "detailTabs"; tabs.AccessibleName = "明细分类"; tabs.Dock = DockStyle.Fill;
        tabs.Margin = Padding.Empty; tabs.Padding = new Point(10, 3);
        AddPage("装备明细", equipment); AddPage("目标达成", goals); AddPage("技能与套装", skills);
        content.Controls.Add(tabs, 0, 1);
        content.RowCount = 3; content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.Name = "detailInventory"; footer.AutoSize = true; footer.Font = DeskTheme.Caption;
        footer.ForeColor = DeskTheme.Muted; footer.Margin = new Padding(4, 5, 0, 0); content.Controls.Add(footer, 0, 2);
        Column(equipment, "部位", 10); Column(equipment, "装备", 35); Column(equipment, "孔位与装饰珠", 36);
        Column(equipment, "目标贡献", 29); equipment.Columns[3].DisplayIndex = 2;
        equipment.Columns[0].HeaderCell.Style.WrapMode = DataGridViewTriState.False;
        equipment.Columns[0].DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        equipment.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        Column(goals, "目标技能", 38); Column(goals, "要求", 15); Column(goals, "当前 / 目标", 25); Column(goals, "进度", 22);
        Column(skills, "技能 / 套装", 33); Column(skills, "当前", 28); Column(skills, "来源", 39);
        equipment.Columns[0].DefaultCellStyle.ForeColor = DeskTheme.Forest;
        equipment.ColumnWidthChanged += (s, e) => { if (e.Column.Index == 2) RefitSockets(); };
        equipment.HandleCreated += delegate { FitEquipmentTypography(); };
        equipment.FontChanged += delegate { FitEquipmentTypography(); };
        equipment.DpiChangedAfterParent += delegate { FitEquipmentTypography(); };
        equipment.CellPainting += PaintSockets;
        equipment.SizeChanged += delegate { FitEquipmentRows(); };
        tabs.SelectedIndexChanged += delegate { PopulatePage(); };

        empty.Name = "detailEmpty"; empty.Text = "选择候选方案后，可查看装备和装珠。";
        empty.Font = DeskTheme.Caption; empty.TextAlign = ContentAlignment.MiddleCenter;
        empty.BackColor = DeskTheme.Surface; empty.ForeColor = DeskTheme.Muted; empty.Dock = DockStyle.Fill;
        detailArea.Controls.Add(empty); content.Visible = false;
        viewport.ClientSizeChanged += delegate { FitViewport(); };
        DpiChangedAfterParent += delegate { FitViewport(); };
    }

    static void AddMetric(TableLayoutPanel bar, int column, Label label, string title, Label value, string name)
    {
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        var box = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty,
            Padding = new Padding(8, 3, 0, 2) };
        box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        label.Text = title; label.Font = DeskTheme.Caption; label.ForeColor = DeskTheme.Muted; label.Margin = Padding.Empty; label.AutoSize = true;
        value.Name = name; value.AccessibleName = title; value.Font = DeskTheme.Stat;
        value.ForeColor = DeskTheme.Forest; value.AutoSize = true; value.Text = "—"; value.Margin = Padding.Empty;
        box.Controls.Add(label, 0, 0); box.Controls.Add(value, 0, 1); bar.Controls.Add(box, column, 0);
    }

    internal void AttachCandidateGrid(DataGridView grid)
    {
        candidates = grid;
        frame.Controls.Add(grid, 0, 1);
    }

    internal void SetCandidates(int? matches, int count, bool hasRequired)
    {
        matchTitle.Text = hasRequired || !matches.HasValue ? "满足必需目标的候选" : "满足全部偏好的候选";
        matchCount.AccessibleName = matchTitle.Text;
        matchCount.Text = matches.HasValue ? matches.Value + " 套" : "—";
        if (candidates != null) {
            candidates.Visible = count > 1;
        }
        FitViewport();
    }

    void FitViewport()
    {
        if (Disposing || IsDisposed || viewport.ClientSize.Width < 1) return;
        int width = Math.Max(1, viewport.ClientSize.Width - SystemInformation.VerticalScrollBarWidth);
        int header = frame.GetControlFromPosition(0, 0).GetPreferredSize(new Size(width, 0)).Height;
        int candidateHeight = 0;
        if (candidates != null && candidates.Rows.Count > 1)
            candidateHeight = candidates.ColumnHeadersHeight + candidates.Rows[0].Height * 2 + candidates.Margin.Vertical + 2;
        if (candidatesRow.Height != candidateHeight) candidatesRow.Height = candidateHeight;
        int detailHeight = build == null ? Font.Height * 3 :
            achievement.Parent.GetPreferredSize(new Size(width, 0)).Height + tabs.ItemSize.Height +
            equipment.ColumnHeadersHeight + EquipmentLineHeight * 3 +
            footer.GetPreferredSize(new Size(width, 0)).Height + DeskTheme.Pixels(this, 24);
        int height = Math.Max(viewport.ClientSize.Height, header + candidateHeight + detailHeight + DeskTheme.Pixels(this, 8));
        if (frame.Height != height) frame.Height = height;
    }

    internal void SetEmptyMessage(string message) { empty.Text = message; }

    static DataGridView Grid(string name)
    {
        var grid = new DataGridView { Name = name, Dock = DockStyle.Fill, Margin = Padding.Empty, ReadOnly = true,
            RowHeadersVisible = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells };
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

    internal void ShowBuild(PlanResult result, PlanRequest plan, int selected = 0, int count = 0)
    {
        build = result; request = plan;
        Array.Clear(populated, 0, populated.Length);
        equipment.Rows.Clear(); goals.Rows.Clear(); skills.Rows.Clear();
        empty.Visible = result == null; content.Visible = result != null;
        if (result == null) {
            achievement.Text = footer.Text = "";
            stats.Text = requiredProgress.Text = "—";
            FitViewport();
            return;
        }
        jewels = plan.Jewels.ToDictionary(j => j.Id);
        var missing = plan.Goals.Where(g => PlanRules.Actual(result, g) < g.Level).OrderByDescending(g => g.Required).ToList();
        var first = missing.FirstOrDefault();
        achievement.Text = first == null ? (plan.Goals.Count == 0 ? "当前配装" : "全部目标达成") :
            (first.Required ? "必需" : "偏好") + " · " + first.Name + " 差 " + (first.Level - PlanRules.Actual(result, first)) + (first.IsSet ? " 件" : " 级") +
            (missing.Count > 1 ? "（共 " + missing.Count + " 项待补）" : "");
        if (selected > 0) achievement.Text = "方案 " + selected + " / " + count + "   ·   " + achievement.Text;
        achievement.ForeColor = first == null ? DeskTheme.Forest : DeskTheme.Gold;
        achievement.Parent.BackColor = first == null ? DeskTheme.Surface : DeskTheme.GoldTint;
        var required = plan.Goals.Where(g => g.Required).ToList();
        requiredProgress.Text = required.Count == 0 ? "—" : (required.Count - missing.Count(g => g.Required)) + " / " + required.Count;
        stats.Text = result.Defense.ToString();
        int free = result.Pieces.Where(p => p != null).Sum(p => p.Slots.Count) - result.Mounted.Count;
        var charm = result.Pieces[6];
        footer.Text = "护石　" + (charm == null || charm.Key == "empty:6" ? "无" : charm.Name) +
            "　·　装饰珠　" + (result.Mounted.Count == 0 ? "无" : result.Mounted.Count + " 颗") + "　·　空孔 " + free;
        PopulatePage();
        FitViewport();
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
            if (state.Contains("已锁定")) name += "　〔锁〕";
            var sockets = new List<SocketToken>();
            var jewelTips = new List<string>();
            var mounted = new List<PlanJewel>();
            if (piece != null)
                for (int i = 0; i < piece.Slots.Count; i++)
                {
                    var slot = piece.Slots[i];
                    int id; PlanJewel jewel = null;
                    if (build.Mounted.TryGetValue(part * 10 + i, out id)) jewels.TryGetValue(id, out jewel);
                    sockets.Add(new SocketToken { Slot = slot, Level = (slot.Weapon ? "武" : "防") + slot.Level,
                        Name = jewel == null ? "空" : jewel.Name, Empty = jewel == null });
                    if (jewel != null) {
                        jewelTips.Add(jewel.Name + Environment.NewLine + Effects(jewel.Skills));
                        mounted.Add(jewel);
                    }
                }
            var contributions = new List<string>();
            if (piece != null)
                foreach (var goal in request.Goals) {
                    int amount;
                    (goal.IsSet ? piece.Sets : piece.Skills).TryGetValue(goal.Name, out amount);
                    if (!goal.IsSet)
                        foreach (var jewel in mounted) {
                            int level;
                            if (jewel.Skills.TryGetValue(goal.Name, out level)) amount += level;
                        }
                    if (amount > 0) contributions.Add(goal.Name + (goal.IsSet ? " " + amount + " 件" : " Lv" + amount));
                }
            var row = equipment.Rows[equipment.Rows.Add(Parts[part], name, "无孔",
                contributions.Count == 0 ? "—" : String.Join("、", contributions))];
            if (sockets.Count == 0) row.Cells[2].Style.ForeColor = DeskTheme.Muted;
            else { row.Cells[2].Tag = sockets; LayoutSockets(row.Cells[2]); }
            if (piece != null) row.Cells[1].ToolTipText = String.Join(Environment.NewLine,
                state.Concat(new[] { Effects(piece.Skills.Concat(piece.Sets)) }).Where(s => s.Length > 0));
            row.Cells[2].ToolTipText = String.Join(Environment.NewLine + Environment.NewLine, jewelTips.Distinct());
        }
        equipment.CurrentCell = null;
        foreach (int part in new[] { 0, 6 })
            if (build.Pieces[part] == null || build.Pieces[part].Key == "empty:" + part)
                equipment.Rows[part].Visible = false;
        FitEquipmentRows();
        equipment.ClearSelection();
    }

    int EquipmentLineHeight { get { return equipmentLineHeight > 0 ? equipmentLineHeight : equipment.Font.Height; } }

    void FitEquipmentTypography()
    {
        if (!equipment.IsHandleCreated || equipment.Disposing) return;
        using (var graphics = equipment.CreateGraphics()) {
            var part = equipment.Columns[0];
            var size = TextRenderer.MeasureText(graphics, part.HeaderText, equipment.Font, Size.Empty, ChipText);
            equipmentLineHeight = size.Height;
            int padding = Math.Max(part.HeaderCell.InheritedStyle.Padding.Horizontal, equipment.DefaultCellStyle.Padding.Horizontal);
            part.MinimumWidth = size.Width + padding + DeskTheme.Pixels(equipment, 24);
        }
        RefitSockets();
    }

    void FitEquipmentRows()
    {
        int count = equipment.Rows.GetRowCount(DataGridViewElementStates.Visible);
        if (count == 0) return;
        int available = (equipment.ClientSize.Height - equipment.ColumnHeadersHeight - 2) / count;
        int margin = DeskTheme.Pixels(equipment, 5);
        int height = Math.Max(EquipmentLineHeight + margin, Math.Min(available, (EquipmentLineHeight + margin) * 2));
        foreach (DataGridViewRow row in equipment.Rows) {
            var tokens = row.Cells[2].Tag as List<SocketToken>;
            int minimum = height;
            if (tokens != null && tokens.Count > 0) {
                var last = tokens[tokens.Count - 1];
                minimum = Math.Max(minimum, last.Location.Y + last.LineHeight + equipment.DefaultCellStyle.Padding.Vertical + 2);
            }
            if (row.MinimumHeight != minimum) row.MinimumHeight = minimum;
        }
    }

    void RefitSockets()
    {
        if (!equipment.IsHandleCreated || equipment.Disposing) return;
        foreach (DataGridViewRow row in equipment.Rows) LayoutSockets(row.Cells[2]);
        FitEquipmentRows();
    }

    void LayoutSockets(DataGridViewCell cell)
    {
        var tokens = cell.Tag as List<SocketToken>;
        if (tokens == null) return;
        if (!equipment.IsHandleCreated) {
            cell.Value = String.Join("　", tokens.Select(t => t.Text));
            return;
        }
        Font font = equipment.Font;
        int available = cell.OwningColumn.Width - equipment.DefaultCellStyle.Padding.Horizontal - 5;
        int x = 0, y = 0;
        var lines = new List<string>();
        using (var graphics = equipment.CreateGraphics()) {
            foreach (var token in tokens) {
                var level = TextRenderer.MeasureText(graphics, token.Level, font, Size.Empty, ChipText);
                token.LineHeight = level.Height + DeskTheme.Pixels(equipment, 2);
                token.BadgeWidth = level.Width + DeskTheme.Pixels(equipment, 6);
                token.Width = token.Empty ? token.BadgeWidth : token.BadgeWidth + DeskTheme.Pixels(equipment, 3) +
                    TextRenderer.MeasureText(graphics, token.Name, font, Size.Empty, ChipText).Width;
                if (x > 0 && x + token.Width > available) { x = 0; y += token.LineHeight; }
                if (x == 0) lines.Add(token.Text);
                else lines[lines.Count - 1] += "　" + token.Text;
                token.Location = new Point(x, y);
                x += token.Width + DeskTheme.Pixels(equipment, 5);
            }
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
        int height = tokens[0].LineHeight;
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
            if (token.Empty) continue;
            int gap = DeskTheme.Pixels(equipment, 3);
            var name = new Rectangle(x + token.BadgeWidth + gap, y, token.Width - token.BadgeWidth - gap + 1, height);
            Color color = selected ? e.CellStyle.SelectionForeColor : DeskTheme.Ink;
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

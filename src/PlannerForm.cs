using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal sealed class PlannerForm : AppForm
{
    const string StartHint = "选择目标技能和等级后，点击“搜索配装”。";
    readonly PlanRequest plan;
    readonly PlannerWeaponPicker weaponPicker = new PlannerWeaponPicker();
    readonly CheckBox transcendArmor = new CheckBox { Name = "autoTranscendArmor", Text = "使用极限强化防具", Checked = true,
        Anchor = AnchorStyles.Right, Margin = new Padding(8, 0, 0, 0) };
    readonly List<PlanResult> results = new List<PlanResult>();
    readonly List<PlanGoal> inactiveWeaponGoals = new List<PlanGoal>();
    readonly ComboBox goalLevel = Choice();
    readonly PlannerSkillBrowser skillBrowser = new PlannerSkillBrowser();
    readonly Label effectPreview = new Label { Name = "goalEffect", Dock = DockStyle.Fill, AutoEllipsis = true,
        TextAlign = ContentAlignment.MiddleLeft, ForeColor = DeskTheme.Forest, BackColor = DeskTheme.Tint,
        Font = DeskTheme.Caption, Margin = new Padding(0, 4, 0, 2), Padding = new Padding(6, 0, 6, 0) };
    readonly CheckBox required = new CheckBox { Text = "必需", AutoSize = true, Checked = true, Anchor = AnchorStyles.Left };
    readonly DataGridView goalsGrid = Grid(), resultsGrid = Grid();
    readonly PlannerDetailsView details = new PlannerDetailsView { Name = "plannerDetails", Dock = DockStyle.Fill };
    readonly Label resultCount = Caption(), detailHeading = Heading("配装明细");
    readonly Label status = Caption();
    readonly Button add = ActionButton("添加 / 更新"), remove = ActionButton("移除目标");
    readonly Button search = ActionButton("搜索配装", true), stop = ActionButton("取消");
    readonly Button lockGear = ActionButton("锁定装备"), extras = ActionButton("可追加技能"), copy = ActionButton("复制配装");
    readonly Panel inputs = new Panel { Dock = DockStyle.Fill, BackColor = DeskTheme.Surface };
    readonly ToolTip hints = new ToolTip();
    PlanResult current;
    readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 80 };
    SearchJob worker;
    bool syncing, closing;
    string idleMessage = StartHint;

    sealed class SearchJob
    {
        internal volatile bool Cancelled, Done;
        internal List<PlanResult> Results;
        internal Exception Error;

        internal void Run(object state)
        {
            try { Results = PlannerSearch.Run((PlanRequest)state, () => Cancelled); }
            catch (OperationCanceledException) { Cancelled = true; }
            catch (Exception e) { Error = e; }
            finally { Done = true; }
        }
    }

    internal PlannerForm(List<Charm> charms, List<DecorationRow> decorations)
    {
        plan = PlanRules.MakeRequest(charms, decorations, transcendArmor.Checked);
        Text = "按技能配装";
        Font = DeskTheme.Body;
        ForeColor = DeskTheme.Ink;
        BackColor = DeskTheme.Canvas;
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1100, 680);
        MinimumSize = new Size(880, 565);

        var shell = Table(1, 4);
        shell.Padding = new Padding(14, 10, 14, 10);
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(shell);

        var title = new Label { Text = "按技能配装", AutoSize = true, Font = DeskTheme.Title, ForeColor = DeskTheme.Forest, Margin = new Padding(0, 0, 14, 2) };
        var head = Table(2, 1);
        head.AutoSize = true;
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        head.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var identity = Flow();
        identity.Controls.Add(title);
        int charmCount = plan.Candidates[6].Count - 1;
        identity.Controls.Add(new Label { Text = "护石 " + charmCount + " 个  ·  装饰珠 " + plan.Jewels.Count(j => j.Count > 0) + " 种  ·  防具取自装备图鉴", Font = DeskTheme.Caption, ForeColor = DeskTheme.Muted, AutoSize = true, Anchor = AnchorStyles.Left });
        head.Controls.Add(identity, 0, 0);
        DeskTheme.StyleOption(transcendArmor);
        head.Controls.Add(transcendArmor, 1, 0);
        shell.Controls.Add(head, 0, 0);

        shell.Controls.Add(weaponPicker, 0, 1);

        var body = Table(2, 1);
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.Controls.Add(body, 0, 2);
        inputs.Margin = new Padding(0, 0, 8, 0);
        body.Controls.Add(inputs, 0, 0);
        MakeGoalPanel();
        MakeResultsPanel(body);

        status.Dock = DockStyle.Fill;
        status.AutoEllipsis = true;
        status.AutoSize = false;
        status.Height = Font.Height + 10;
        status.Margin = new Padding(0, 8, 0, 0);
        shell.Controls.Add(status, 0, 3);

        hints.SetToolTip(required, "优先满足必需目标，再尽量补足其余目标。");
        hints.SetToolTip(extras, "目标全部达成后，可查看空孔能加的技能，也可选择技能并试算换装后能达到的等级。");
        lockGear.Name = "autoGearLocks";
        hints.SetToolTip(lockGear, "指定搜索中必须使用的防具和护石。");
        hints.SetToolTip(transcendArmor, "上位防具使用极限强化并升满后的孔位和防御。取消勾选可按生产状态搜索。");
        skillBrowser.BindEffects(() => GoalLevelAt(goalLevel.SelectedIndex));
        SkillEffectTips.BindCombo(goalLevel, i => skillBrowser.SelectedSkill, GoalLevelAt);
        SkillEffectTips.BindLabel(effectPreview, () => skillBrowser.SelectedSkill, () => GoalLevelAt(goalLevel.SelectedIndex));
        SkillEffectTips.BindGrid(goalsGrid);
        weaponPicker.WeaponChanged += delegate { SetWeapon(weaponPicker.Weapon); };
        transcendArmor.CheckedChanged += delegate {
            PlanRules.SetArmorUpgrade(plan, transcendArmor.Checked);
            ShowResults(new List<PlanResult>(), plan.Goals.Count == 0 ? StartHint : "防具强化条件已更改，请重新搜索配装。");
        };
        skillBrowser.SkillChanged += delegate { FillLevels(); };
        skillBrowser.AddRequested += delegate { if (add.Enabled) AddGoal(); };
        goalLevel.SelectedIndexChanged += delegate { UpdateEffectPreview(); };
        add.Click += delegate { AddGoal(); };
        remove.Click += delegate { RemoveGoal(); };
        goalsGrid.CellClick += delegate(object sender, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) EditGoal(e.RowIndex); };
        goalsGrid.SelectionChanged += delegate { if (!closing) remove.Enabled = goalsGrid.CurrentRow != null; };
        resultsGrid.CurrentCellChanged += delegate {
            var cell = resultsGrid.CurrentCell;
            if (!syncing && !closing && cell != null && cell.RowIndex < results.Count && current != results[cell.RowIndex])
                ShowSelection();
        };
        search.Click += delegate { StartSearch(); };
        stop.Click += delegate { if (worker != null) { worker.Cancelled = true; stop.Enabled = false; status.Text = "正在取消搜索…"; } };
        poll.Tick += delegate { FinishSearch(); };
        lockGear.Click += delegate { OpenLocks(); };
        extras.Click += delegate { OpenExtras(); };
        copy.Click += delegate {
            if (current == null) return;
            try { Clipboard.SetText(Describe(current)); status.Text = "已复制这套配装的装备、孔位、珠子和技能明细。"; }
            catch (System.Runtime.InteropServices.ExternalException) { status.Text = "剪贴板被占用，请重试。"; }
        };
        FillLevels();
        SetWeapon(weaponPicker.Weapon);
        remove.Enabled = false;
        UpdateControls();
    }

    static ComboBox Choice()
    {
        return new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, IntegralHeight = false, DropDownHeight = 310, Margin = new Padding(2, 3, 4, 3) };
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

    static Label Heading(string text)
    {
        return new Label { AutoSize = true, Text = text, Font = DeskTheme.Heading, ForeColor = DeskTheme.Forest, Margin = new Padding(0, 0, 0, 7) };
    }

    static TableLayoutPanel Table(int columns, int rows)
    {
        return new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows, Margin = Padding.Empty, Padding = Padding.Empty };
    }

    static FlowLayoutPanel Flow()
    {
        return new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
    }

    static DataGridView Grid()
    {
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize, Margin = new Padding(0, 4, 0, 4), Font = DeskTheme.Caption };
        DeskTheme.StyleGrid(grid);
        return grid;
    }

    static void Column(DataGridView grid, string text, int weight)
    {
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = text, SortMode = DataGridViewColumnSortMode.NotSortable, FillWeight = weight, MinimumWidth = 34 });
    }

    void MakeGoalPanel()
    {
        var table = Table(1, 6);
        table.Padding = new Padding(10);
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 67));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, DeskTheme.Caption.Height * 2 + 10));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 33));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        inputs.Controls.Add(table);
        table.Controls.Add(skillBrowser, 0, 0);
        table.Controls.Add(effectPreview, 0, 1);
        var edit = Flow();
        goalLevel.Name = "goalLevel"; goalLevel.AccessibleName = "目标等级或套装件数";
        goalLevel.Dock = DockStyle.None; goalLevel.Anchor = AnchorStyles.Left; goalLevel.Width = 76;
        edit.Controls.Add(goalLevel);
        edit.Controls.Add(required);
        edit.Controls.Add(add);
        table.Controls.Add(edit, 0, 2);
        var title = Heading("已选目标"); title.Anchor = AnchorStyles.Left; title.Margin = Padding.Empty;
        table.Controls.Add(title, 0, 3);
        Column(goalsGrid, "目标", 55);
        Column(goalsGrid, "等级", 22);
        Column(goalsGrid, "要求", 23);
        table.Controls.Add(goalsGrid, 0, 4);
        var footer = Table(4, 1); footer.AutoSize = true;
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(search, 0, 0); footer.Controls.Add(stop, 1, 0); footer.Controls.Add(remove, 3, 0);
        table.Controls.Add(footer, 0, 5);
    }

    void MakeResultsPanel(TableLayoutPanel body)
    {
        var table = Table(1, 5);
        table.BackColor = DeskTheme.Surface;
        table.Padding = new Padding(12, 10, 12, 10);
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 34));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 66));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.Controls.Add(table, 1, 0);
        var heading = Table(2, 1);
        heading.AutoSize = true;
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        heading.Controls.Add(Heading("候选配装"), 0, 0);
        resultCount.Anchor = AnchorStyles.Right;
        resultCount.AccessibleName = "候选配装数量";
        heading.Controls.Add(resultCount, 1, 0);
        table.Controls.Add(heading, 0, 0);
        Column(resultsGrid, "方案", 20);
        Column(resultsGrid, "必需达成", 23);
        Column(resultsGrid, "偏好达成", 23);
        Column(resultsGrid, "空孔", 16);
        Column(resultsGrid, "防御", 18);
        resultsGrid.DefaultCellStyle.SelectionBackColor = DeskTheme.Selected;
        resultsGrid.DefaultCellStyle.SelectionForeColor = DeskTheme.SelectionText;
        table.Controls.Add(resultsGrid, 0, 1);
        table.Controls.Add(detailHeading, 0, 2);
        details.Margin = new Padding(0, 0, 0, 5);
        table.Controls.Add(details, 0, 3);
        var actions = Flow();
        actions.Controls.Add(lockGear);
        actions.Controls.Add(extras);
        actions.Controls.Add(copy);
        table.Controls.Add(actions, 0, 4);
    }

    void SetWeapon(PlanPiece piece)
    {
        bool changed = plan.Weapon.Key != piece.Key || !plan.Weapon.Slots.Select(s => s.Level).SequenceEqual(piece.Slots.Select(s => s.Level));
        plan.Weapon = piece;
        string goalChanges = UpdateWeaponGoals(piece);
        skillBrowser.SetWeaponContext(weaponPicker.WeaponType, piece);
        plan.Candidates[0].Clear();
        plan.Candidates[0].Add(piece);
        if (current != null) {
            var pieces = (PlanPiece[])current.Pieces.Clone();
            pieces[0] = piece;
            var mounted = current.Mounted.Where(k => !changed || k.Key >= 10).ToDictionary(k => k.Key, k => k.Value);
            current = PlanRules.Create(pieces, mounted, plan.Jewels, plan.Goals);
        }
        InputsChanged(goalChanges.Length > 0 ? goalChanges : (current == null ? StartHint : "已按所选武器更新当前配装，可重新搜索。"), false);
    }

    string UpdateWeaponGoals(PlanPiece piece)
    {
        string type = weaponPicker.WeaponType;
        var paused = plan.Goals.Where(g => !PlannerCatalog.SkillAppliesToWeapon(g.Name, type, piece)).ToArray();
        var resumed = inactiveWeaponGoals.Where(g => PlannerCatalog.SkillAppliesToWeapon(g.Name, type, piece)).ToArray();
        if (paused.Length + resumed.Length == 0) return "";
        foreach (var goal in paused) { plan.Goals.Remove(goal); inactiveWeaponGoals.Add(goal); }
        foreach (var goal in resumed) { inactiveWeaponGoals.Remove(goal); plan.Goals.Add(goal); }
        RefreshGoals(-1);
        var notes = new List<string>();
        if (paused.Length > 0) notes.Add("已暂存不适用的目标，切回适用武器时恢复：" + String.Join("、", paused.Select(g => g.Name)));
        if (resumed.Length > 0) notes.Add("已恢复目标：" + String.Join("、", resumed.Select(g => g.Name)));
        return String.Join("。", notes) + "。";
    }

    int[] Levels()
    {
        string name = skillBrowser.SelectedSkill;
        if (name == null) return new int[0];
        int cap;
        int[] thresholds;
        if (PlannerCatalog.SkillCaps.TryGetValue(name, out cap))
            return Enumerable.Range(1, cap).ToArray();
        return PlannerCatalog.SetThresholds.TryGetValue(name, out thresholds) ? thresholds : new int[0];
    }

    int GoalLevelAt(int index)
    {
        if (index < 0) return 0;
        int[] levels = Levels();
        return index < levels.Length ? levels[index] : 0;
    }

    void FillLevels()
    {
        string name = skillBrowser.SelectedSkill;
        var levels = Levels();
        bool set = name != null && PlannerCatalog.SetThresholds.ContainsKey(name);
        var existing = plan.Goals.Find(g => g.Name == name);
        goalLevel.Items.Clear();
        foreach (int level in levels) goalLevel.Items.Add(set ? level + " 件" : "Lv " + level);
        if (levels.Length > 0)
            goalLevel.SelectedIndex = existing == null ? 0 : Math.Max(0, Array.IndexOf(levels, existing.Level));
        if (existing != null) required.Checked = existing.Required;
        goalLevel.Enabled = levels.Length > 0 && worker == null;
        add.Enabled = levels.Length > 0 && worker == null;
        UpdateEffectPreview();
    }

    void UpdateEffectPreview()
    {
        string name = skillBrowser.SelectedSkill;
        effectPreview.Text = name == null ? "" : SkillEffects.Summary(name, GoalLevelAt(goalLevel.SelectedIndex));
    }

    void AddGoal()
    {
        string name = skillBrowser.SelectedSkill;
        if (goalLevel.SelectedIndex < 0 || name == null) return;
        var goal = new PlanGoal { Name = name, IsSet = PlannerCatalog.SetThresholds.ContainsKey(name),
            Required = required.Checked, Level = Levels()[goalLevel.SelectedIndex] };
        SetGoal(goal);
        string message = weaponPicker.IsCustomOrUnspecified && SkillCatalog.Category(name) == "武器特有效果"
            ? "已加入目标。请选择带有「" + name + "」的具体武器，将它的固有效果计入配装。"
            : "目标已更新，可搜索符合新目标的配装。";
        InputsChanged(message, true);
    }

    void SetGoal(PlanGoal goal)
    {
        int index = plan.Goals.FindIndex(g => g.Name == goal.Name && g.IsSet == goal.IsSet);
        if (index < 0) { index = plan.Goals.Count; plan.Goals.Add(goal); }
        else plan.Goals[index] = goal;
        RefreshGoals(index);
    }

    void RefreshGoals(int selected)
    {
        goalsGrid.Rows.Clear();
        foreach (var goal in plan.Goals) {
            int i = goalsGrid.Rows.Add(goal.Name, goal.IsSet ? goal.Level + " 件" : "Lv " + goal.Level,
                goal.Required ? "必需" : "偏好");
            string effect = SkillEffects.Describe(goal.Name, goal.Level);
            foreach (DataGridViewCell cell in goalsGrid.Rows[i].Cells) cell.ToolTipText = effect;
        }
        if (selected >= 0 && selected < goalsGrid.Rows.Count) goalsGrid.CurrentCell = goalsGrid.Rows[selected].Cells[0];
        remove.Enabled = goalsGrid.CurrentRow != null;
    }

    void EditGoal(int index)
    {
        var goal = plan.Goals[index];
        skillBrowser.SelectForEdit(goal.Name);
    }

    void RemoveGoal()
    {
        if (goalsGrid.CurrentRow == null) return;
        int i = goalsGrid.CurrentRow.Index;
        plan.Goals.RemoveAt(i);
        RefreshGoals(Math.Min(i, plan.Goals.Count - 1));
        InputsChanged("目标已更新，可重新搜索。", true);
    }

    void InputsChanged(string message, bool recalculate)
    {
        if (recalculate && current != null) current = PlanRules.Create(current.Pieces, current.Mounted, plan.Jewels, plan.Goals);
        ShowResults(current == null ? new List<PlanResult>() : new List<PlanResult> { current }, message);
    }

    void ShowResults(List<PlanResult> list, string message)
    {
        syncing = true;
        try {
            resultsGrid.Rows.Clear();
            results.Clear();
            results.AddRange(list);
            resultCount.Text = results.Count == 0 ? "最多 " + PlannerSearch.ResultLimit + " 套" : "共 " + results.Count + " 套";
            for (int i = 0; i < results.Count; i++) {
                var r = results[i];
                resultsGrid.Rows.Add(i + 1, GoalCount(r, true), GoalCount(r, false), r.Pieces.Where(p => p != null).Sum(p => p.Slots.Count) - r.Mounted.Count, r.Defense);
            }
            if (list.Count > 0) resultsGrid.CurrentCell = resultsGrid.Rows[0].Cells[0];
            idleMessage = message;
        }
        finally { syncing = false; }
        ShowSelection();
    }

    string GoalCount(PlanResult result, bool must)
    {
        var targets = plan.Goals.Where(g => g.Required == must).ToList();
        return targets.Count == 0 ? "—" : targets.Count(g => PlanRules.Actual(result, g) >= g.Level) + " / " + targets.Count;
    }

    void ShowSelection()
    {
        if (closing || Disposing || IsDisposed) return;
        int i = resultsGrid.CurrentRow == null ? -1 : resultsGrid.CurrentRow.Index;
        current = i >= 0 && i < results.Count ? results[i] : null;
        detailHeading.Text = current == null ? "配装明细" : "方案 " + (i + 1) + " · 配装明细";
        details.ShowBuild(current, plan);
        UpdateControls();
    }

    string Describe(PlanResult result)
    {
        var text = new StringBuilder();
        var missing = new List<string>();
        var met = new List<string>();
        foreach (var g in plan.Goals.OrderByDescending(x => x.Required)) {
            int actual = PlanRules.Actual(result, g);
            string label = (g.Required ? "必需 " : "偏好 ") + g.Name;
            if (actual < g.Level) {
                string unit = g.IsSet ? " 件" : " 级";
                missing.Add(label + "  " + actual + "/" + g.Level + unit + "（差 " + (g.Level - actual) + unit + "）");
            }
            else met.Add(label + (g.IsSet ? " " + actual + " 件" : " Lv" + actual));
        }
        if (missing.Count > 0) text.AppendLine("尚缺目标  " + String.Join("、", missing));
        if (met.Count > 0) text.AppendLine("已达目标  " + String.Join("、", met));
        if (met.Count + missing.Count > 0) text.AppendLine();
        text.Append(PlannerBuildText.Describe(result, plan.Jewels, plan.Locked));
        return text.ToString().TrimEnd();
    }

    void UpdateControls()
    {
        bool busy = worker != null;
        weaponPicker.Enabled = transcendArmor.Enabled = !busy;
        skillBrowser.Enabled = required.Enabled = goalsGrid.Enabled = !busy;
        goalLevel.Enabled = !busy && skillBrowser.SelectedSkill != null;
        add.Enabled = !busy && goalLevel.SelectedIndex >= 0;
        remove.Enabled = !busy && goalsGrid.CurrentRow != null;
        search.Enabled = !busy && plan.Goals.Count > 0;
        stop.Enabled = busy && !worker.Cancelled;
        resultsGrid.Enabled = lockGear.Enabled = !busy;
        copy.Enabled = !busy && current != null;
        extras.Enabled = !busy && current != null && plan.Goals.All(g => PlanRules.Actual(current, g) >= g.Level);
        int locks = plan.Locked.Count(p => p != null);
        if (!busy) status.Text = (locks > 0 ? "已锁定 " + locks + " 件装备。 " : "") + idleMessage;
    }

    void StartSearch()
    {
        if (worker != null || plan.Goals.Count == 0) return;
        // A modal window can close and reopen before a cancelled search returns.
        var snapshot = new PlanRequest { Weapon = plan.Weapon, Candidates = plan.Candidates.Select(p => new List<PlanPiece>(p)).ToArray(),
            Locked = (PlanPiece[])plan.Locked.Clone(), Jewels = new List<PlanJewel>(plan.Jewels), Goals = new List<PlanGoal>(plan.Goals) };
        worker = new SearchJob();
        UpdateControls();
        status.Text = "正在按武器、库存、锁定项和目标搜索…";
        ThreadPool.QueueUserWorkItem(worker.Run, snapshot);
        poll.Start();
    }

    void FinishSearch()
    {
        var done = worker;
        if (closing || done == null || !done.Done) return;
        poll.Stop();
        worker = null;
        if (done.Cancelled || done.Error != null) {
            idleMessage = done.Cancelled ? "已取消本轮搜索。" : "搜索未完成。" + done.Error.Message;
            UpdateControls();
            return;
        }
        var found = done.Results;
        bool covered = found.Any(r => plan.Goals.All(g => PlanRules.Actual(r, g) >= g.Level));
        string scope = plan.Locked.Any(p => p != null) ? "在当前锁定装备下，" : "本轮";
        string message = covered ? "本轮找到全部目标均达成的配装，可继续查看可追加技能。" :
            found.Any(r => r.Complete) ? scope + "已满足必需目标，选择方案查看偏好技能还差几级。" :
            found.Count > 0 ? scope + "未找到满足全部必需目标的配装。可查看各方案的技能缺口，或调整搜索条件。" : scope + "未找到可展示的方案，可调整搜索条件。";
        if (found.Count == 0 && current != null) InputsChanged(scope + "未找到新方案，已保留原配装。", true);
        else ShowResults(found, message);
    }

    void OpenLocks()
    {
        if (worker != null) return;
        using (var dialog = new PlannerLocksForm(plan, current)) {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            plan.Locked = dialog.Locked;
        }
        var matching = results.Where(r => plan.Locked.All(p => p == null ||
            (r.Pieces[p.Part] != null && r.Pieces[p.Part].Key == p.Key))).ToList();
        int selected = matching.IndexOf(current);
        ShowResults(matching, plan.Goals.Count == 0 ? StartHint : "锁定条件已更新，可重新搜索配装。");
        if (selected > 0) resultsGrid.CurrentCell = resultsGrid.Rows[selected].Cells[0];
    }

    void OpenExtras()
    {
        if (current == null || !extras.Enabled) return;
        using (var editor = new PlannerExtrasForm(plan, current, weaponPicker.WeaponType)) {
            if (editor.ShowDialog(this) != DialogResult.OK) return;
            SetGoal(editor.Added);
            ShowResults(new List<PlanResult> { editor.Chosen }, "已采用追加技能方案，可继续查看其他可追加技能。");
        }
    }

    void EndSession()
    {
        closing = true;
        poll.Stop();
        if (worker != null) {
            worker.Cancelled = true;
            worker = null;
            idleMessage = "已取消上次搜索，保留现有目标和配装。";
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed) {
            EndSession();
            poll.Dispose();
            hints.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        EndSession();
        base.OnFormClosed(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && closing && !Disposing && !IsDisposed) {
            closing = false;
            UpdateControls();
        }
    }
}

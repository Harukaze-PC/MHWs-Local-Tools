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
    readonly PlannerWeaponPicker weaponPicker = new PlannerWeaponPicker(true);
    readonly CheckBox transcendArmor = new DeskSwitch { Name = "autoTranscendArmor", Text = "使用极限强化防具", Checked = true,
        Anchor = AnchorStyles.Right, Margin = new Padding(8, 0, 0, 0) };
    readonly List<PlanResult> results = new List<PlanResult>();
    readonly List<PlanGoal> inactiveWeaponGoals = new List<PlanGoal>();
    readonly ComboBox goalLevel = Choice();
    readonly PlannerSkillBrowser skillBrowser = new PlannerSkillBrowser();
    readonly Label effectPreview = new Label { Name = "goalEffect", Dock = DockStyle.Fill, AutoSize = true,
        TextAlign = ContentAlignment.MiddleLeft, ForeColor = DeskTheme.Forest, BackColor = DeskTheme.Tint,
        Font = DeskTheme.Caption, Margin = new Padding(0, 4, 0, 2), Padding = new Padding(6, 0, 6, 0) };
    readonly CheckBox required = new CheckBox { Text = "必需", AutoSize = true, Checked = true, Anchor = AnchorStyles.Left };
    readonly DataGridView goalsGrid = Grid(), resultsGrid = Grid();
    readonly PlannerDetailsView details = new PlannerDetailsView { Name = "plannerDetails", Dock = DockStyle.Fill };
    readonly Label goalCounts = Caption();
    readonly Button toggleEditor = ActionButton("收起筛选");
    readonly TableLayoutPanel editorPane = Table(1, 3);
    readonly ProgressBar progress = new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 0,
        AccessibleName = "配装搜索进度", Visible = false, Width = 75, Height = 8, Anchor = AnchorStyles.Left };
    readonly Label status = Caption();
    readonly Button add = ActionButton("添加 / 更新"), remove = ActionButton("移除目标");
    readonly Button search = ActionButton("搜索配装", true), stop = ActionButton("取消");
    readonly Button lockGear = ActionButton("锁定装备"), extras = ActionButton("可追加技能"), copy = ActionButton("复制配装");
    readonly Panel inputs = new Panel { Dock = DockStyle.Fill, BackColor = DeskTheme.Surface };
    readonly TableLayoutPanel resultPanel = Table(1, 3);
    readonly RadioButton editPage = WorkspacePage("plannerInputPage", "条件与目标");
    readonly RadioButton resultPage = WorkspacePage("plannerResultPage", "搜索结果");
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
        internal List<PlanResult> Preview;
        internal bool PreviewShown;
        internal Exception Error;

        internal void Run(object state)
        {
            try {
                Results = PlannerSearch.RunWithProgress((PlanRequest)state, () => Cancelled,
                    list => Interlocked.Exchange(ref Preview, list));
            }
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
        ClientSize = new Size(1160, 720);
        MinimumSize = new Size(500, 345);

        var shell = Table(1, 4);
        shell.Padding = new Padding(16, 12, 16, 10);
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(shell);

        var title = new Label { Text = "按技能搜索配装", AutoSize = true, Font = DeskTheme.Title, ForeColor = DeskTheme.Forest, Margin = new Padding(0, 0, 14, 8) };
        var head = Table(3, 2);
        head.AutoSize = true;
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        head.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        head.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        int charmCount = plan.Candidates[6].Count - 1;
        head.Controls.Add(title, 0, 0);
        var inventory = Caption(); inventory.Name = "plannerInventory"; inventory.Anchor = AnchorStyles.Right;
        inventory.Text = charms == null && decorations == null ? "图鉴试配 · 无角色库存" :
            "护石 " + charmCount + " 个   ·   装饰珠 " + plan.Jewels.Count(j => j.Count > 0) + " 种";
        head.Controls.Add(inventory, 1, 0);
        var back = ActionButton("返回配装器");
        back.Name = "backToPlanner"; back.Font = DeskTheme.Caption;
        back.BackColor = DeskTheme.Canvas; back.FlatAppearance.BorderSize = 0;
        back.Margin = new Padding(12, 0, 0, 3); back.Anchor = AnchorStyles.Right;
        back.Click += delegate { Close(); };
        head.Controls.Add(back, 2, 0);
        DeskTheme.StyleOption(transcendArmor);
        shell.Controls.Add(head, 0, 0);

        var mode = Table(3, 1); mode.AutoSize = true;
        mode.Name = "plannerWorkspacePages"; mode.AccessibleName = "配装工作区";
        mode.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); mode.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        mode.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); mode.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        editPage.Anchor = resultPage.Anchor = AnchorStyles.Left;
        mode.Controls.Add(editPage, 0, 0); mode.Controls.Add(resultPage, 1, 0); editPage.Checked = true;
        mode.Margin = new Padding(0, 0, 0, 4); shell.Controls.Add(mode, 0, 1);
        var body = Table(2, 1);
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 370));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.Controls.Add(body, 0, 2);
        body.Controls.Add(inputs, 0, 0);
        MakeGoalPanel();
        MakeResultsPanel(body);
        bool wasNarrow = false, wasInput = true, pageLayoutPending = false;
        Action fitWorkspace = delegate {
            if (body.ClientSize.Width <= 0) return;
            int minimum = Math.Max(DeskTheme.Pixels(this, 337), TextRenderer.MeasureText("使用极限强化防具　目标技能　添加 / 更新", Font).Width + DeskTheme.Pixels(this, 64));
            bool narrow = body.ClientSize.Width < minimum + DeskTheme.Pixels(this, 490);
            bool modeChanged = narrow != wasNarrow;
            if (narrow && !wasNarrow) {
                wasNarrow = true;
                if (resultPanel.ContainsFocus || (current != null && !inputs.ContainsFocus)) resultPage.Checked = true;
                else editPage.Checked = true;
            }
            wasNarrow = narrow;
            bool showInput = !narrow || editPage.Checked;
            mode.Visible = narrow;
            inputs.Visible = showInput;
            resultPanel.Visible = !narrow || resultPage.Checked;
            inputs.Margin = narrow ? Padding.Empty : new Padding(0, 0, DeskTheme.Pixels(this, 12), 0);
            int width = narrow ? (showInput ? body.ClientSize.Width : 0) :
                Math.Max(minimum, (int)(body.ClientSize.Width * .33));
            if (body.ColumnStyles[0].Width != width) body.ColumnStyles[0].Width = width;
            bool stackInventory = head.ClientSize.Width < title.PreferredWidth + back.PreferredSize.Width +
                inventory.PreferredWidth + DeskTheme.Pixels(this, 44);
            if (head.GetRow(inventory) != (stackInventory ? 1 : 0)) {
                head.SuspendLayout(); head.SetColumnSpan(inventory, 1);
                head.SetCellPosition(inventory, new TableLayoutPanelCellPosition(stackInventory ? 0 : 1, stackInventory ? 1 : 0));
                head.SetColumnSpan(inventory, stackInventory ? 3 : 1);
                inventory.Anchor = stackInventory ? AnchorStyles.Left : AnchorStyles.Right;
                head.ResumeLayout(true);
            }
            if ((modeChanged || wasInput != showInput) && IsHandleCreated && !pageLayoutPending) {
                pageLayoutPending = true;
                BeginInvoke((Action)delegate {
                    pageLayoutPending = false;
                    if (Disposing || IsDisposed) return;
                    // Layout caches for a hidden page can still describe its preceding monitor.
                    mode.PerformLayout(); head.PerformLayout(); body.PerformLayout(); shell.PerformLayout();
                });
            }
            wasInput = showInput;
        };
        body.SizeChanged += delegate { fitWorkspace(); };
        DpiChanged += delegate { fitWorkspace(); };
        editPage.CheckedChanged += delegate { if (editPage.Checked) fitWorkspace(); };
        resultPage.CheckedChanged += delegate { if (resultPage.Checked) fitWorkspace(); };
        Shown += delegate { fitWorkspace(); };

        status.Dock = DockStyle.Top;
        status.Name = "plannerSearchStatus";
        status.AutoSize = true;
        status.Margin = Padding.Empty;
        var statusRow = Table(3, 1); statusRow.AutoSize = true; statusRow.Padding = new Padding(0, 6, 0, 0);
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var statusArea = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty, AccessibleName = "搜索状态" };
        statusArea.Controls.Add(status);
        var statusHeight = new RowStyle(SizeType.Absolute, status.Font.Height + 5); statusRow.RowStyles.Add(statusHeight);
        Action fitStatus = delegate {
            int width = statusArea.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
            if (width < 1) return;
            if (status.MaximumSize.Width != width) status.MaximumSize = new Size(width, 0);
            int preferred = status.GetPreferredSize(new Size(width, 0)).Height;
            int height = Math.Min(status.Font.Height * 3 + DeskTheme.Pixels(this, 5), preferred + 2);
            if (stop.Visible) height = Math.Max(height, stop.PreferredSize.Height + stop.Margin.Vertical);
            if (statusHeight.Height != height) statusHeight.Height = height;
        };
        statusArea.ClientSizeChanged += delegate { fitStatus(); };
        status.TextChanged += delegate { fitStatus(); };
        stop.VisibleChanged += delegate { fitStatus(); };
        statusRow.Controls.Add(progress, 0, 0); statusRow.Controls.Add(statusArea, 1, 0); statusRow.Controls.Add(stop, 2, 0);
        shell.Controls.Add(statusRow, 0, 3);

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
        var choice = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, IntegralHeight = false, DropDownHeight = 310, Margin = new Padding(2, 3, 4, 3) };
        DeskNativeFont.Bind(choice);
        return choice;
    }

    static RadioButton WorkspacePage(string name, string text)
    {
        var option = new RadioButton { Name = name, Text = text, Appearance = Appearance.Button, AutoSize = true,
            FlatStyle = FlatStyle.Flat, Font = DeskTheme.Caption, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(0, 0, 3, 0),
            ForeColor = DeskTheme.Forest, BackColor = DeskTheme.Surface };
        option.FlatAppearance.BorderColor = DeskTheme.Border; option.FlatAppearance.CheckedBackColor = DeskTheme.Selected;
        option.CheckedChanged += delegate { option.ForeColor = option.Checked ? DeskTheme.SelectionText : DeskTheme.Forest; };
        return option;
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
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows, Margin = Padding.Empty, Padding = Padding.Empty };
        if (columns == 1) table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return table;
    }

    static FlowLayoutPanel Flow()
    {
        return new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
    }

    static DataGridView Grid()
    {
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize, Margin = new Padding(0, 4, 0, 4) };
        DeskTheme.StyleGrid(grid);
        return grid;
    }

    static void Column(DataGridView grid, string text, int weight)
    {
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = text, SortMode = DataGridViewColumnSortMode.NotSortable, FillWeight = weight, MinimumWidth = 34 });
    }

    void MakeGoalPanel()
    {
        var shell = Table(1, 2); shell.Padding = new Padding(11, 9, 11, 10);
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        inputs.Controls.Add(shell);
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        shell.Controls.Add(scroll, 0, 0);
        var table = Table(1, 6); table.Dock = DockStyle.Top; table.AutoSize = true;
        table.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var goalsRow = new RowStyle(SizeType.Absolute, 85);
        table.RowStyles.Add(goalsRow);
        scroll.Controls.Add(table);
        var conditions = Table(2, 1); conditions.AutoSize = true;
        conditions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        conditions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var heading = Heading("搜索条件"); heading.Anchor = AnchorStyles.Left; heading.Margin = Padding.Empty;
        conditions.Controls.Add(heading, 0, 0); conditions.Controls.Add(transcendArmor, 1, 0);
        table.Controls.Add(conditions, 0, 0); table.Controls.Add(weaponPicker, 0, 1);

        var editHead = Table(2, 1); editHead.AutoSize = true;
        editHead.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); editHead.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var editTitle = Heading("目标技能"); editTitle.Anchor = AnchorStyles.Left; editTitle.Margin = Padding.Empty;
        toggleEditor.Font = DeskTheme.Caption; toggleEditor.Padding = new Padding(4, 0, 4, 0);
        editHead.Controls.Add(editTitle, 0, 0); editHead.Controls.Add(toggleEditor, 1, 0);
        table.Controls.Add(editHead, 0, 2);
        // Keep the usable list height independent of a wrapping skill description or action row.
        editorPane.AutoSize = true; editorPane.Dock = DockStyle.Top;
        var browseRow = new RowStyle(SizeType.Absolute, 130); editorPane.RowStyles.Add(browseRow);
        editorPane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        editorPane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        editorPane.Controls.Add(skillBrowser, 0, 0); editorPane.Controls.Add(effectPreview, 0, 1);
        var edit = Flow();
        goalLevel.Name = "goalLevel"; goalLevel.AccessibleName = "目标等级或套装件数";
        goalLevel.Dock = DockStyle.None; goalLevel.Anchor = AnchorStyles.Left; goalLevel.Width = 74;
        edit.Controls.Add(goalLevel); edit.Controls.Add(required); edit.Controls.Add(add);
        editorPane.Controls.Add(edit, 0, 2);
        table.Controls.Add(editorPane, 0, 3);
        toggleEditor.Name = "toggleGoalEditor";
        Action fitInputs = delegate {
            int fixedRows = conditions.Height + weaponPicker.Height + weaponPicker.Margin.Vertical +
                editHead.Height + remove.PreferredSize.Height + 12;
            int goalList = goalsGrid.ColumnHeadersHeight + goalsGrid.RowTemplate.Height * 2 + 8;
            int width = Math.Max(1, scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth);
            int effectHeight = effectPreview.GetPreferredSize(new Size(width, 0)).Height + effectPreview.Margin.Vertical;
            int editorControls = edit.GetPreferredSize(new Size(width, 0)).Height + effectHeight;
            int listHeight = Math.Max(skillBrowser.MinimumBrowseHeight,
                (int)((scroll.ClientSize.Height - fixedRows) * .63) - editorControls);
            if (browseRow.Height != listHeight) browseRow.Height = listHeight;
            int editHeight = editorPane.Visible ? listHeight + editorControls : 0;
            int goalHeight = Math.Max(goalList, scroll.ClientSize.Height - fixedRows - editHeight);
            if (goalsRow.Height != goalHeight) goalsRow.Height = goalHeight;
        };
        scroll.ClientSizeChanged += delegate { fitInputs(); };
        weaponPicker.SizeChanged += delegate { fitInputs(); };
        effectPreview.TextChanged += delegate { fitInputs(); };
        skillBrowser.FontChanged += delegate { fitInputs(); };
        DpiChanged += delegate { fitInputs(); };
        Shown += delegate { fitInputs(); };
        toggleEditor.Click += delegate {
            bool expand = !editorPane.Visible;
            editorPane.Visible = expand;
            toggleEditor.Text = expand ? "收起筛选" : "编辑目标";
            fitInputs();
            if (expand) skillBrowser.Select();
        };

        var chosen = Table(3, 1); chosen.AutoSize = true; chosen.Margin = new Padding(0, 3, 0, 0);
        chosen.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        chosen.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); chosen.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var title = Heading("已选目标"); title.Anchor = AnchorStyles.Left; title.Margin = Padding.Empty;
        goalCounts.Anchor = AnchorStyles.Right;
        remove.Font = DeskTheme.Caption; remove.Padding = new Padding(3, 0, 3, 0);
        chosen.Controls.Add(title, 0, 0); chosen.Controls.Add(goalCounts, 1, 0); chosen.Controls.Add(remove, 2, 0);
        table.Controls.Add(chosen, 0, 4);
        Column(goalsGrid, "目标", 53); Column(goalsGrid, "等级", 23); Column(goalsGrid, "要求", 24);
        goalsGrid.RowTemplate.Height = goalsGrid.Font.Height + 14;
        table.Controls.Add(goalsGrid, 0, 5);
        var footer = Table(2, 1); footer.AutoSize = true;
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        search.Dock = DockStyle.Fill; search.Margin = new Padding(0, 4, 0, 0); stop.Margin = new Padding(5, 4, 0, 0);
        lockGear.Margin = new Padding(0, 4, 5, 0);
        footer.Controls.Add(lockGear, 0, 0); footer.Controls.Add(search, 1, 0);
        shell.Controls.Add(footer, 0, 1);
    }

    void MakeResultsPanel(TableLayoutPanel body)
    {
        var table = resultPanel;
        table.BackColor = DeskTheme.Surface; table.Padding = new Padding(12, 9, 12, 10);
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.Controls.Add(table, 1, 0);
        var heading = Table(2, 1); heading.AutoSize = true;
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var title = Heading("搜索结果"); title.Anchor = AnchorStyles.Left; title.Margin = Padding.Empty;
        heading.Controls.Add(title, 0, 0); heading.Controls.Add(copy, 1, 0);
        table.Controls.Add(heading, 0, 0);
        Column(resultsGrid, "方案", 18); Column(resultsGrid, "必需达成", 25); Column(resultsGrid, "偏好达成", 25);
        Column(resultsGrid, "空孔", 16); Column(resultsGrid, "防御", 16);
        resultsGrid.Name = "plannerCandidates"; resultsGrid.AccessibleName = "候选方案";
        DeskTheme.AnimateSelection(resultsGrid);
        details.AttachCandidateGrid(resultsGrid);
        details.Margin = new Padding(0, 5, 0, 4); table.Controls.Add(details, 0, 1);
        extras.Anchor = AnchorStyles.Right; table.Controls.Add(extras, 0, 2);
    }

    void SetWeapon(PlanPiece piece)
    {
        plan.Weapon = piece;
        string goalChanges = UpdateWeaponGoals(piece);
        skillBrowser.SetWeaponContext(weaponPicker.WeaponType, piece);
        plan.Candidates[0].Clear();
        plan.Candidates[0].Add(piece);
        if (current != null) {
            var pieces = (PlanPiece[])current.Pieces.Clone();
            bool sameWeapon = pieces[0] != null && pieces[0].Key == piece.Key;
            var mounted = current.Mounted.Where(k => sameWeapon || k.Key >= 10).ToDictionary(k => k.Key, k => k.Value);
            pieces[0] = piece;
            if (sameWeapon) PlanRules.RefitJewels(piece, mounted, plan.Jewels.ToDictionary(j => j.Id));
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
            var priority = goalsGrid.Rows[i].Cells[2];
            priority.Style.BackColor = goal.Required ? DeskTheme.Tint : DeskTheme.GoldTint;
            priority.Style.ForeColor = goal.Required ? DeskTheme.Forest : DeskTheme.Gold;
            string effect = SkillEffects.Describe(goal.Name, goal.Level);
            foreach (DataGridViewCell cell in goalsGrid.Rows[i].Cells) cell.ToolTipText = effect;
        }
        if (selected >= 0 && selected < goalsGrid.Rows.Count) goalsGrid.CurrentCell = goalsGrid.Rows[selected].Cells[0];
        remove.Enabled = goalsGrid.CurrentRow != null;
    }

    void EditGoal(int index)
    {
        var goal = plan.Goals[index];
        if (!editorPane.Visible && toggleEditor.Enabled) toggleEditor.PerformClick();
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

    void ShowResults(List<PlanResult> list, string message, bool verified = false)
    {
        syncing = true;
        try {
            resultsGrid.Rows.Clear();
            results.Clear();
            results.AddRange(list);
            bool requiredGoals = plan.Goals.Any(g => g.Required);
            int? matches = null;
            if (plan.Goals.Count > 0 && (list.Count > 0 || verified)) {
                var countedGoals = plan.Goals.Where(g => !requiredGoals || g.Required).ToArray();
                matches = list.Count(r => countedGoals.All(g => PlanRules.Actual(r, g) >= g.Level));
            }
            for (int i = 0; i < results.Count; i++) {
                var r = results[i];
                resultsGrid.Rows.Add(i + 1, GoalCount(r, true), GoalCount(r, false), r.Pieces.Where(p => p != null).Sum(p => p.Slots.Count) - r.Mounted.Count, r.Defense);
            }
            details.SetCandidates(matches, list.Count, requiredGoals);
            if (list.Count == 0)
                details.SetEmptyMessage(verified ? "当前条件没有可用的装备组合。" :
                    plan.Goals.Count == 0 ? "添加目标技能后即可搜索配装。" : "搜索后可查看候选方案、装备和目标贡献。");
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
        details.ShowBuild(current, plan, i + 1, results.Count);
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
        int mandatory = plan.Goals.Count(g => g.Required);
        goalCounts.Text = "必需 " + mandatory + "   ·   偏好 " + (plan.Goals.Count - mandatory);
        toggleEditor.Enabled = !busy;
        weaponPicker.Enabled = transcendArmor.Enabled = !busy;
        skillBrowser.Enabled = required.Enabled = goalsGrid.Enabled = !busy;
        goalLevel.Enabled = !busy && skillBrowser.SelectedSkill != null;
        add.Enabled = !busy && goalLevel.SelectedIndex >= 0;
        remove.Enabled = !busy && goalsGrid.CurrentRow != null;
        search.Enabled = !busy && plan.Goals.Count > 0;
        stop.Enabled = busy && !worker.Cancelled;
        stop.Visible = progress.Visible = busy;
        progress.MarqueeAnimationSpeed = busy && DeskTheme.MotionEnabled() ? 35 : 0;
        lockGear.Enabled = !busy;
        resultsGrid.Enabled = !busy || worker.PreviewShown;
        copy.Enabled = resultsGrid.Enabled && current != null;
        extras.Enabled = !busy && current != null && plan.Goals.All(g => PlanRules.Actual(current, g) >= g.Level);
        int locks = plan.Locked.Count(p => p != null);
        if (!busy) status.Text = (locks > 0 ? "已锁定 " + locks + " 件装备。 " : "") + idleMessage;
    }

    void StartSearch()
    {
        if (worker != null || plan.Goals.Count == 0) return;
        // A modal window can close and reopen before a cancelled search returns.
        var snapshot = new PlanRequest { Weapon = plan.Weapon, Candidates = plan.Candidates.Select(p => new List<PlanPiece>(p)).ToArray(),
            Locked = (PlanPiece[])plan.Locked.Clone(), Pinned = new Dictionary<int, int>(plan.Pinned),
            Jewels = new List<PlanJewel>(plan.Jewels), Goals = new List<PlanGoal>(plan.Goals) };
        worker = new SearchJob();
        UpdateControls();
        if (resultPage.Visible) resultPage.Checked = true;
        if (results.Count == 0) details.SetEmptyMessage("正在搜索符合当前条件的配装…");
        status.Text = "正在按武器、库存、锁定项和目标搜索…";
        ThreadPool.QueueUserWorkItem(worker.Run, snapshot);
        poll.Start();
    }

    void FinishSearch()
    {
        var done = worker;
        if (closing || done == null) return;
        if (!done.Done) {
            var preview = Interlocked.Exchange(ref done.Preview, null);
            if (preview != null && preview.Count > 0 && !done.Cancelled) {
                done.PreviewShown = true;
                string progress = preview.Any(r => r.Complete)
                    ? "已找到满足必需目标的配装，正在核对偏好还能提高多少。"
                    : "目前只找到接近目标的方案，正在核对是否能配齐。";
                ShowResults(preview, progress);
                status.Text = progress;
            }
            return;
        }
        poll.Stop();
        worker = null;
        if (done.Error != null) {
            idleMessage = "搜索未完成。" + done.Error.Message;
            if (results.Count == 0) details.SetEmptyMessage("搜索未完成，可以重新搜索。");
            UpdateControls();
            return;
        }
        var found = done.Results ?? new List<PlanResult>();
        bool covered = found.Any(r => plan.Goals.All(g => PlanRules.Actual(r, g) >= g.Level));
        if (done.Cancelled) {
            if (found.Count > 0)
                ShowResults(found, covered ? "已停止搜索，已保留全部目标均达成的配装。" :
                    found.Any(r => r.Complete) ? "已停止搜索。必需目标已配齐，偏好仍可能提高。"
                    : "已停止搜索，已保留目前找到的接近方案。能否配齐尚未确定。");
            else {
                idleMessage = results.Count > 0 ? "已停止搜索，保留先前显示的方案。" : "已停止搜索，本轮还没有找到方案。";
                if (results.Count == 0) details.SetEmptyMessage("搜索已取消，可以重新搜索。");
                UpdateControls();
            }
            return;
        }
        string message = covered ? "已找到全部目标均达成的配装，可继续查看可追加技能。" :
            found.Any(r => r.Complete) ? "已核对。必需目标可配齐，第一套的偏好总缺口最小。" :
            found.Count > 0 ? "已核对。当前装备、库存和锁定条件无法配齐全部必需目标，可点选方案查看缺口。" :
            "已核对。当前条件没有可用的装备组合，请检查锁定项和珠子库存。";
        ShowResults(found, message, true);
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
            if (results.Count == 0) details.SetEmptyMessage("上次搜索已取消，可以重新搜索。");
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

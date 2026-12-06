using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class PlannerExtrasForm : AppForm
{
    static readonly string[] Parts = { "武器", "头部", "身体", "手臂", "腰部", "腿部", "护石" };
    readonly PlanRequest request;
    readonly PlanResult initial;
    readonly Dictionary<string, PlanResult> freeUpgrades;
    readonly Dictionary<string, PlanResult> tested = new Dictionary<string, PlanResult>();
    readonly HashSet<string> verified = new HashSet<string>();
    readonly Dictionary<int, string> jewelNames;
    readonly BackgroundWorker worker = new BackgroundWorker { WorkerReportsProgress = true, WorkerSupportsCancellation = true };
    readonly ComboBox category = new DropdownPicker { Name = "extraSkillCategory", AccessibleName = "追加技能分类",
        DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    readonly TextBox filter = new DeskTextBox { Dock = DockStyle.Fill, AccessibleName = "筛选追加技能" };
    readonly ListBox skills = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, AccessibleName = "可试算的普通技能" };
    readonly Label title = new Label { AutoSize = true, ForeColor = DeskTheme.Forest, Font = DeskTheme.Heading };
    readonly Label status = new Label { Dock = DockStyle.Top, AutoSize = true, ForeColor = DeskTheme.Muted };
    readonly TextBox summary = new DeskTextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        BackColor = DeskTheme.Surface, ForeColor = DeskTheme.Ink, AccessibleName = "配装变更明细" };
    readonly Button test = ActionButton("试算更高等级", false), apply = ActionButton("添加并采用", true);
    readonly Button close = ActionButton("关闭", false);
    readonly Choice[] choices;
    PlanResult preview;
    Trial activeTrial;
    bool busy, closeAfterSearch;
    internal PlanResult Chosen { get; private set; }
    internal PlanGoal Added { get; private set; }

    sealed class Choice
    {
        internal string Name, Category;
        internal int Current, Cap, Goal, Ready;
        public override string ToString()
        {
            if (Ready > Current) return Name + "    空孔可达 Lv." + Ready;
            return Current > 0 ? Name + "    已有 Lv." + Current : Name;
        }
    }

    sealed class Trial
    {
        internal PlanRequest Request;
        internal PlanResult Initial, Previous;
        internal string Skill;
        internal int Cap;
        internal bool Verified, FinishVerification;
    }

    internal PlannerExtrasForm(PlanRequest request, PlanResult initial, string weaponType = null)
    {
        this.request = request;
        this.initial = initial;
        DeskNativeFont.Bind(skills);
        freeUpgrades = PlannerExtras.FreeUpgrades(request, initial);
        jewelNames = request.Jewels.GroupBy(j => j.Id).ToDictionary(g => g.Key, g => g.First().Name);
        if (weaponType == null && request.Weapon != null) weaponType = request.Weapon.WeaponType;
        choices = PlannerCatalog.SkillCaps.Where(pair => PlannerCatalog.SkillAppliesToWeapon(pair.Key, weaponType, request.Weapon)).Select(pair => {
            PlanResult suggested;
            int current = Math.Min(pair.Value, PlannerExtras.Level(initial, pair.Key));
            return new Choice { Name = pair.Key, Category = SkillCatalog.Category(pair.Key), Current = current, Goal = PlannerExtras.Target(request, pair.Key), Cap = pair.Value,
                Ready = freeUpgrades.TryGetValue(pair.Key, out suggested) ? Math.Min(pair.Value, PlannerExtras.Level(suggested, pair.Key)) : current };
        }).Where(c => c.Goal < c.Cap)
            .OrderByDescending(c => c.Ready > c.Goal).ThenBy(c => c.Name, StringComparer.CurrentCulture).ToArray();
        Text = "追加技能";
        Font = DeskTheme.Body;
        BackColor = DeskTheme.Canvas;
        ForeColor = DeskTheme.Ink;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(800, 480);
        MinimumSize = new Size(495, 330);

        var page = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 3 };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(page);
        var hint = new Label { Text = "保留现有目标和锁定项。列表优先显示当前已带、或用一颗闲置珠即可取得的技能。", AutoSize = true,
            Font = DeskTheme.Caption, ForeColor = DeskTheme.Muted,
            Margin = new Padding(3, 0, 3, 12) };
        page.Controls.Add(hint, 0, 0);
        var viewport = new Panel { AutoScroll = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        var body = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37)); body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 63));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); body.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        viewport.Controls.Add(body); page.Controls.Add(viewport, 0, 1);
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = new Padding(0, 0, 10, 0) };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize)); left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var availableGroups = new HashSet<string>(choices.Select(c => c.Category));
        category.Items.AddRange(SkillCatalog.Categories.Where(availableGroups.Contains).ToArray());
        var ready = choices.FirstOrDefault(c => c.Ready > c.Goal);
        if (ready != null) category.SelectedItem = ready.Category;
        else if (category.Items.Count > 0) category.SelectedIndex = 0;
        left.Controls.Add(new Label { Text = "分类", Anchor = AnchorStyles.Left, AutoSize = true, ForeColor = DeskTheme.Forest }, 0, 0);
        left.Controls.Add(category, 1, 0);
        left.Controls.Add(new Label { Text = "跨类搜索", Anchor = AnchorStyles.Left, AutoSize = true, ForeColor = DeskTheme.Forest }, 0, 1);
        left.Controls.Add(filter, 1, 1); left.Controls.Add(skills, 0, 2); left.SetColumnSpan(skills, 2);
        body.Controls.Add(left, 0, 0);
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.Controls.Add(title, 0, 0); right.Controls.Add(status, 0, 1); right.Controls.Add(summary, 0, 2);
        body.Controls.Add(right, 1, 0);
        Action fit = delegate {
            int width = viewport.ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
            if (width < 1) return;
            bool stacked = width < DeskTheme.Pixels(this, 570);
            body.SuspendLayout();
            body.ColumnStyles[0].Width = stacked ? 100 : 37; body.ColumnStyles[1].Width = stacked ? 0 : 63;
            int listHeight = category.PreferredHeight + filter.PreferredHeight + skills.ItemHeight * 4 + DeskTheme.Pixels(this, 16);
            int detailWidth = stacked ? width : width * 63 / 100;
            int descriptionHeight = title.GetPreferredSize(new Size(detailWidth, 0)).Height +
                status.GetPreferredSize(new Size(detailWidth, 0)).Height + summary.Font.Height * 4 + DeskTheme.Pixels(this, 18);
            body.RowStyles[0].SizeType = stacked ? SizeType.Absolute : SizeType.Percent;
            body.RowStyles[0].Height = stacked ? listHeight : 100;
            body.RowStyles[1].SizeType = stacked ? SizeType.Percent : SizeType.Absolute;
            body.RowStyles[1].Height = stacked ? 100 : 0;
            body.SetCellPosition(right, new TableLayoutPanelCellPosition(stacked ? 0 : 1, stacked ? 1 : 0));
            int minimum = stacked ? listHeight + descriptionHeight : Math.Max(listHeight, descriptionHeight);
            body.Height = Math.Max(viewport.ClientSize.Height, minimum);
            body.ResumeLayout(true);
        };
        viewport.ClientSizeChanged += delegate { fit(); };
        status.TextChanged += delegate { fit(); }; title.TextChanged += delegate { fit(); };
        Shown += delegate { fit(); };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true,
            FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 10, 0, 0) };
        actions.Controls.Add(close); actions.Controls.Add(apply); actions.Controls.Add(test);
        page.Controls.Add(actions, 0, 2);
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;

        SkillEffectTips.BindList(skills, i => ((Choice)skills.Items[i]).Name, i => ((Choice)skills.Items[i]).Ready);
        SkillEffectTips.BindLabel(title, () => skills.SelectedItem == null ? null : ((Choice)skills.SelectedItem).Name,
            () => skills.SelectedItem == null ? 0 : ((Choice)skills.SelectedItem).Current);
        SkillEffectTips.BindText(summary);
        filter.AccessibleName = "按名称或效果搜索全部追加技能";
        filter.TextChanged += delegate { FilterChoices(); };
        category.SelectedIndexChanged += delegate {
            if (filter.Text.Length > 0) filter.Clear();
            else FilterChoices();
        };
        category.SelectionChangeCommitted += delegate { if (filter.Text.Length > 0) filter.Clear(); };
        skills.SelectedIndexChanged += delegate { SelectSkill(); };
        test.Click += delegate { StartOrStop(); };
        apply.Click += delegate { ApplyChoice(); };
        worker.DoWork += (s, e) => {
            var trial = (Trial)e.Argument;
            var runner = (BackgroundWorker)s;
            try {
                e.Result = PlannerExtras.FindBest(trial.Request, trial.Initial, trial.Previous, trial.Skill, trial.Cap,
                    () => runner.CancellationPending, (level, fixedGear) => {
                        string message = "正在试算 " + trial.Skill + " Lv." + level +
                            (fixedGear ? "，先调整现有装备的装饰品…" : "，搜索可替换的装备…");
                        runner.ReportProgress(0, Tuple.Create(trial, message));
                    }, out trial.Verified, trial.FinishVerification);
            } catch (OperationCanceledException) { e.Cancel = true; }
        };
        worker.ProgressChanged += (s, e) => OnUi(delegate {
            var progress = (Tuple<Trial, string>)e.UserState;
            if (activeTrial == progress.Item1 && test.Enabled && !worker.CancellationPending) status.Text = progress.Item2;
        });
        worker.RunWorkerCompleted += (s, e) => OnUi(delegate {
            var trial = activeTrial;
            activeTrial = null;
            SetBusy(false);
            if (closeAfterSearch) { DialogResult = DialogResult.Cancel; Close(); return; }
            var c = (Choice)skills.SelectedItem;
            if (e.Error != null) status.Text = "试算中断。" + e.Error.Message;
            else if (e.Cancelled) status.Text = "已停止试算。";
            else {
                if (trial.Verified) verified.Add(c.Name);
                tested[c.Name] = (PlanResult)e.Result;
                ShowResult(c, tested[c.Name], true);
            }
        });
        FormClosing += (s, e) => {
            if (!busy) return;
            worker.CancelAsync();
            if (e.CloseReason != CloseReason.UserClosing) return;
            closeAfterSearch = true; e.Cancel = true; DialogResult = DialogResult.None;
            close.Enabled = test.Enabled = false; status.Text = "正在停止试算…";
        };
        FilterChoices();
    }

    void OnUi(Action action)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        try
        {
            // Always post: InvokeRequired can return false on a foreign thread as a handle is destroyed.
            BeginInvoke((MethodInvoker)delegate {
                if (!IsDisposed && !Disposing && IsHandleCreated) action();
            });
        }
        catch (InvalidOperationException)
        {
            // A closing owner can dispose this dialog between the handle check and BeginInvoke.
            if (!IsDisposed && !Disposing && IsHandleCreated) throw;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && worker != null && worker.IsBusy) worker.CancelAsync();
        base.Dispose(disposing);
    }

    static Button ActionButton(string text, bool primary)
    {
        var button = new Button { Text = text, AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
        DeskTheme.StyleButton(button, primary);
        return button;
    }

    void FilterChoices()
    {
        var previous = skills.SelectedItem as Choice;
        string word = filter.Text.Trim();
        string group = category.SelectedItem as string;
        var matches = choices.Where(c => word.Length == 0 ? c.Category == group : SkillEffects.Matches(c.Name, word)).ToArray();
        skills.BeginUpdate();
        skills.Items.Clear(); skills.Items.AddRange(matches);
        if (matches.Length > 0) skills.SelectedIndex = Math.Max(0, Array.IndexOf(matches, previous));
        skills.EndUpdate();
        SelectSkill();
    }

    PlanResult ReadyResult(Choice c)
    {
        return c.Ready > c.Current ? freeUpgrades[c.Name] : initial;
    }

    void SelectSkill()
    {
        var c = skills.SelectedItem as Choice;
        if (c == null)
        {
            title.Text = "没有匹配的技能"; status.Text = ""; summary.Clear(); preview = null;
            test.Enabled = false; apply.Enabled = false;
            return;
        }
        title.Text = c.Name + "　·　" + c.Category + "　当前 Lv." + c.Current + " / 上限 Lv." + c.Cap;
        PlanResult found;
        if (tested.TryGetValue(c.Name, out found)) ShowResult(c, found, true);
        else ShowResult(c, ReadyResult(c), false);
    }

    void ShowResult(Choice c, PlanResult result, bool searched)
    {
        preview = result;
        int level = Math.Min(c.Cap, PlannerExtras.Level(result, c.Name));
        bool improved = level > c.Goal;
        bool highest = verified.Contains(c.Name) || level == c.Cap;
        string label = level == c.Cap ? "已达到技能上限" : highest ? "已核对，当前条件最高可达" :
            searched ? "目前已找到" : "当前可直接采用";
        status.Text = improved ? label + "  ·  " + c.Name + " Lv." + level :
            highest ? "已核对，在保留现有目标的条件下无法再提高。" :
            searched ? "目前未找到可追加的等级。" : "可试算调整装饰品、护石和防具后的等级。";
        if (searched && !highest) status.Text += " 核对未完成，可继续核对到结束，也可随时停止。";
        test.Text = searched && !highest ? "继续核对最高等级" : "试算更高等级";
        test.Enabled = !busy && !highest;
        apply.Enabled = !busy && improved;
        summary.Text = improved ? Describe(result, c.Name) : "";
    }

    void StartOrStop()
    {
        if (busy)
        {
            worker.CancelAsync(); test.Enabled = false; status.Text = "正在停止试算…";
            return;
        }
        var c = skills.SelectedItem as Choice;
        if (c == null) return;
        if (!IsHandleCreated) CreateHandle();
        activeTrial = new Trial { Request = request, Initial = initial, Previous = preview, Skill = c.Name, Cap = c.Cap,
            FinishVerification = tested.ContainsKey(c.Name) };
        SetBusy(true);
        worker.RunWorkerAsync(activeTrial);
    }

    void SetBusy(bool value)
    {
        busy = value;
        category.Enabled = filter.Enabled = skills.Enabled = !value;
        test.Text = value ? "停止试算" : "试算更高等级";
        test.Enabled = true;
        apply.Enabled = !value && preview != null && skills.SelectedItem != null &&
            PlannerExtras.Level(preview, ((Choice)skills.SelectedItem).Name) > ((Choice)skills.SelectedItem).Goal;
    }

    void ApplyChoice()
    {
        var c = skills.SelectedItem as Choice;
        if (busy || c == null || preview == null) return;
        int level = Math.Min(c.Cap, PlannerExtras.Level(preview, c.Name));
        if (level <= c.Goal) return;
        var previous = request.Goals.FirstOrDefault(g => !g.IsSet && g.Name == c.Name);
        Added = new PlanGoal { Name = c.Name, Level = level, Required = previous == null || previous.Required };
        var goals = request.Goals.Where(g => g.IsSet || g.Name != c.Name).Concat(new[] { Added }).ToList();
        Chosen = PlanRules.Create(preview.Pieces, preview.Mounted, request.Jewels, goals);
        DialogResult = DialogResult.OK;
    }

    string Describe(PlanResult option, string selected)
    {
        var pieces = PlannerExtras.ChangedPieces(initial, option);
        var sockets = PlannerExtras.ChangedSockets(initial, option);
        var lines = new List<string> { "防具更换 " + pieces.Count(p => p <= 5) + " 件　护石更换 " + pieces.Count(p => p == 6)
            + " 件　珠子变动 " + sockets.Length + " 个孔位" };
        if (pieces.Length + sockets.Length > 0) lines.Add("");
        foreach (int p in pieces) lines.Add(Parts[p] + "　" + PieceName(initial.Pieces[p]) + " → " + PieceName(option.Pieces[p]));
        foreach (int slot in sockets) lines.Add(Parts[slot / 10] + " 第 " + (1 + slot % 10) + " 孔　" +
            JewelName(initial, slot) + " → " + JewelName(option, slot));
        var changed = initial.Skills.Keys.Union(option.Skills.Keys).Where(name => name != selected &&
            PlannerExtras.Level(initial, name) != PlannerExtras.Level(option, name)).OrderBy(name => name, StringComparer.CurrentCulture).ToArray();
        var changedSets = initial.Sets.Keys.Union(option.Sets.Keys).Where(name => Count(initial.Sets, name) != Count(option.Sets, name))
            .OrderBy(name => name, StringComparer.CurrentCulture).ToArray();
        if (changed.Length + changedSets.Length > 0)
        {
            lines.Add(""); lines.Add("其余技能与套装变化");
            foreach (string name in changed) lines.Add(name + "　Lv." + PlannerExtras.Level(option, name) + "（原 Lv." + PlannerExtras.Level(initial, name) + "）");
            foreach (string name in changedSets) lines.Add(name + "　" + Count(option.Sets, name) + " 件（原 " + Count(initial.Sets, name) + " 件）");
        }
        return string.Join(Environment.NewLine, lines);
    }

    static int Count(Dictionary<string, int> values, string name) { int count; return values.TryGetValue(name, out count) ? count : 0; }
    static string PieceName(PlanPiece piece) { return piece == null ? "空" : piece.Name; }
    string JewelName(PlanResult result, int slot)
    {
        int id; string name;
        if (!result.Mounted.TryGetValue(slot, out id)) return "空";
        return jewelNames.TryGetValue(id, out name) ? name : "#" + id;
    }
}

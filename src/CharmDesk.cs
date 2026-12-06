using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle(CharmDesk.AppName)]
[assembly: AssemblyProduct(CharmDesk.AppName)]

internal sealed class Skill { public string name { get; set; } public int level { get; set; } }
internal sealed class Socket { public string type { get; set; } public int level { get; set; } }
internal sealed class Crafted { public string name { get; set; } public int rarity { get; set; } public Skill[] skills { get; set; } }

internal partial class AppForm : Form
{
    bool initialLayoutPending = true;

    internal AppForm()
    {
        // All forms are assembled in code using 96-DPI design dimensions.
        // Defer the first scaling pass until the derived form has added its controls.
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
    }

    protected override void OnLoad(EventArgs e)
    {
        var fonts = new Dictionary<Control, Font>();
        DeskTypography.Capture(this, fonts);
        if (initialLayoutPending) {
            initialLayoutPending = false;
            minimumAt96 = MinimumSize;
            initialClientAt96 = ClientSize;
            ResumeLayout(true);
            RestoreMinimumForMonitor();
            AlignNewWindowDpi();
            bool centerOwner = StartPosition == FormStartPosition.CenterParent && Owner != null;
            var work = Screen.FromControl(centerOwner ? Owner : this).WorkingArea;
            previousWorkArea = work;
            if (WindowState == FormWindowState.Normal) {
                Size opening = SizeForWorkArea(work, StartPosition != FormStartPosition.Manual);
                int width = opening.Width, height = opening.Height;
                var origin = Location;
                if (centerOwner || StartPosition == FormStartPosition.CenterScreen) {
                    var anchor = centerOwner ? Owner.Bounds : work;
                    origin = new Point(anchor.Left + (anchor.Width - width) / 2,
                        anchor.Top + (anchor.Height - height) / 2);
                }
                Bounds = new Rectangle(Math.Max(work.Left, Math.Min(origin.X, work.Right - width)),
                    Math.Max(work.Top, Math.Min(origin.Y, work.Bottom - height)), width, height);
            }
        }
        else {
            AlignNewWindowDpi();
            CheckNewWorkArea();
        }
        DeskTypography.Apply(fonts, DeviceDpi);
        base.OnLoad(e);
    }

    const int WmSetIcon = 0x80, ImageIcon = 1, LoadShared = 0x8000;
    // The C# compiler stores /win32icon as the executable's application icon group (32512).
    static readonly IntPtr IconGroup = new IntPtr(32512);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadImage(IntPtr module, IntPtr name, uint type, int width, int height, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr which, IntPtr icon);

    protected override void CreateHandle()
    {
        base.CreateHandle();
        SetWindowIcon(0, SystemInformation.SmallIconSize);
        SetWindowIcon(1, SystemInformation.IconSize);
    }

    void SetWindowIcon(int which, Size size)
    {
        var module = Marshal.GetHINSTANCE(typeof(AppForm).Module);
        var icon = LoadImage(module, IconGroup, ImageIcon, size.Width, size.Height, LoadShared);
        if (icon != IntPtr.Zero) SendMessage(Handle, WmSetIcon, new IntPtr(which), icon);
    }
}

internal sealed class Charm
{
    public string kind { get; set; }
    public string name { get; set; }
    public int? rarity { get; set; }
    public List<Skill> skills { get; set; }
    public List<Socket> slots { get; set; }
    public bool favorite { get; set; }
    public bool equipped { get; set; }
    public List<string> warnings { get; set; }
}
internal sealed class Inventory
{
    public string exportedAt { get; set; }
    public int characterSlot { get; set; }
    public string characterName { get; set; }
    public List<Charm> talismans { get; set; }
    internal List<DecorationRow> decorations;
    internal string decorationError;
    internal bool HasDecorationInventory { get { return decorations != null && String.IsNullOrEmpty(decorationError); } }
    internal void SetDecorations(OfflineCharacter character)
    {
        decorationError = character.DecorationError;
        decorations = String.IsNullOrEmpty(decorationError) ? DecorationInventory.ForCharacter(character) : null;
    }
    internal bool showSlot;
    internal string DisplayName { get { return String.IsNullOrWhiteSpace(characterName) ? "角色 " + characterSlot : characterName; } }
    public override string ToString()
    {
        return DisplayName + (showSlot ? "（栏位 " + characterSlot + "）" : "");
    }

    internal string NameForExport(char[] invalid, int maxLength)
    {
        string value = (characterName ?? "").Trim();
        if (value.Length > maxLength)
            value = value.Substring(0, Char.IsHighSurrogate(value[maxLength - 1]) ? maxLength - 1 : maxLength);
        var safe = new string(value.Select(c => Char.IsControl(c) || c == '\ufffe' || c == '\uffff' ||
            Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray()).TrimStart('\'');
        return String.IsNullOrWhiteSpace(safe) ? "角色" + characterSlot : safe;
    }
    internal string FileLabel
    {
        get {
            string name = NameForExport(Path.GetInvalidFileNameChars(), 64);
            return String.IsNullOrWhiteSpace(characterName) ? name : name + "-栏位" + characterSlot;
        }
    }
}

internal static class CharmFiles
{
    internal static string Resource(string name)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
    }
    internal static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }; }
    internal static string[] FindSaves()
    {
        var roots = new List<string>();
        foreach (var key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam" })
        {
            try
            {
                var path = Registry.GetValue(key, "SteamPath", null) as string ?? Registry.GetValue(key, "InstallPath", null) as string;
                if (!String.IsNullOrEmpty(path)) roots.Add(path);
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
        }
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
        roots.Add(Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "Steam"));
        var files = new List<string>();
        foreach (var root in roots)
        {
            var users = Path.Combine(root, "userdata");
            if (!Directory.Exists(users)) continue;
            foreach (var user in Directory.GetDirectories(users))
            {
                var path = Path.GetFullPath(Path.Combine(user, @"2246340\remote\win64_save\data001Slot.bin"));
                if (File.Exists(path)) files.Add(path);
            }
        }
        return files.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
    }
    internal static ulong Owner(string path)
    {
        var folder = new FileInfo(path).Directory;
        while (folder != null)
        {
            if (folder.Name == "2246340" && folder.Parent != null)
            {
                uint account;
                if (UInt32.TryParse(folder.Parent.Name, out account)) return 76561197960265728UL + account;
            }
            folder = folder.Parent;
        }
        throw new InvalidDataException("请选择 Steam 的 userdata 目录内属于本机账号的 data001Slot.bin。");
    }
    internal static List<Inventory> Read(string path)
    {
        if (new FileInfo(path).Length > 128L * 1024 * 1024) throw new InvalidDataException("存档超出支持的文件大小。");
        var bytes = File.ReadAllBytes(path);
        var source = OfflineReader.Read(bytes, Owner(path));
        var serializer = Serializer();
        var skillNames = serializer.Deserialize<Dictionary<string,string>>(Resource("skills"));
        var crafted = serializer.Deserialize<Dictionary<string,Crafted>>(Resource("crafted"));
        var names = new[] { "不明护石", "史传护石", "秘史护石", "盛世护石" };
        var time = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz",CultureInfo.InvariantCulture);
        var result = new List<Inventory>();
        foreach (var character in source)
        {
            var inv = new Inventory { characterSlot = character.Slot, characterName = character.Name, exportedAt = time, talismans = new List<Charm>() };
            inv.SetDecorations(character);
            foreach (var item in character.Talismans)
            {
                var charm = new Charm { favorite = item.Favorite, equipped = item.Equipped,
                    skills = new List<Skill>(), slots = new List<Socket>(), warnings = new List<string>() };
                if (item.FreeVal0 >= 189 && item.FreeVal0 <= 192)
                {
                    int rank = item.FreeVal0 - 189;
                    charm.kind = "appraised"; charm.rarity = 5 + rank; charm.name = names[rank];
                    var values = item.Packed;
                    if (values == null || values.Length < 4) charm.warnings.Add("此护石缺少技能与孔位数据");
                    else
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            int value = values[i];
                            if (value == 0) continue;
                            string name;
                            if (value < 1000) { charm.warnings.Add("未识别的技能字段 " + value); continue; }
                            int id = value % 1000;
                            if (!skillNames.TryGetValue(id.ToString(), out name)) { name = "技能 #" + id; charm.warnings.Add("该技能的中文名称待核对"); }
                            charm.skills.Add(new Skill { name = name, level = value / 1000 });
                        }
                        int packed = values[3];
                        if (packed < 0 || packed > 9999) charm.warnings.Add("未识别的孔位字段 " + packed);
                        else
                        {
                            int[] levels = { packed / 1000, packed / 100 % 10, packed / 10 % 10 };
                            for (int i = 0; i < levels.Length; i++)
                                if (levels[i] > 0) charm.slots.Add(new Socket { level = levels[i], type = i == 0 && packed % 10 != 0 ? "weapon" : "armor" });
                        }
                    }
                }
                else
                {
                    charm.kind = "crafted";
                    Crafted known;
                    if (crafted.TryGetValue(item.FreeVal0 + "/" + item.FreeVal1, out known))
                    { charm.name = known.name; charm.rarity = known.rarity; charm.skills.AddRange(known.skills); }
                    else
                    { charm.name = "制作护石 #" + item.FreeVal0 + "（阶段 " + item.FreeVal1 + "）"; charm.warnings.Add("名称、技能及稀有度待核对"); }
                }
                inv.talismans.Add(charm);
            }
            result.Add(inv);
        }
        foreach (var group in result.GroupBy(i => i.DisplayName, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            foreach (var inv in group) inv.showSlot = !String.IsNullOrWhiteSpace(inv.characterName);
        return result;
    }

}

internal sealed class MissingDecorations : AppForm
{
    internal MissingDecorations(Inventory inventory)
    {
        if (!String.IsNullOrEmpty(inventory.decorationError))
            throw new InvalidDataException(inventory.decorationError);
        if (inventory.decorations == null)
            throw new InvalidDataException("尚未读取该角色的装饰珠清单。");

        var missing = DecorationInventory.IncludingUnowned(inventory.decorations).Where(d => d.totalCount == 0)
            .OrderBy(d => d.kind == "weapon" ? 0 : 1).ThenBy(d => d.slot)
            .ThenBy(d => d.name, StringComparer.Ordinal).ThenBy(d => d.id).ToArray();
        string character = inventory.ToString();
        Text = character + " · 未持有装饰珠";
        Font = DeskTheme.Body; AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = DeskTheme.Canvas; ForeColor = DeskTheme.Ink;
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        MinimumSize = new Size(470, 290); ClientSize = new Size(720, 465);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12), ColumnCount = 1, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); Controls.Add(layout);

        if (missing.Length == 0)
        {
            layout.Controls.Add(ListHeader.Create("未持有装饰珠", character, null, null, null), 0, 0);
            layout.Controls.Add(new Label { Text = "当前角色已持有图鉴中的全部 " + DecorationInventory.CatalogCount + " 种装饰珠。",
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Margin = Padding.Empty,
                BackColor = DeskTheme.Surface, ForeColor = DeskTheme.Forest, Font = DeskTheme.Heading }, 0, 1);
        }
        else
        {
            var search = new DeskTextBox(); var count = new Label();
            layout.Controls.Add(ListHeader.Create("未持有装饰珠", character, "搜索珠名或技能", search, count), 0, 0);

            var grid = new DataGridView { AccessibleName = "未持有装饰珠清单", Dock = DockStyle.Fill,
                ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                MultiSelect = false, RowHeadersVisible = false, Margin = Padding.Empty, Font = Font,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
            DeskTheme.StyleGrid(grid);
            string[] labels = { "装饰珠名称", "类型", "所需孔级", "技能" };
            for (int i = 0; i < labels.Length; i++)
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = labels[i], MinimumWidth = 32 });
            ListHeader.FitColumns(grid, new[] { 135, 57, 86, 0 }, new[] { 240, 78, 95, 0 });
            grid.Columns[2].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            grid.Columns[2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            SkillEffectTips.BindGrid(grid);
            layout.Controls.Add(grid, 0, 1);
            Action filter = () => {
                string query = search.Text.Trim();
                grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
                grid.Rows.Clear();
                foreach (var item in missing)
                {
                    if (item.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        item.SkillsLabel.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        int row = grid.Rows.Add(item.name, item.TypeLabel, item.slot, item.SkillsLabel);
                        if (item.skills != null) {
                            string tip = String.Join(Environment.NewLine + Environment.NewLine,
                                item.skills.Select(s => SkillEffects.AtLevel(s.name, s.level)).Where(s => s.Length > 0));
                            grid.Rows[row].Cells[0].ToolTipText = grid.Rows[row].Cells[3].ToolTipText = tip;
                        }
                    }
                }
                count.Text = query.Length == 0 ? "未持有 " + missing.Length + " 种" :
                    "匹配 " + grid.Rows.Count + " / " + missing.Length + " 种";
                ListHeader.SizeVisibleRows(grid);
            };
            search.TextChanged += (s,e) => filter(); filter();
        }
        var close = new Button { Text = "关闭", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right, DialogResult = DialogResult.Cancel };
        DeskTheme.StyleButton(close); close.Margin = new Padding(0, 8, 0, 0);
        layout.Controls.Add(close, 0, 2); CancelButton = close;
    }
}

internal sealed partial class CharmDesk : AppForm
{
    internal const string NoRating = "不评分", CustomRating = "自定义选择";
    readonly ComboBox saves = new DropdownPicker(), characters = new DropdownPicker();
    readonly SaveLocationGuide saveLocationGuide = new SaveLocationGuide();
    string characterSelectionPath;
    int? rememberedCharacterSlot;
    readonly ComboBox profiles = new DropdownPicker();
    readonly Label skillPreview = new Label();
    readonly HashSet<string> custom = new HashSet<string>();
    readonly RecommendedSkillEdits recommendedEdits = new RecommendedSkillEdits();
    readonly SkillSummary selectedSkillsPanel = new SkillSummary();
    SkillSelection recommendedSelection;
    readonly ComboBox weapons = new DropdownPicker(), styles = new DropdownPicker();
    readonly TableLayoutPanel recommendationScope = new TableLayoutPanel();
    readonly Label weaponLabel = new Label { Text = "武器", AutoSize = true, Anchor = AnchorStyles.Left };
    readonly Label styleLabel = new Label { Text = "流派", AutoSize = true, Anchor = AnchorStyles.Left };
    readonly Button adjust = new Button();
    readonly Label status = new Label();
    readonly TabControl toolTabs = new HomePages();
    readonly TableLayoutPanel shell = new TableLayoutPanel(), page = new TableLayoutPanel();
    readonly HomeArchiveDialog archive;
    readonly Label breadcrumb = new Label();
    readonly HomeRail homeRail;
    HomeActionBar actionBar;
    readonly Label charmSummary = new Label(), decorationSummary = new Label();
    const int GodCharmScore = 17, SuperCharmScore = 19;
    readonly Label godCharmCount = new Label(), superCharmCount = new Label();
    readonly Label decorationHeadline = new Label(), decorationMessage = new Label();
    readonly TableLayoutPanel decorationCard = new TableLayoutPanel();
    readonly Panel decorationMeter = new Panel();
    double decorationProgress;
    readonly Button read = new Button(), preview = new Button(), export = new Button(), browse = new Button();
    readonly Button missingDecorations = new Button(), exportDecorations = new Button();
    readonly Button openPlanner = new HomeEntryButton(false), openManualPlanner = new HomeEntryButton(true);
    const string DecorationRetry = "装饰珠库存未知。请打开左下角「当前角色」，点击「读取存档」重试。";
    HomeLanding plannerLanding;
    PlannerForm plannerSession;
    PlannerEditor manualSession;
    Inventory plannerCharacter;
    bool busy, writingFile, closeAfterExport;
    internal CharmDesk(bool detectSaves = true)
    {
        Text = AppName; Font = DeskTheme.Body;
        BackColor = DeskTheme.Canvas; ForeColor = DeskTheme.Ink;
        ClientSize = new Size(1120, 710); MinimumSize = new Size(560, 500); StartPosition = FormStartPosition.CenterScreen;
        shell.Dock = DockStyle.Fill; shell.ColumnCount = 2; shell.RowCount = 1; shell.Margin = Padding.Empty;
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 188));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(shell);
        page.Dock = DockStyle.Fill; page.ColumnCount = 1; page.RowCount = 3;
        page.Margin = Padding.Empty; page.Padding = new Padding(28, 18, 28, 15);
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        shell.Controls.Add(page, 1, 0);
        var header = new TableLayoutPanel {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty,
            Padding = new Padding(0, 0, 0, 9),
            BackColor = DeskTheme.Canvas,
            ForeColor = DeskTheme.Forest
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); page.Controls.Add(header, 0, 0);
        header.Paint += (s,e) => { using (var pen = new Pen(DeskTheme.Border))
            e.Graphics.DrawLine(pen, 0, header.Height-1, header.Width, header.Height-1); };
        breadcrumb.AutoSize = true; breadcrumb.Dock = DockStyle.Top; breadcrumb.TextAlign = ContentAlignment.MiddleLeft;
        breadcrumb.Font = DeskTheme.Caption; breadcrumb.ForeColor = DeskTheme.Muted;
        breadcrumb.Margin = new Padding(0, 4, 0, 4); Add(header, breadcrumb);
        foreach (var picker in new[] { saves, characters }) {
            picker.Name = picker == saves ? "saves" : "characters";
            picker.AccessibleName = picker == saves ? "Steam 存档" : "角色清单";
            picker.DropDownStyle = ComboBoxStyle.DropDownList;
            picker.Dock = DockStyle.Top; picker.Margin = Padding.Empty;
            picker.ForeColor = DeskTheme.Ink; picker.BackColor = DeskTheme.Surface;
            WeaponThumbnails.ConfigureTextPicker(picker);
        }
        browse.Name = "browse"; read.Name = "read";
        SetButton(browse, "选择文件…", Choose, false);
        SetButton(read, "读取存档", async () => await LoadSave(), true);
        archive = new HomeArchiveDialog(saves, characters, browse, read, saveLocationGuide);
        Disposed += (s,e) => { archive.Dispose(); saveLocationGuide.Dispose(); };
        status.AutoSize = true; status.Dock = DockStyle.Top; status.UseMnemonic = false; status.Font = DeskTheme.Caption;
        status.Margin = new Padding(0, 6, 0, 0);
        status.Visible = false; Add(header, status);

        toolTabs.Name = "toolTabs"; toolTabs.AccessibleName = "工具选择"; toolTabs.Dock = DockStyle.Fill;
        toolTabs.Margin = Padding.Empty; page.Controls.Add(toolTabs, 0, 1);
        var charmTab = new TabPage("护石仓库") { Padding = new Padding(14, 13, 14, 8), BackColor = DeskTheme.Surface };
        var decorationTab = new TabPage("装饰珠仓库") { Padding = new Padding(14, 13, 14, 8), BackColor = DeskTheme.Surface };
        var plannerTab = new TabPage("配装器") { Padding = Padding.Empty, BackColor = DeskTheme.Canvas };
        toolTabs.TabPages.AddRange(new[] { charmTab, decorationTab, plannerTab });
        homeRail = new HomeRail(toolTabs, ShowArchive);
        shell.Controls.Add(homeRail, 0, 0);
        Resize += (s,e) => FitHomeWidth();
        DpiChanged += (s,e) => BeginInvoke((Action)(() => {
            if (!IsDisposed) { FitHomeWidth(); UpdateSkillHeadingFont(); }
        }));
        FontChanged += (s,e) => FitHomeWidth();
        Load += (s,e) => FitHomeWidth();
        BuildPlannerEntries(plannerTab);
        Disposed += (s,e) => ClosePlannerSession();
        toolTabs.SelectedIndex = 2;
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        charmTab.Controls.Add(scroll);
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); scroll.Controls.Add(grid);
        // Wrapping skills can change the grid height during a scrollbar layout pass.
        // Publish the final height after that pass so Windows updates the entire scroll range.
        bool scrollUpdatePending = false;
        grid.SizeChanged += (s,e) => {
            if (!scroll.IsHandleCreated) { scroll.AutoScrollMinSize = new Size(0, grid.Height); return; }
            if (scrollUpdatePending) return;
            scrollUpdatePending = true;
            scroll.BeginInvoke((Action)(() => {
                scrollUpdatePending = false;
                if (scroll.IsDisposed) return;
                scroll.AutoScrollMinSize = new Size(0, grid.Height);
                scroll.PerformLayout();
            }));
        };
        Add(grid, BuildCharmTierCards());
        charmSummary.AutoSize = true; charmSummary.Margin = new Padding(0, 3, 0, 8);
        charmSummary.ForeColor = DeskTheme.Muted; Add(grid, charmSummary);
        BuildDecorationCard(decorationTab);
        const string profileLabel = "评分方式（选择有效技能）";
        var ratingHeader = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true, Margin = Padding.Empty };
        ratingHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ratingHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ratingHeader.Controls.Add(new Label { Text = "评分方式", AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty, Font = DeskTheme.Heading }, 0, 0);
        var help = new Button { Name = "ratingHelp", AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Right };
        SetButton(help, RatingHelp.Caption, () => {
            using (var dialog = new RatingHelp())
                dialog.ShowDialog(this);
        }, false);
        help.Font = DeskTheme.Caption; help.Padding = new Padding(6, 0, 6, 0); help.Margin = Padding.Empty;
        ratingHeader.Controls.Add(help, 1, 0);
        Add(grid, ratingHeader);
        profiles.Name = "profiles"; profiles.AccessibleName = profileLabel;
        profiles.DropDownStyle = ComboBoxStyle.DropDownList; profiles.Dock = DockStyle.Top; profiles.Margin = new Padding(0, 4, 0, 6);
        WeaponThumbnails.ConfigureTextPicker(profiles);
        profiles.Items.Add(NoRating); profiles.Items.Add(Recommendations.Mode); profiles.Items.Add(CustomRating);
        Add(grid, profiles);

        recommendationScope.ColumnCount = 4; recommendationScope.Dock = DockStyle.Top;
        recommendationScope.AutoSize = true; recommendationScope.Margin = Padding.Empty;
        recommendationScope.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        recommendationScope.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        recommendationScope.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        recommendationScope.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        weapons.DropDownStyle = ComboBoxStyle.DropDownList;
        WeaponThumbnails.ConfigureWeaponPicker(weapons);
        weapons.Items.Add(BuildFit.AllWeapons);
        weapons.Items.AddRange(BuildFit.Weapons);
        weapons.Dock = DockStyle.Top; weapons.Name = "weapons"; weapons.AccessibleName = "推荐武器";
        styles.DropDownStyle = ComboBoxStyle.DropDownList; styles.Dock = DockStyle.Top;
        styles.Name = "styles"; styles.AccessibleName = "推荐流派";
        WeaponThumbnails.ConfigureTextPicker(styles);
        recommendationScope.Controls.Add(weaponLabel, 0, 0);
        recommendationScope.Controls.Add(weapons, 1, 0);
        recommendationScope.Controls.Add(styleLabel, 2, 0);
        recommendationScope.Controls.Add(styles, 3, 0);
        weaponLabel.Margin = new Padding(0, 0, 8, 0); styleLabel.Margin = new Padding(14, 0, 8, 0);
        weapons.Margin = styles.Margin = Padding.Empty;
        Add(grid, recommendationScope);
        var skillHeader = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        skillHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        skillHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        skillPreview.AutoSize = true; skillPreview.Anchor = AnchorStyles.Left; skillPreview.Margin = Padding.Empty; skillPreview.ForeColor = DeskTheme.Muted;
        skillHeader.Controls.Add(skillPreview, 0, 0);
        SetButton(adjust, "编辑技能", AdjustSkills, false);
        adjust.Name = "editSkills"; adjust.Margin = Padding.Empty; skillHeader.Controls.Add(adjust, 1, 0); Add(grid, skillHeader);
        Add(grid, selectedSkillsPanel);
        weapons.SelectedIndex = 0;
        PopulateStyles();
        profiles.SelectedIndex = 0;
        profiles.SelectedIndexChanged += (s,e) => RefreshRating();
        weapons.SelectedIndexChanged += (s,e) => { PopulateStyles(); RefreshRecommendedSelection(); };
        styles.SelectedIndexChanged += (s,e) => { if (!rebuildingStyles) RefreshRecommendedSelection(); };
        RefreshRecommendedSelection();
        SetButton(preview, "查看护石", async () => {
            try { await ShowPreview(); }
            catch (Exception error) { if (!IsDisposed) MessageBox.Show(this, error.Message, Text); }
        }, true);
        SetButton(export, "导出护石 Excel", async () => await SaveExcel(false), false);
        SetButton(missingDecorations, "查看未持有装饰珠", () => {
            using (var dialog = new MissingDecorations((Inventory)characters.SelectedItem)) dialog.ShowDialog(this);
        }, true);
        SetButton(exportDecorations, "导出装饰珠 Excel", async () => await SaveExcel(true), false);
        actionBar = new HomeActionBar(new[] { export, exportDecorations }, new[] { preview, missingDecorations });
        page.Controls.Add(actionBar,0,2);
        toolTabs.SelectedIndexChanged += (s,e) => UpdateToolButtons();
        UpdateToolButtons();
        characters.SelectedIndexChanged += (s,e) => { SetStatus(""); UpdateCharacterSummary(); UpdateState(); };
        UpdateCharacterSummary();
        UpdateState();
        HandleCreated += (s,e) => { if (characters.SelectedItem != null) UpdateCharmHighlights(); };
        if (detectSaves)
        {
            string[] detected;
            try { detected = CharmFiles.FindSaves(); } catch { detected = new string[0]; }
            saves.Items.AddRange(detected); if (detected.Length > 0) saves.SelectedIndex = 0;
            Shown += async (s,e) => await LoadSave();
        }
        saves.SelectedIndexChanged += async (s,e) => await LoadSave();
        FormClosing += (s,e) => {
            if (!writingFile || e.CloseReason != CloseReason.UserClosing) return;
            closeAfterExport = e.Cancel = true;
            SetStatus("正在写入 Excel，保存完成后将关闭窗口。");
        };
    }
    static void Add(TableLayoutPanel grid, Control control)
    { int row = grid.RowCount++; grid.RowStyles.Add(new RowStyle(SizeType.AutoSize)); grid.Controls.Add(control, 0, row); }


    TableLayoutPanel BuildCharmTierCards()
    {
        var charmTiers = new TableLayoutPanel {
            AccessibleName = "武器与流派推荐护石分档", AutoSize = true, ColumnCount = 2, RowCount = 1,
            Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 4)
        };
        charmTiers.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        charmTiers.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        charmTiers.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        charmTiers.Controls.Add(BuildCharmTier("神护石", GodCharmScore + "～" + (SuperCharmScore - 1) + " 分",
            godCharmCount, DeskTheme.Tint, DeskTheme.Forest, new Padding(0, 0, 5, 0)), 0, 0);
        charmTiers.Controls.Add(BuildCharmTier("超神护石", SuperCharmScore + " 分及以上",
            superCharmCount, DeskTheme.GoldTint, DeskTheme.Gold, new Padding(5, 0, 0, 0)), 1, 0);
        return charmTiers;
    }

    TableLayoutPanel BuildCharmTier(string title, string criterion, Label count, Color background, Color accent, Padding margin)
    {
        var card = new TableLayoutPanel {
            ColumnCount = 2, RowCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = margin,
            Padding = new Padding(14, 9, 14, 9), BackColor = background
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        card.Controls.Add(new Label { Text = title, AutoSize = true, Margin = Padding.Empty, ForeColor = accent, Font = DeskTheme.Heading }, 0, 0);
        card.Controls.Add(new Label { Text = criterion, AutoSize = true, Margin = new Padding(0, 2, 0, 0), ForeColor = accent, Font = DeskTheme.Caption }, 0, 1);
        count.AccessibleName = title + "数量";
        count.AutoSize = true;
        count.Anchor = AnchorStyles.Right;
        count.Font = DeskTheme.Stat;
        count.ForeColor = accent;
        count.Margin = new Padding(5, 0, 0, 0);
        card.Controls.Add(count, 1, 0); card.SetRowSpan(count, 2);
        return card;
    }

    void UpdateCharmHighlights()
    {
        var inventory = characters.SelectedItem as Inventory;
        if (inventory == null)
        {
            godCharmCount.Text = superCharmCount.Text = "—";
            charmSummary.Text = "";
            return;
        }

        UpdateCharmSummary(inventory);
        if (!IsHandleCreated) return;
        var selection = recommendedSelection;
        bool allWeapons = SelectedWeapon == BuildFit.AllWeapons;
        godCharmCount.Text = superCharmCount.Text = "…";
        Task.Run(() => {
            InventoryRow[] rows = null;
            try { rows = InventoryRow.Create(inventory, null, selection.Targets, allWeapons); }
            catch (Exception error) { System.Diagnostics.Debug.WriteLine(error); }
            // The window can close while scoring a previously selected scope.
            try { BeginInvoke((Action)(() => DisplayCharmHighlights(inventory, selection, rows))); }
            catch (InvalidOperationException error) { System.Diagnostics.Debug.WriteLine(error); }
        });
    }

    void DisplayCharmHighlights(Inventory inventory, SkillSelection selection, InventoryRow[] rows)
    {
        if (IsDisposed || Disposing || !ReferenceEquals(inventory, characters.SelectedItem) ||
            !ReferenceEquals(selection, recommendedSelection)) return;
        if (rows == null)
        {
            godCharmCount.Text = superCharmCount.Text = "—";
            UpdateCharmSummary(inventory, "护石分档暂时无法计算");
            return;
        }

        godCharmCount.Text = rows.Count(row => row.Score >= GodCharmScore && row.Score < SuperCharmScore) + " 枚";
        superCharmCount.Text = rows.Count(row => row.Score >= SuperCharmScore) + " 枚";
        int unrated = rows.Count(row => !row.Score.HasValue);
        if (unrated > 0) UpdateCharmSummary(inventory, "待核对 " + unrated + " 枚");
    }

    void BuildPlannerEntries(TabPage page)
    {
        openPlanner.Name = "openPlanner";
        SetButton(openPlanner, "按技能搜索配装", () => {
            var inventory = characters.SelectedItem as Inventory;
            if (!UsePlannerCharacter(inventory)) return;
            if (plannerSession == null || plannerSession.IsDisposed)
            {
                plannerSession = new PlannerForm(inventory == null ? null : inventory.talismans,
                    inventory == null ? null : inventory.decorations);
                if (inventory != null) plannerSession.Text += " · " + inventory.DisplayName;
            }
            plannerSession.ShowDialog(this);
        }, true);
        openManualPlanner.Name = "openManualPlanner";
        SetButton(openManualPlanner, "自定义手动配装", () => {
            var inventory = characters.SelectedItem as Inventory;
            if (!UsePlannerCharacter(inventory)) return;
            if (manualSession == null || manualSession.IsDisposed) {
                var request = PlanRules.MakeRequest(inventory == null ? null : inventory.talismans,
                    inventory == null ? null : inventory.decorations);
                manualSession = new PlannerEditor(request);
                manualSession.Text += inventory == null ? " · 图鉴试配" : " · " + inventory.DisplayName;
            }
            manualSession.ShowDialog(this);
        }, true);
        plannerLanding = new HomeLanding(openPlanner, openManualPlanner);
        page.Controls.Add(plannerLanding);
    }

    void ClosePlannerSession()
    {
        if (plannerSession != null) plannerSession.Dispose();
        if (manualSession != null) manualSession.Dispose();
        plannerSession = null;
        manualSession = null;
        plannerCharacter = null;
    }

    bool UsePlannerCharacter(Inventory inventory)
    {
        if (plannerCharacter != inventory || (inventory != null && !inventory.HasDecorationInventory)) {
            ClosePlannerSession();
            plannerCharacter = inventory;
        }
        return inventory == null || inventory.HasDecorationInventory;
    }

    void BuildDecorationCard(TabPage page)
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        page.Controls.Add(scroll);
        decorationCard.ColumnCount = 1;
        decorationCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        decorationCard.Dock = DockStyle.Top;
        decorationCard.AutoSize = true;
        decorationCard.Padding = new Padding(20, 17, 20, 18);
        decorationCard.BackColor = DeskTheme.Tint;
        Add(decorationCard, new Label {
            Text = "装饰珠图鉴", AutoSize = true, ForeColor = DeskTheme.Forest,
            Font = DeskTheme.Heading, Margin = Padding.Empty
        });

        decorationHeadline.AutoSize = true;
        decorationHeadline.ForeColor = DeskTheme.Forest;
        decorationHeadline.Font = DeskTheme.Stat;
        decorationHeadline.Margin = new Padding(0, 7, 0, 0);
        Add(decorationCard, decorationHeadline);

        decorationMeter.AccessibleRole = AccessibleRole.ProgressBar;
        decorationMeter.AccessibleName = "装饰珠收集进度";
        decorationMeter.Dock = DockStyle.Top;
        decorationMeter.Height = 8;
        decorationMeter.Margin = new Padding(0, 10, 0, 10);
        decorationMeter.BackColor = SystemInformation.HighContrast ? SystemColors.Window : DeskTheme.Border;
        decorationMeter.Paint += (s,e) => {
            int width = (int)Math.Round(decorationMeter.ClientSize.Width * decorationProgress);
            using (var brush = new SolidBrush(DeskTheme.Accent))
                e.Graphics.FillRectangle(brush, 0, 0, width, decorationMeter.ClientSize.Height);
        };
        Add(decorationCard, decorationMeter);

        decorationSummary.AutoSize = true; decorationSummary.ForeColor = DeskTheme.Forest;
        decorationSummary.Margin = Padding.Empty;
        Add(decorationCard, decorationSummary);
        decorationCard.Visible = false;
        scroll.Controls.Add(decorationCard);

        decorationMessage.AutoSize = true;
        decorationMessage.Dock = DockStyle.Top;
        decorationMessage.Padding = new Padding(16, 14, 16, 14);
        decorationMessage.ForeColor = DeskTheme.Forest; decorationMessage.BackColor = DeskTheme.Tint;
        decorationMessage.Text = "读取存档并选择角色后，可查看装饰珠收集进度。";
        scroll.Controls.Add(decorationMessage);
    }

    void UpdateToolButtons()
    {
        bool charms = toolTabs.SelectedIndex <= 0;
        preview.Visible = export.Visible = charms;
        missingDecorations.Visible = exportDecorations.Visible = toolTabs.SelectedIndex == 1;
        bool planner = toolTabs.SelectedIndex == 2;
        homeRail.MarkPage(toolTabs.SelectedIndex);
        actionBar.Visible = !planner;
        if (toolTabs.SelectedTab != null) breadcrumb.Text = "本机工具   /   " + toolTabs.SelectedTab.Text;
    }
    void ShowArchive()
    {
        UpdateState();
        archive.MatchOwnerFont(this);
        status.Visible = false;
        try { archive.ShowDialog(this); }
        finally {
            status.Visible = status.Text.Length > 0;
            homeRail.FocusProfile();
        }
    }
    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (toolTabs.Enabled && (keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.Shift | Keys.Tab)))
        {
            int count = toolTabs.TabCount;
            int direction = (keyData & Keys.Shift) == 0 ? 1 : -1;
            toolTabs.SelectedIndex = (toolTabs.SelectedIndex + count + direction) % count;
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }
    void FitHomeWidth()
    {
        if (!IsHandleCreated || homeRail == null) return;
        int scaleWidth = DeskTheme.Pixels(this, 100);
        Func<int,int> px = n => (int)Math.Round(n * scaleWidth / 100f);
        int logicalWidth = ClientSize.Width * 100 / Math.Max(1,scaleWidth);
        int rail = logicalWidth < 700 ? 107 : logicalWidth < 925 ? 151 : 188;
        int inset = logicalWidth < 700 ? 10 : logicalWidth < 925 ? 18 : 28;
        shell.ColumnStyles[0].Width = px(rail);
        page.Padding = new Padding(px(inset), px(logicalWidth < 700 ? 10 : 16), px(inset), px(12));
    }
    void SetStatus(string message)
    {
        status.Text = message;
        status.Visible = message.Length > 0 && !archive.Visible;
    }
    void UpdateCharacterSummary()
    {
        var inv = characters.SelectedItem as Inventory;
        homeRail.UpdateCharacter(inv);
        bool canPlan = UsePlannerCharacter(inv);
        openPlanner.AccessibleDescription = canPlan ? "选择目标技能，自动搜索配装。可锁定指定防具或护石。" : DecorationRetry;
        openManualPlanner.AccessibleDescription = canPlan ? "逐件选装备、装珠，查看技能与套装效果。" : DecorationRetry;
        plannerLanding.SetInventoryHint(inv == null ? "图鉴试配，不计入角色护石和装饰珠。" :
            canPlan ? "用当前角色持有的护石与装饰珠搭配装备。" : "该角色的护石已读取，装饰珠库存未知。");
        UpdateCharmHighlights();
        archive.SetStatus(canPlan ? "" : "装饰珠库存未知，请点击「读取存档」重试。");
        int total = inv == null ? 0 : DecorationInventory.CatalogCount;
        if (inv == null || !canPlan || total == 0)
        {
            decorationCard.Visible = false;
            decorationHeadline.Text = decorationSummary.Text = decorationMeter.AccessibleDescription = "";
            decorationMessage.Text = inv == null ? "读取存档并选择角色后，可查看装饰珠收集进度。" :
                !canPlan ? DecorationRetry + (String.IsNullOrEmpty(inv.decorationError) ? "" : Environment.NewLine + inv.decorationError) :
                "装饰珠图鉴暂不可用。";
            decorationMessage.Visible = true;
            return;
        }
        int missing = DecorationInventory.IncludingUnowned(inv.decorations.Where(row => row.totalCount > 0))
            .Count(row => row.totalCount == 0);
        decorationProgress = (double)(total - missing) / total;
        double percent = missing == 0 ? 100 : Math.Min(99.9, decorationProgress * 100);
        string progressText = percent.ToString("0.#", CultureInfo.InvariantCulture) + "%";
        decorationHeadline.Text = "已收集 " + progressText + " 的装饰珠";
        decorationMeter.AccessibleDescription = progressText;
        decorationMeter.Invalidate();
        decorationSummary.Text = String.Format("图鉴共 {0} 种　·　已持有 {1} 种　·　未持有 {2} 种",
            total, total - missing, missing);
        decorationMessage.Text = "";
        decorationMessage.Visible = false;
        decorationCard.Visible = true;
    }
    void UpdateCharmSummary(Inventory inventory, string ratingStatus = "")
    {
        int appraised = inventory.talismans.Count(c => c.kind == "appraised");
        charmSummary.Text = String.Format("共 {0} 枚　·　鉴定 {1} 枚　·　制作 {2} 枚　·　收藏 {3} 枚",
            inventory.talismans.Count, appraised, inventory.talismans.Count - appraised,
            inventory.talismans.Count(c => c.favorite)) + (ratingStatus.Length > 0 ? "　·　" + ratingStatus : "");
    }
    string Profile { get { return profiles.SelectedItem as string ?? NoRating; } }
    string SelectedWeapon { get { return (string)weapons.SelectedItem ?? BuildFit.AllWeapons; } }
    string SelectedStyle { get { return (string)styles.SelectedItem ?? Recommendations.AllStyles; } }
    SkillSelection Preset { get { return Profile == Recommendations.Mode ? recommendedSelection : null; } }
    bool rebuildingStyles;
    void PopulateStyles()
    {
        rebuildingStyles = true;
        styles.BeginUpdate();
        try
        {
            styles.Items.Clear();
            styles.Items.AddRange(Recommendations.StylesForWeapon(SelectedWeapon));
            styles.SelectedIndex = 0;
        }
        finally { styles.EndUpdate(); rebuildingStyles = false; }
    }
    void RefreshRecommendedSelection()
    {
        recommendedSelection = recommendedEdits.ForScope(SelectedWeapon, SelectedStyle);
        RefreshRating();
        UpdateCharmHighlights();
    }
    void RefreshRating()
    {
        string mode = Profile;
        bool hasPreset = mode == Recommendations.Mode;
        recommendationScope.Visible = hasPreset;
        adjust.Visible = hasPreset || mode == CustomRating;
        selectedSkillsPanel.Visible = hasPreset || mode == CustomRating;
        selectedSkillsPanel.AccessibleName = hasPreset ? "所选武器与流派的有效技能" : "已选技能";
        DisplaySkills();
    }
    void DisplaySkills()
    {
        UpdateSkillHeadingFont();
        if (Profile == NoRating)
        {
            skillPreview.ForeColor = DeskTheme.Muted;
            skillPreview.Text = "仅列出护石，不计算分数。";
            UpdateState();
            return;
        }
        var preset = Preset;
        var names = preset == null ? custom.OrderBy(name => name, StringComparer.CurrentCulture).ToArray() : preset.DefaultSkills;
        skillPreview.ForeColor = DeskTheme.Forest;
        skillPreview.Text = (preset == null ? "已选技能" : "有效技能") + "  ·  " + names.Length + " 项"
            + (preset != null && preset.IsEdited ? " · 已编辑" : "");
        selectedSkillsPanel.SetSkills(names, preset == null ? "点击「编辑技能」选择参与评分的技能。" : "当前仅计算孔位分。");
        UpdateState();
    }

    void UpdateSkillHeadingFont()
    {
        skillPreview.Font = DeskTheme.FontFor(this, Profile == NoRating ? DeskTheme.Body : DeskTheme.Heading);
    }

    void AdjustSkills()
    {
        bool recommended = Profile == Recommendations.Mode;
        if (!recommended && Profile != CustomRating) return;
        string weapon = SelectedWeapon, style = SelectedStyle;
        string scope = recommended ? Recommendations.ScopeLabel(weapon, style) : CustomRating;
        var initial = recommended ? recommendedSelection.DefaultSkills : custom.ToArray();
        var defaults = recommended ? Recommendations.ForScope(weapon, style)
            .SelectMany(target => target.skills.Keys).Distinct().ToArray() : null;
        using (var picker = new SkillPicker(scope, SkillCatalog.Skills, initial, defaults))
        {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            if (recommended)
            {
                recommendedEdits.Apply(weapon, style, picker.SelectedSkills, picker.RestoredDefaults);
                RefreshRecommendedSelection();
            }
            else
            {
                custom.Clear();
                custom.UnionWith(picker.SelectedSkills);
                DisplaySkills();
            }
        }
    }
    BuildTarget[] SelectedTargets()
    {
        var preset = Preset;
        return preset == null ? null : preset.Targets;
    }
    void SetButton(Button button, string text, Action action, bool primary)
    {
        button.Text = text; button.AutoSize = true; button.AutoSizeMode = AutoSizeMode.GrowAndShrink; button.Padding = new Padding(10, 3, 10, 3);
        DeskTheme.StyleButton(button, primary);
        button.Click += (s,e) => { try { action(); } catch (Exception error) { MessageBox.Show(this, error.Message, Text); } };
    }
    void Choose()
    {
        using (var box = new OpenFileDialog { Title = "选择 Steam userdata 下的荒野角色存档", Filter = "荒野角色存档|data001Slot.bin" })
        {
            if (box.ShowDialog(archive) != DialogResult.OK) return;
            if (!saves.Items.Contains(box.FileName)) saves.Items.Add(box.FileName);
            saves.SelectedItem = box.FileName;
        }
    }
    async Task LoadSave()
    {
        string path = saves.SelectedItem as string;
        if (busy) return;
        var current = characters.SelectedItem as Inventory;
        if (!String.Equals(path, characterSelectionPath, StringComparison.OrdinalIgnoreCase))
            rememberedCharacterSlot = null;
        else if (current != null)
            rememberedCharacterSlot = current.characterSlot;
        characterSelectionPath = path;
        busy = true; characters.Items.Clear(); UpdateCharacterSummary(); UpdateState();
        try
        {
            if (path == null) {
                archive.SetStatus("尚未找到本机 Steam 存档，请点「选择文件」。");
                SetStatus("尚未找到本机 Steam 存档，请从左下角「当前角色」选择存档。"); return;
            }
            SetStatus(""); archive.SetStatus("正在读取护石和装饰珠…");
            var list = await Task.Run(() => CharmFiles.Read(path));
            if (list.Count == 0) {
                rememberedCharacterSlot = null;
                archive.SetStatus("这个存档里没有已建立的角色。");
                SetStatus("存档中没有角色，请从左下角「当前角色」选择存档。"); return;
            }
            var next = list.FirstOrDefault(item => item.characterSlot == rememberedCharacterSlot) ?? list[0];
            characters.Items.AddRange(list.ToArray());
            archive.SetStatus("");
            characters.SelectedItem = next;
        }
        catch (Exception e) {
            archive.SetStatus("读取失败：" + e.Message);
            SetStatus("存档读取失败，请从左下角「当前角色」查看详情。");
        }
        finally { busy = false; UpdateState(); }
    }
    void UpdateState()
    {
        var inv = characters.SelectedItem as Inventory;
        bool ready = !busy && !writingFile;
        preview.Enabled = export.Enabled = ready && inv != null && (Profile != CustomRating || custom.Count > 0);
        missingDecorations.Enabled = exportDecorations.Enabled = ready && inv != null && inv.HasDecorationInventory;
        openPlanner.Enabled = openManualPlanner.Enabled = ready && (inv == null || inv.HasDecorationInventory);
        saves.Enabled = browse.Enabled = characters.Enabled = ready; read.Enabled = ready && saves.SelectedIndex >= 0;
        homeRail.Enabled = toolTabs.Enabled = profiles.Enabled = recommendationScope.Enabled = selectedSkillsPanel.Enabled = ready;
        styles.Enabled = ready && SelectedWeapon != BuildFit.AllWeapons;
        adjust.Enabled = ready && (Preset != null || Profile == CustomRating);
    }
    async Task ShowPreview()
    {
        var inventory = (Inventory)characters.SelectedItem;
        string mode = Profile, weapon = SelectedWeapon, style = SelectedStyle;
        bool recommended = mode == Recommendations.Mode;
        var selected = mode == CustomRating ? new HashSet<string>(custom) : null;
        var builds = SelectedTargets();
        bool allWeapons = recommended && weapon == BuildFit.AllWeapons;
        busy = true;
        UpdateState();
        SetStatus("正在整理护石清单…");
        try
        {
            var rows = await Task.Run(() => InventoryRow.Create(inventory, selected, builds, allWeapons));
            if (IsDisposed || Disposing) return;
            SetStatus("已读取 " + rows.Length + " 枚护石。");
            string label = recommended ? Recommendations.ScopeLabel(weapon, style) : mode;
            using (var window = new CharmPreview(inventory, label, mode != NoRating, recommended, allWeapons, rows))
                window.ShowDialog(this);
        }
        finally
        {
            busy = false;
            if (!IsDisposed && !Disposing) { SetStatus(""); UpdateState(); }
        }
    }

    async Task SaveExcel(bool decorationsOnly)
    {
        try { await SaveInventoryExcel(decorationsOnly); }
        catch (Exception error) { closeAfterExport = false; if (!IsDisposed) MessageBox.Show(this, error.Message, Text); }
    }
    async Task SaveInventoryExcel(bool decorationsOnly)
    {
        var inventory = (Inventory)characters.SelectedItem;
        if (decorationsOnly && !String.IsNullOrEmpty(inventory.decorationError))
            throw new InvalidDataException(inventory.decorationError);
        string content = decorationsOnly ? "装饰珠" : "护石";
        using (var dialog = new SaveFileDialog {
            Title = "保存" + content + " Excel 清单", Filter = "Excel 工作簿 (*.xlsx)|*.xlsx",
            DefaultExt = "xlsx", AddExtension = true,
            FileName = "荒野" + content + "-" + inventory.FileLabel + "-" +
                (!decorationsOnly && Profile == Recommendations.Mode ? SelectedWeapon + "-" + SelectedStyle + "-" : "") + DateTime.Now.ToString("yyyyMMdd-HHmmss")
        })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            string mode = Profile, weapon = SelectedWeapon, style = SelectedStyle, path = dialog.FileName;
            string sourcePath = characterSelectionPath;
            var selected = new HashSet<string>(custom);
            var builds = SelectedTargets();
            writingFile = true;
            UpdateState();
            SetStatus("正在生成 Excel…");
            try
            {
                await Task.Run(() => {
                    if (decorationsOnly) ExcelExport.SaveDecorations(path, inventory, sourcePath);
                    else if (builds != null) ExcelExport.SaveTargets(path, inventory, weapon, style, builds, sourcePath);
                    else if (mode == CustomRating) ExcelExport.Save(path, inventory, CustomRating, selected, sourcePath);
                    else ExcelExport.Save(path, inventory, sourcePath);
                });
            }
            finally { writingFile = false; SetStatus(""); UpdateState(); }
            SetStatus("已保存：" + path);
            if (closeAfterExport) Close();
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && String.Equals(args[0], "--export", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length != 3) {
                Console.Error.WriteLine("用法：--export <存档文件> <输出目录>");
                return 2;
            }
            try {
                foreach (var inv in CharmFiles.Read(args[1]))
                    ExcelExport.Save(Path.Combine(args[2], "我的护石-" + inv.FileLabel + ".xlsx"), inv, args[1]);
                return 0;
            }
            catch (Exception error) {
                Console.Error.WriteLine("导出失败：" + error.Message);
                return 1;
            }
        }
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new CharmDesk()); return 0;
    }
}

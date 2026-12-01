using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class SkillEffectsAudit
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static void CheckDescriptions()
    {
        foreach (string skill in PlannerCatalog.SkillCaps.Keys.Concat(PlannerCatalog.SetThresholds.Keys))
        {
            var text = SkillEffects.Describe(skill, 0);
            Check(!string.IsNullOrEmpty(text) && text.Contains(skill) && text.Length > skill.Length,
                "Missing skill text for " + skill);
        }
        string constitution = SkillEffects.Describe("体术", 0).Replace('％', '%');
        for (int level = 1; level <= 5; level++)
            Check(constitution.Contains((level * 10) + "%"), "Missing Constitution effect for level " + level);
        string series = SkillEffects.Describe("冻峰龙之反叛", 0).Replace(" ", "");
        Check(series.Contains("2件") && series.Contains("4件") && series.Contains("攻击"),
            "Jin Dahaad series should list both armor thresholds and their effects");
        string group = SkillEffects.Describe("霸主之魂", 0).Replace(" ", "");
        Check(group.Contains("3件") && (group.Contains("致命") || group.Contains("力尽")),
            "Lord's Soul should list its three-piece activation and the lethal damage effect");
        Check(SkillEffects.Describe("冻峰龙之反叛", 1).Contains("尚未触发") &&
            SkillEffects.Describe("冻峰龙之反叛", 3).Contains("▶ 2 件"), "Incorrect active tier before or between thresholds");
        Check(SkillEffects.Matches("体术", "固定耐力") && SkillEffects.Matches("攻击", "基础攻击力+5") &&
            SkillEffects.Matches("冻峰龙之反叛", "束缚反攻") && SkillEffects.Matches("霸主之魂", "致命伤害") &&
            !SkillEffects.Matches("体术", "束缚反攻"), "Cannot discover skills by effect, level text or activated skill name");

        const string joined = "火属性攻击强化 Lv3、攻击 Lv1";
        Check(SkillEffects.NameAt(joined, joined.IndexOf("攻击", StringComparison.Ordinal)) == "火属性攻击强化",
            "Overlapping skill names should resolve to the longer name");
        Check(SkillEffects.NameAt(joined, joined.LastIndexOf("攻击", StringComparison.Ordinal)) == "攻击",
            "A separate Attack Boost following a longer name should resolve independently");
        Check(string.IsNullOrEmpty(SkillEffects.NameAt(joined, joined.IndexOf('、'))) &&
            string.IsNullOrEmpty(SkillEffects.NameAt(joined, -1)) &&
            string.IsNullOrEmpty(SkillEffects.NameAt(joined, joined.Length)), "Out-of-range or punctuation produced a tip");
        Check(string.IsNullOrEmpty(SkillEffects.NameAt("基础防御", 2)) &&
            string.IsNullOrEmpty(SkillEffects.NameAt("攻击珠", 0)), "Equipment text incorrectly matched a skill");
        Check(SkillEffects.LevelAt(joined, 1, "火属性攻击强化") == 3 &&
            SkillEffects.LevelAt("冻峰龙之反叛 ×1", 0, "冻峰龙之反叛") == 1 &&
            SkillEffects.LevelAt("体术 2/5 级", 0, "体术") == 2, "Tooltip selected a different level than the displayed value");
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct ComboInfo
    {
        public int Size;
        public NativeRect Item, Button;
        public int ButtonState;
        public IntPtr Combo, Edit, List;
    }

    [DllImport("user32.dll")]
    static extern bool GetComboBoxInfo(IntPtr handle, ref ComboInfo info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wparam, ref NativeRect rectangle);

    [DllImport("user32.dll")]
    static extern bool ClientToScreen(IntPtr handle, ref Point point);

    static Point RowCenter(IntPtr list, int index)
    {
        const int LB_GETITEMRECT = 0x0198;
        var rect = new NativeRect();
        Check(SendMessage(list, LB_GETITEMRECT, (IntPtr)index, ref rect).ToInt32() != -1, "Missing native combo item");
        var point = new Point((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2);
        Check(ClientToScreen(list, ref point), "Could not locate native combo item");
        return point;
    }

    static void CheckGeometry()
    {
        using (var form = new Form { ShowInTaskbar = false, Opacity = 0, ClientSize = new Size(340, 160) })
        using (var combo = new ComboBox { Location = new Point(10, 10), Width = 170, DropDownStyle = ComboBoxStyle.DropDownList })
        using (var text = new TextBox { Location = new Point(10, 60), Size = new Size(300, 80), Multiline = true, Text = "体术 Lv3\r\n霸主之魂" })
        {
            combo.Items.AddRange(new[] { "体术", "霸主之魂", "冻峰龙之反叛" });
            combo.SelectedIndex = 0;
            form.Controls.Add(combo);
            form.Controls.Add(text);
            SkillEffectTips.BindCombo(combo, i => combo.GetItemText(combo.Items[i]), i => 0);
            SkillEffectTips.BindText(text);
            form.Show();
            form.Activate();
            combo.Focus();
            Application.DoEvents();

            Check(SkillEffectTips.ComboIndexAt(combo, combo.PointToScreen(new Point(5, 5))) == 0,
                "Closed combo should use its selected item");
            combo.DroppedDown = true;
            var info = new ComboInfo { Size = Marshal.SizeOf(typeof(ComboInfo)) };
            Check(combo.DroppedDown && GetComboBoxInfo(combo.Handle, ref info) && info.List != IntPtr.Zero, "Native list missing");
            int selectedBefore = combo.SelectedIndex;
            int otherRow = selectedBefore == 1 ? 2 : 1;
            int hit = SkillEffectTips.ComboIndexAt(combo, RowCenter(info.List, otherRow));
            Check(hit == otherRow && combo.SelectedIndex == selectedBefore,
                "Native row " + otherRow + " returned " + hit + " (open=" + combo.DroppedDown + ", selection=" + selectedBefore + "→" + combo.SelectedIndex + ")");
            Check(SkillEffectTips.ComboIndexAt(combo, new Point(-20000, -20000)) == -1, "Outside popup hit a row");
            combo.DroppedDown = false;

            int index = text.Text.IndexOf('霸');
            var glyph = text.GetPositionFromCharIndex(index);
            glyph.Offset(1, 2);
            Check(SkillEffectTips.TextIndexAt(text, glyph) == index, "Wrong character on second line");
            Check(SkillEffectTips.TextIndexAt(text, new Point(text.ClientSize.Width - 4, glyph.Y)) == -1,
                "Whitespace to the right of a skill hit the nearest character");
            Check(SkillEffectTips.TextIndexAt(text, new Point(glyph.X, text.ClientSize.Height - 3)) == -1,
                "Blank lines below the text triggered a skill");
        }
    }

    [STAThread]
    static int Main()
    {
        try
        {
            CheckDescriptions();
            if (Environment.UserInteractive)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                CheckGeometry();
            }
            Console.WriteLine("PASS: skill descriptions, overlapping names, native combo rows and text hit testing");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}

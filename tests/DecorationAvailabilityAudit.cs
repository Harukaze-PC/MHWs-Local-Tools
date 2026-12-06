using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Uses the real inventory reader on synthetic fields. Forms are constructed without showing them.
internal static class DecorationAvailabilityAudit
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    static T Field<T>(object view, string name)
    {
        return (T)view.GetType().GetField(name, PrivateInstance).GetValue(view);
    }

    static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    static Inventory ReadCharacter(object[] stacks, object[] equipped)
    {
        var character = new OfflineCharacter();
        var data = new Dictionary<string, object> { { "_AccessoryBox", stacks } };
        typeof(OfflineReader).GetMethod("ReadDecorations", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { character, data, equipped });
        var inventory = new Inventory { characterSlot = 1, characterName = "测试角色", talismans = new List<Charm>() };
        inventory.SetDecorations(character);
        return inventory;
    }

    static string PlannerHeader(Inventory inventory)
    {
        using (var planner = new PlannerForm(inventory == null ? null : inventory.talismans,
            inventory == null ? null : inventory.decorations))
            return planner.Controls.Find("plannerInventory", true).Single().Text;
    }

    [STAThread]
    static int Main()
    {
        try {
            var free = new Dictionary<string, object> { { "ID", 0 }, { "Num", 2 } };
            var mounted = new Dictionary<string, object> { { "Category_Gender", 0 }, { "EquipmentAccessoryIdArray", new object[] { 0 } } };
            var broken = new Dictionary<string, object> { { "Category_Gender", 0 } };
            var empty = ReadCharacter(new object[0], new object[0]);
            var stocked = ReadCharacter(new object[] { free }, new object[] { mounted });
            var failed = ReadCharacter(new object[] { free }, new object[] { mounted, broken });
            Check(empty.HasDecorationInventory && empty.decorations.Count == 0, "An empty inventory must have a known zero.");
            Check(stocked.HasDecorationInventory && stocked.decorations.Single().totalCount == 3, "Free and mounted stock should both count.");
            Check(!failed.HasDecorationInventory && failed.decorations == null && !String.IsNullOrEmpty(failed.decorationError),
                "A late read error should discard partial stock and retain its cause.");

            using (var home = new CharmDesk(false)) {
                var characters = Field<ComboBox>(home, "characters");
                var auto = Field<Button>(home, "openPlanner"); var manual = Field<Button>(home, "openManualPlanner");
                var missing = Field<Button>(home, "missingDecorations"); var export = Field<Button>(home, "exportDecorations");
                var notice = Field<Label>(home, "decorationMessage"); var summary = Field<Label>(home, "decorationSummary");
                var profile = home.Controls.Find("homeSaveProfile", true).Single();
                var archiveNotice = Field<Label>(Field<HomeArchiveDialog>(home, "archive"), "message");
                Check(auto.Enabled && manual.Enabled && !missing.Enabled && !export.Enabled &&
                    PlannerHeader(null).Contains("图鉴试配"), "The catalog must remain usable without a character.");

                characters.Items.AddRange(new[] { empty, failed, stocked });
                characters.SelectedItem = empty;
                Check(auto.Enabled && manual.Enabled && missing.Enabled && export.Enabled && summary.Text.Contains("已持有 0 种") &&
                    PlannerHeader(empty).Contains("装饰珠 0 种"), "A known zero should be shown and usable.");
                characters.SelectedItem = failed;
                Check(!auto.Enabled && !manual.Enabled && !missing.Enabled && !export.Enabled &&
                    Field<Button>(home, "preview").Enabled, "Unknown decoration stock must block inventory planning while preserving charms.");
                foreach (var text in new[] { auto.AccessibleDescription, manual.AccessibleDescription, notice.Text })
                    Check(text.Contains("库存未知") && text.Contains("当前角色") && text.Contains("读取存档"), "Missing recovery guidance.");
                Check(notice.Text.Contains(failed.decorationError) && summary.Text.Length == 0 && archiveNotice.Text.Contains("读取存档") &&
                    profile.AccessibleDescription.Contains("部分"), "A partial read must be visible without showing stale stock.");
                characters.SelectedItem = stocked;
                Check(auto.Enabled && manual.Enabled && missing.Enabled && export.Enabled && summary.Text.Contains("已持有 1 种") &&
                    !auto.AccessibleDescription.Contains("库存未知") && !manual.AccessibleDescription.Contains("库存未知") &&
                    archiveNotice.Text.Length == 0 && notice.Text.Length == 0 && profile.AccessibleDescription == "存档已读取" &&
                    PlannerHeader(stocked).Contains("装饰珠 1 种"), "Rereading the same character must restore the inventory and both entries.");
                characters.SelectedItem = failed;
                characters.SelectedIndex = -1;
                Check(auto.Enabled && manual.Enabled && !missing.Enabled && !export.Enabled && !notice.Text.Contains("库存未知") &&
                    archiveNotice.Text.Length == 0,
                    "Removing the selected character should restore catalog mode.");
            }
            Check(Application.OpenForms.Count == 0, "The availability audit must not show windows.");
            Console.WriteLine("PASS: catalog, zero, owned and partial inventories; disabled entries, recovery, switch and reread. No windows shown.");
            return 0;
        } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}

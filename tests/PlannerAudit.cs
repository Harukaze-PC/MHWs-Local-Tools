using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

internal static class PlannerAudit
{
    static void Check(bool expected, string message)
    {
        if (!expected) throw new InvalidOperationException(message);
    }

    static List<Charm> Charms()
    {
        return new List<Charm> { new Charm {
            name = "测试护石", kind = "random", skills = new List<Skill> { new Skill { name = "体术", level = 1 } },
            slots = new List<Socket> { new Socket { level = 1, type = "weapon" } }
        } };
    }

    static List<DecorationRow> Decorations()
    {
        return new List<DecorationRow> {
            new DecorationRow { id = 101, name = "测试复合武器珠", kind = "weapon", slot = 2,
                mountedCount = 1, skills = new[] { new Skill { name = "攻击", level = 1 }, new Skill { name = "看破", level = 1 } } },
            new DecorationRow { id = 102, name = "测试防具珠", kind = "armor", slot = 2,
                freeCount = 1, skills = new[] { new Skill { name = "体术", level = 1 } } },
            new DecorationRow { id = 103, name = "未持有", kind = "armor", slot = 1,
                skills = new[] { new Skill { name = "体术", level = 2 } } }
        };
    }

    static PlanPiece Piece(int part, string name)
    {
        return new PlanPiece { Part = part, Key = name, Name = name };
    }

    static PlanGoal Goal(string name, int level, bool required, bool set)
    {
        return new PlanGoal { Name = name, Level = level, Required = required, IsSet = set };
    }

    static void CheckCatalog()
    {
        Check(PlannerCatalog.Armor.All(p => p.Part >= 1 && p.Part <= 5), "Invalid armor part");
        Check(PlannerCatalog.Armor.Select(p => p.Part).Distinct().Count() == 5, "Armor pieces missing");
        Check(PlannerCatalog.Weapons.Select(p => p.WeaponType).Distinct().Count() == 14, "Weapon classes missing");
        Check(PlannerCatalog.Weapons.Where(p => PlannerCatalog.IsGog(p)).Select(p => p.WeaponType)
            .Distinct().Count() == 14, "Expected a selectable Gog weapon in each weapon class");
        Check(PlannerCatalog.Series.Length > 0 && PlannerCatalog.Groups.Length > 0, "No Gog rolls");
        Check(!PlannerCatalog.Series.Intersect(PlannerCatalog.Groups).Any(), "Series and group rolls overlap");
        foreach (var name in PlannerCatalog.Series.Concat(PlannerCatalog.Groups))
            Check(PlannerCatalog.SetThresholds.ContainsKey(name) && PlannerCatalog.SetThresholds[name].Any(n => n > 0),
                "No usable threshold for " + name);
        Check(PlannerCatalog.SkillCaps.ContainsKey("体术"), "Missing ordinary skill caps");
        Check(!PlannerCatalog.SkillCaps.Keys.Intersect(PlannerCatalog.SetThresholds.Keys).Any(),
            "Ordinary skill selector must not present unsupported level goals for set-piece counts");
        CheckArmor("armor:0:71", 36, new[] { 1 }, 90, new[] { 2, 1, 1 });
        CheckArmor("armor:2:165", 48, new[] { 3 }, 90, new[] { 3, 1 });
        CheckArmor("armor:0:107", 60, new[] { 2 }, 90, new[] { 2 });
        CheckArmor("armor:1:169", 68, new[] { 3, 2 }, 94, new[] { 3, 2 });
        var lowRank = PlannerCatalog.Armor.Single(p => p.Key == "armor:0:18");
        Check(PlannerCatalog.Transcended(lowRank) == lowRank && !PlannerCatalog.IsTranscended(lowRank),
            "Low-rank armor must keep its forged defense and slots");
        Check(PlannerCatalog.Transcended(PlannerCatalog.Weapons[0]) == PlannerCatalog.Weapons[0],
            "Armor transcendence changed a weapon");
    }

    static void CheckArmor(string key, int defense, int[] slots, int upgradedDefense, int[] upgradedSlots)
    {
        var forged = PlannerCatalog.Armor.Single(p => p.Key == key);
        var upgraded = PlannerCatalog.Transcended(forged);
        Check(!PlannerCatalog.IsTranscended(forged) && forged.Defense == defense &&
            forged.Slots.Select(s => s.Level).SequenceEqual(slots), "Wrong forged data for " + forged.Name);
        Check(PlannerCatalog.IsTranscended(upgraded) && upgraded.Key == key && upgraded.Defense == upgradedDefense &&
            upgraded.Slots.Select(s => s.Level).SequenceEqual(upgradedSlots) && upgraded.Slots.All(s => !s.Weapon),
            "Wrong transcended data for " + forged.Name);
    }

    static PlanRequest Fixture()
    {
        var request = PlanRules.MakeRequest(Charms(), Decorations());
        var charm = request.Candidates[6].Single(p => p.Skills.ContainsKey("体术"));
        Check(charm.Slots.Count == 1 && charm.Slots[0].Weapon && charm.Slots[0].Level == 1, "Charm socket import");
        Check(request.Jewels.Count(j => j.Count > 0) == 2 && request.Jewels.Single(j => j.Id == 101).Count == 1,
            "Mounted jewels must be reusable and unowned jewels must not be available");

        var series = PlannerCatalog.Series.First(n => PlannerCatalog.SetThresholds[n].Contains(2));
        var group = PlannerCatalog.Groups.First(n => PlannerCatalog.SetThresholds[n].Contains(3));
        var weapon = Piece(0, "武器");
        weapon.WeaponType = "弓";
        weapon.Sets[series] = 1;
        weapon.Sets[group] = 1;
        weapon.Slots.Add(new PlanSlot { Weapon = true, Level = 2 });
        weapon.Slots.Add(new PlanSlot { Weapon = true, Level = 2 });
        request.Weapon = weapon;

        var pieces = Enumerable.Range(0, 7).Select(i => Piece(i, "部位" + i)).ToArray();
        pieces[0] = weapon;
        pieces[6] = charm;
        pieces[1].Sets[series] = 1;
        pieces[1].Sets[group] = 1;
        pieces[2].Sets[group] = 1;
        pieces[1].Slots.Add(new PlanSlot { Weapon = false, Level = 2 });
        pieces[1].Slots.Add(new PlanSlot { Weapon = false, Level = 2 });
        pieces[1].Defense = 12;
        pieces[2].Defense = 7;
        for (int i = 0; i < pieces.Length; i++) request.Candidates[i] = new List<PlanPiece> { pieces[i] };
        var alternative = Piece(1, "解锁后可换的头");
        alternative.Skills["攻击"] = 3;
        alternative.Defense = 100;
        request.Candidates[1].Add(alternative);
        request.Locked[1] = pieces[1];
        request.Pinned[10] = 102;
        request.Goals.Add(Goal("攻击", 1, true, false));
        request.Goals.Add(Goal("体术", 2, true, false));
        request.Goals.Add(Goal(series, 2, true, true));
        request.Goals.Add(Goal(group, 3, true, true));
        request.Goals.Add(Goal("看破", 2, false, false));
        return request;
    }

    static void CheckSearch()
    {
        var request = Fixture();
        var weaponJewel = request.Jewels.Single(j => j.Id == 101);
        var armorJewel = request.Jewels.Single(j => j.Id == 102);
        Check(!PlanRules.Fits(request.Weapon.Slots[0], armorJewel) &&
            !PlanRules.Fits(request.Locked[1].Slots[0], weaponJewel), "Socket families mixed");
        Check(!PlanRules.Fits(request.Candidates[6][0].Slots[0], weaponJewel), "Socket level ignored");

        var results = PlannerSearch.Run(request, () => false);
        Check(results.Any(r => r.Complete), "Reachable loadout not found");
        foreach (var result in results)
        {
            Check(result.Pieces[1].Key == request.Locked[1].Key, "Locked head changed");
            Check(result.Mounted.ContainsKey(10) && result.Mounted[10] == 102, "Pinned jewel changed");
            foreach (var group in result.Mounted.GroupBy(p => p.Value))
                Check(group.Count() <= request.Jewels.Single(j => j.Id == group.Key).Count, "Spent unowned jewel");
            foreach (var mounted in result.Mounted)
                Check(PlanRules.Fits(result.Pieces[mounted.Key / 10].Slots[mounted.Key % 10],
                    request.Jewels.Single(j => j.Id == mounted.Value)), "Suggested an invalid socket");
        }
        var best = results.First(r => r.Complete);
        Check(best.Defense == 19, "Defense total");
        Check(best.Skills["攻击"] == 1 && best.Skills["看破"] == 1 && best.Skills["体术"] == 2,
            "Compound jewel, finite jewel count or charm skill total");
        Check(PlanRules.Actual(best, request.Goals[2]) == 2 && PlanRules.Actual(best, request.Goals[3]) == 3,
            "Gog weapon and armor set pieces should count towards the same thresholds");
        Check(!best.Skills.ContainsKey(request.Goals[2].Name) && !best.Skills.ContainsKey(request.Goals[3].Name),
            "Set counts were mixed into ordinary skill levels");
        var justWeapon = new PlanPiece[7];
        justWeapon[0] = request.Weapon;
        var incomplete = PlanRules.Create(justWeapon, new Dictionary<int, int>(), request.Jewels, request.Goals);
        Check(PlanRules.Actual(incomplete, request.Goals[2]) == 1 &&
            PlanRules.Actual(incomplete, request.Goals[3]) == 1 && !incomplete.Complete, "One weapon should count once per roll");
        var badMounts = new Dictionary<int, int> { { 0, 101 }, { 1, 101 }, { 10, 102 },
            { 11, 101 }, { 60, 101 }, { -1, 102 }, { 297, 999 } };
        var corrected = PlanRules.Create(best.Pieces, badMounts, request.Jewels, request.Goals);
        Check(corrected.Mounted.Count == 2 && corrected.Mounted[0] == 101 && corrected.Mounted[10] == 102,
            "Recalculation must discard invalid mounts");

        request.Goals[0].Level = 2;
        var nearMisses = PlannerSearch.Run(request, () => false);
        Check(nearMisses.Count > 0 && nearMisses.All(r => !r.Complete), "Need partial alternatives for impossible requests");
        Check(nearMisses.Any(r => PlanRules.Actual(r, request.Goals[0]) == 1), "Lost reachable attack level");

        request.Goals[0].Level = 1;
        request.Goals.RemoveAt(4);
        var waist = Piece(4, "另一件腰甲");
        waist.Skills["耳塞"] = 2;
        request.Candidates[4].Add(waist);
        var extra = PlannerExtras.Find(request, best, null, "耳塞", 2, () => false, (level, sameEquipment) => { });
        Check(PlannerExtras.Level(extra, "耳塞") == 2 && extra.Complete && extra.Pieces[4] == waist &&
            extra.Pieces[1] == request.Locked[1] && extra.Mounted[10] == 102, "Additional skill should allow an unlocked gear swap");
    }

    static void CheckCandidateLimit()
    {
        var request = new PlanRequest { Weapon = Piece(0, "测试武器") };
        request.Weapon.Skills["体术"] = 1;
        request.Goals.Add(Goal("体术", 1, true, false));
        for (int part = 1; part <= 6; part++)
        {
            int choices = part <= 2 ? 4 : part == 3 ? 2 : 1;
            for (int i = 0; i < choices; i++)
            {
                var piece = Piece(part, "部位" + part + "候选" + i);
                for (int slot = 0; slot < i; slot++) piece.Slots.Add(new PlanSlot { Level = part });
                request.Candidates[part].Add(piece);
            }
        }
        // Thirty-two distinct slot layouts all satisfy exactly the same goal.
        var answers = PlannerSearch.Run(request, () => false);
        Check(answers.Count == 30 && answers.All(r => r.Complete) &&
            answers.Select(r => String.Join("/", r.Pieces.Select(p => p.Key))).Distinct().Count() == 30,
            "A common goal outcome should still offer 30 distinct equipment alternatives");
        request.Locked[1] = request.Candidates[1][0];
        request.Locked[2] = request.Candidates[2][0];
        answers = PlannerSearch.Run(request, () => false);
        Check(answers.Count == 2 && answers.Select(r => r.Pieces[3].Key).Distinct().Count() == 2,
            "Search should only return the two available alternatives after locking the other parts");
    }

    static IEnumerable<Control> Descendants(Control container)
    {
        foreach (Control child in container.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    static T Named<T>(Control form, string name) where T : Control
    {
        return (T)form.Controls.Find(name, true).Single();
    }

    static void ClickGoal(DataGridView grid, int index)
    {
        grid.CurrentCell = grid.Rows[index].Cells[0];
        typeof(DataGridView).GetMethod("OnCellClick", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(grid, new object[] { new DataGridViewCellEventArgs(0, index) });
    }

    static void VisitDialog<T>(Button open, Action<T> visit) where T : Form
    {
        var owner = open.FindForm();
        bool visited = false;
        Exception error = null;
        using (var timer = new System.Windows.Forms.Timer { Interval = 30 })
        {
            timer.Tick += delegate {
                var window = Application.OpenForms.Cast<Form>().LastOrDefault(f => f != owner && f.Modal && f.Visible);
                if (window == null) return;
                timer.Stop();
                try {
                    var dialog = window as T;
                    Check(dialog != null, open.Text + " opened " + window.GetType().Name);
                    visit(dialog);
                    visited = true;
                }
                catch (Exception e) { error = e; }
                finally { if (!window.IsDisposed && window.Visible && window.DialogResult == DialogResult.None) window.Close(); }
            };
            timer.Start();
            open.PerformClick();
        }
        if (error != null) throw new Exception("Dialog check failed for " + open.Text, error);
        Check(visited, open.Text + " did not open a dialog");
    }

    static T Field<T>(PlannerForm planner, string name)
    {
        return (T)typeof(PlannerForm).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(planner);
    }

    static List<PlanResult> RunWindowSearch(PlannerForm planner)
    {
        var search = Descendants(planner).OfType<Button>().Single(b => b.Text == "搜索配装");
        Check(search.Enabled, "Search disabled despite an active goal");
        search.PerformClick();
        var elapsed = Stopwatch.StartNew();
        while (!search.Enabled && elapsed.ElapsedMilliseconds < 30000)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        var results = Field<List<PlanResult>>(planner, "results");
        Check(search.Enabled && results.Count > 0, "Equipment search did not complete");
        return results;
    }

    static void CheckAutomaticLocks()
    {
        using (var planner = new PlannerForm(Charms(), Decorations()))
        {
            planner.Opacity = 0; planner.ShowInTaskbar = false; planner.Show();
            var plan = Field<PlanRequest>(planner, "plan");
            var detailView = Named<PlannerDetailsView>(planner, "plannerDetails");
            var detailGear = Named<DataGridView>(detailView, "detailEquipment");
            Check(Named<Label>(detailView, "detailEmpty").Visible && detailGear.Rows.Count == 0,
                "The initial details view should explain the empty state");
            var head = plan.Candidates[1].Single(p => p.Key == "armor:0:71");
            var armorMode = Named<CheckBox>(planner, "autoTranscendArmor");
            Check(armorMode.Checked && PlannerCatalog.IsTranscended(head),
                "Automatic search should initially use transcended armor");
            var charm = plan.Candidates[6].Single(p => p.Skills.ContainsKey("体术"));
            var controls = Descendants(planner).ToList();
            var configure = Named<Button>(planner, "autoGearLocks");
            Check(!controls.OfType<Button>().Any(b => b.Text.Contains("手动") || b.Text.Contains("锁珠")),
                "Automatic search exposes manual editing or jewel locks");
            VisitDialog<PlannerLocksForm>(configure, dialog => {
                for (int part = 1; part <= 6; part++)
                    Check(Named<ComboBox>(dialog, "plannerLock" + part).SelectedIndex == 0, "Unexpected initial lock");
                var heads = Named<ComboBox>(dialog, "plannerLock1");
                heads.SelectedItem = head;
                Named<TextBox>(dialog, "lockFilter").Text = "测试护石";
                var charms = Named<ComboBox>(dialog, "plannerLock6");
                Check(heads.SelectedItem == head && charms.Items.Count == 2 && charms.Items.Contains(charm),
                    "Filtering for the owned charm should retain the previously chosen armor");
                charms.SelectedItem = charm;
                Named<Button>(dialog, "applyPlannerLocks").PerformClick();
            });
            Check(plan.Locked[1] == head && plan.Locked[6] == charm && plan.Locked.Count(p => p != null) == 2 &&
                plan.Pinned.Count == 0, "Pre-search locking selected the wrong pieces or pinned a decoration");

            Named<TextBox>(planner, "goalFilter").Text = "体术";
            controls.OfType<Button>().Single(b => b.Text.Contains("添加")).PerformClick();
            var found = RunWindowSearch(planner);
            Check(found.All(r => r.Pieces[1].Key == head.Key && r.Pieces[6].Key == charm.Key),
                "A live auto result ignored the selected head/charm");
            var resultRows = Field<DataGridView>(planner, "resultsGrid");
            Check(resultRows.Rows.Count == found.Count && found.Count > 1 && found.Count <= 30,
                "The candidates grid does not match the returned shortlist");
            foreach (int index in new[] { found.Count - 1, 0 })
            {
                resultRows.CurrentCell = resultRows.Rows[index].Cells[0];
                var selected = found[index];
                Check(Field<PlanResult>(planner, "current") == selected,
                    "The displayed result still points to " + found.IndexOf(Field<PlanResult>(planner, "current")) +
                    " after selecting candidate " + index);
                Check(detailGear.Rows.Count == 7, "Equipment rows missing after selecting candidate " + index);
                var equipment = GridText(detailGear);
                foreach (var piece in selected.Pieces.Skip(1))
                    Check(equipment.Contains(piece.Name), "Equipment details missing " + piece.Name);
                Check(Named<Label>(detailView, "detailStats").Text.Contains(selected.Defense.ToString()),
                    "Wrong displayed defense after selecting candidate " + index);
            }
            armorMode.Checked = false;
            Check(!PlannerCatalog.IsTranscended(plan.Locked[1]) && plan.Locked[1].Key == head.Key &&
                plan.Locked[6] == charm && Field<PlanResult>(planner, "current") == null &&
                Field<List<PlanResult>>(planner, "results").Count == 0 &&
                Named<Label>(detailView, "detailEmpty").Visible && detailGear.Rows.Count == 0 &&
                plan.Goals.Any(g => g.Name == "体术"), "Switching to forged gear lost locks/goals or left a stale result");
            Check(RunWindowSearch(planner).All(r => r.Pieces[1].Key == head.Key &&
                r.Pieces[1].Defense == 36 && r.Pieces[1].Slots.Count == 1 && r.Pieces[6] == charm),
                "Forged search used transcended defense/slots or lost the owned charm");
            armorMode.Checked = true;
            Check(plan.Locked[1] == head && RunWindowSearch(planner).All(r => r.Pieces[1] == head && r.Pieces[6] == charm),
                "Re-enabling transcendence should restore the selected armor's stronger variant in every result");
            var current = Field<PlanResult>(planner, "current");
            VisitDialog<PlannerLocksForm>(configure, dialog => {
                Named<Button>(dialog, "useResultLock2").PerformClick();
                Named<Button>(dialog, "applyPlannerLocks").PerformClick();
            });
            Check(plan.Locked[2] != null && plan.Locked[2].Key == current.Pieces[2].Key && plan.Pinned.Count == 0,
                "Locking the selected result's chest should retain only that item and the earlier locks");
            VisitDialog<PlannerLocksForm>(configure, dialog => {
                Named<Button>(dialog, "clearPlannerLocks").PerformClick();
            });
            Check(plan.Locked[1] == head && plan.Locked[2] != null && plan.Locked[6] == charm,
                "Closing without applying must discard staged changes");
            VisitDialog<PlannerLocksForm>(configure, dialog => {
                Named<Button>(dialog, "clearPlannerLocks").PerformClick();
                Named<Button>(dialog, "applyPlannerLocks").PerformClick();
            });
            Check(plan.Locked.All(p => p == null), "Clear-all left locked equipment");
            Check(RunWindowSearch(planner).Any(r => r.Pieces[1].Key != head.Key), "An unlocked head still limited all search results");

            var grid = controls.OfType<DataGridView>().Single(g => g.Columns[0].HeaderText == "方案");
            bool opened = false;
            using (var timer = new System.Windows.Forms.Timer { Interval = 20 })
            {
                timer.Tick += delegate {
                    var editor = Application.OpenForms.OfType<PlannerEditor>().FirstOrDefault(f => f.Visible);
                    if (editor != null) { opened = true; editor.Close(); }
                };
                timer.Start();
                typeof(DataGridView).GetMethod("OnCellDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(grid, new object[] { new DataGridViewCellEventArgs(0, 0) });
            }
            Check(!opened, "Double-click opened manual editing from the automatic results");
            var shown = Field<List<PlanResult>>(planner, "results");
            var otherHead = plan.Candidates[1].First(p => shown.All(r => r.Pieces[1].Key != p.Key));
            VisitDialog<PlannerLocksForm>(configure, dialog => {
                Named<ComboBox>(dialog, "plannerLock1").SelectedItem = otherHead;
                Named<Button>(dialog, "applyPlannerLocks").PerformClick();
            });
            Check(grid.Rows.Count == 0 && Field<PlanResult>(planner, "current") == null &&
                RunWindowSearch(planner).All(r => r.Pieces[1].Key == otherHead.Key),
                "Replacing a lock should remove stale results and apply to the next search");
            planner.Close();
        }
    }

    static string GridText(DataGridView grid)
    {
        return String.Join("\n", grid.Rows.Cast<DataGridViewRow>().SelectMany(row => row.Cells.Cast<DataGridViewCell>())
            .Select(cell => Convert.ToString(cell.Value) + " " + cell.ToolTipText));
    }

    static void CheckDetailContent()
    {
        var plan = Fixture();
        plan.Locked[1].Skills["体术"] = 1;
        var build = PlannerSearch.Run(plan, () => false).First(r => r.Complete);
        using (var host = new Form { Opacity = 0, ShowInTaskbar = false })
        using (var view = new PlannerDetailsView())
        {
            host.Controls.Add(view);
            host.Show();
            view.ShowBuild(build, plan, 2, 3);
            var pages = Named<TabControl>(view, "detailTabs");
            pages.SelectedIndex = 0;
            var gear = Named<DataGridView>(view, "detailEquipment");
            var equipment = GridText(gear);
            var headContribution = Convert.ToString(gear.Rows[1].Cells[3].Value);
            Check(headContribution.Contains("体术 Lv2") && plan.Goals.Where(g => g.IsSet)
                    .All(g => headContribution.Contains(g.Name + " 1 件")),
                "The head contribution must combine innate and socketed skills and show one piece per set");
            Check(Named<Label>(view, "detailRequired").Text.Replace(" ", "") == "4/4" &&
                Named<Label>(view, "detailStats").Text == build.Defense.ToString() &&
                Named<Label>(view, "detailAchievement").Text.Contains("2 / 3"),
                "The displayed metrics must describe the currently selected build");
            pages.SelectedIndex = 1;
            var goalRows = Named<DataGridView>(view, "detailGoals");
            var missing = goalRows.Rows.Cast<DataGridViewRow>().Single(r => (string)r.Cells[0].Value == "看破");
            pages.SelectedIndex = 2;
            var bonuses = GridText(Named<DataGridView>(view, "detailSkills"));
            var copied = PlannerBuildText.Describe(build, plan.Jewels, plan.Locked);
            foreach (var pair in build.Mounted)
            {
                var jewel = plan.Jewels.Single(j => j.Id == pair.Value);
                Check(equipment.Contains(jewel.Name) && copied.Contains(jewel.Name),
                    "Mounted jewel missing from the visible equipment or copied description");
            }
            Check(equipment.Contains("锁") && copied.Contains("[锁]"), "Missing lock indication");
            Check(missing.Cells[2].Value.ToString().Replace(" ", "") == "1/2级" &&
                missing.Cells[3].Value.ToString().Replace(" ", "") == "差1级" &&
                Named<Label>(view, "detailAchievement").Text.Contains("看破"),
                "The unmet preferred goal needs its level gap in the summary and the goal rows");
            Check(build.Skills.Keys.Concat(build.Sets.Keys).All(name => bonuses.Contains(name) && copied.Contains(name)),
                "Skill and set totals should be present in both details and the plain-text copy");
            view.ShowBuild(null, plan);
            Check(Named<DataGridView>(view, "detailEquipment").Rows.Count == 0 &&
                Named<DataGridView>(view, "detailGoals").Rows.Count == 0 &&
                Named<DataGridView>(view, "detailSkills").Rows.Count == 0, "Clearing the result left stale details");
        }
    }

    static void CheckWeaponBrowser(PlannerForm planner)
    {
        var categories = Named<ListBox>(planner, "goalCategories");
        var skills = Named<ListBox>(planner, "goalSkills");
        var filter = Named<TextBox>(planner, "goalFilter");
        var type = Named<ComboBox>(planner, "goalWeaponType");
        var weapon = Named<ComboBox>(planner, "goalWeapon");
        var innate = new HashSet<string>(PlannerCatalog.SkillCaps.Keys.Where(s => SkillCatalog.Category(s) == "武器特有效果"));
        foreach (string family in BuildFit.Weapons)
        {
            type.SelectedItem = family;
            categories.SelectedItem = "武器特有效果";
            var expected = PlannerCatalog.Weapons.Where(w => w.WeaponType == family)
                .SelectMany(w => w.Skills.Keys).Where(innate.Contains);
            Check(weapon.SelectedIndex == 0 && new HashSet<string>(expected).SetEquals(skills.Items.Cast<string>()),
                "Weapon family offers effects that its actual weapons cannot have: " + family);
        }

        type.SelectedItem = "铳枪";
        filter.Text = "龙击槽红光";
        Check(skills.Items.Contains("烧烤玉米炮"), "Gunlance effect missing from its effect-text search");
        type.SelectedItem = "弓";
        filter.Text = "龙击槽红光";
        Check(skills.Items.Count == 0, "Weapon switch left another family's skill in search");
        filter.Clear();
        var waterBow = PlannerCatalog.Weapons.First(w => w.WeaponType == "弓" && w.Skills.ContainsKey("耐性变换【水】"));
        weapon.SelectedItem = waterBow.Name;
        categories.SelectedItem = "武器特有效果";
        Check(weapon.SelectedIndex > 1 && new HashSet<string>(waterBow.Skills.Keys.Where(innate.Contains))
            .SetEquals(skills.Items.Cast<string>()), "Selecting a real weapon should narrow its family's innate effects");
        filter.Text = "白炽奔流";
        Check(skills.Items.Count == 0, "Explicit weapon's other family-wide effects leaked into name search");
        filter.Clear();
        var noSpecial = PlannerCatalog.Weapons.First(w => w.WeaponType == "弓" && !w.Skills.Keys.Any(innate.Contains));
        weapon.SelectedItem = noSpecial.Name;
        Check(weapon.SelectedIndex > 1 && !categories.Items.Contains("武器特有效果"),
            "A named weapon with no special skill should not leave an empty category");
        filter.Text = "体术";
        Check(skills.Items.Contains("体术"), "Weapon filtering hid an ordinary skill");
        filter.Clear();
        weapon.SelectedIndex = 0;
    }

    static void CheckWeaponPickerLayout(Form window)
    {
        var type = Named<ComboBox>(window, "goalWeaponType");
        var name = Named<ComboBox>(window, "goalWeapon");
        var series = Named<ComboBox>(window, "planGogSeries");
        var group = Named<ComboBox>(window, "planGogGroup");
        var original = window.Size;
        foreach (var size in new[] { original, window.MinimumSize })
        {
            window.Size = size;
            Application.DoEvents();
            var typeBox = type.Parent.RectangleToScreen(type.Bounds);
            var nameBox = name.Parent.RectangleToScreen(name.Bounds);
            Check(typeBox.Top == nameBox.Top && typeBox.Bottom == nameBox.Bottom,
                "Weapon type/name must be aligned and equal in height at " + size + ": " + typeBox + " / " + nameBox);
            var area = window.RectangleToScreen(window.ClientRectangle);
            var seriesBox = series.Parent.RectangleToScreen(series.Bounds);
            var groupBox = group.Parent.RectangleToScreen(group.Bounds);
            Check(series.Visible && group.Visible && area.Contains(seriesBox) && area.Contains(groupBox) &&
                seriesBox.Top >= typeBox.Bottom && groupBox.Top >= typeBox.Bottom && !seriesBox.IntersectsWith(groupBox),
                "Both Gog rolls should be fully visible below the selected weapon at " + size);
        }
        window.Size = original;
    }

    static void CheckInlineWeaponRolls()
    {
        using (var planner = new PlannerForm(Charms(), Decorations()))
        using (var editor = new PlannerEditor(PlanRules.MakeRequest(Charms(), Decorations())))
        {
            planner.ShowInTaskbar = editor.ShowInTaskbar = false;
            planner.Opacity = editor.Opacity = 0;
            planner.Show(); editor.Show();
            var plan = Field<PlanRequest>(planner, "plan");
            var type = Named<ComboBox>(planner, "goalWeaponType");
            var name = Named<ComboBox>(planner, "goalWeapon");
            var series = Named<ComboBox>(planner, "planGogSeries");
            var group = Named<ComboBox>(planner, "planGogGroup");
            var configure = Named<Button>(planner, "planWeaponConfigure");
            Check(!series.Visible && !group.Visible, "An unspecified weapon should hide the Gog inputs");
            for (int i = 0; i < BuildFit.Weapons.Length; i++)
            {
                type.SelectedItem = BuildFit.Weapons[i]; name.SelectedIndex = 2;
                Check(PlannerCatalog.IsGog(plan.Weapon) && series.Visible && group.Visible && !configure.Visible &&
                    plan.Weapon.Sets.Count == 0, "Gog roll choices missing or leaked between weapon kinds");
                series.SelectedItem = PlannerCatalog.Series[i]; group.SelectedItem = PlannerCatalog.Groups[i];
                Check(plan.Weapon.Sets.Count == 2 && plan.Weapon.Sets[series.Text] == 1 && plan.Weapon.Sets[group.Text] == 1,
                    "Selecting both rolls should credit each set with one piece");
            }
            CheckWeaponPickerLayout(planner);
            for (int i = BuildFit.Weapons.Length - 1; i >= 0; i--)
            {
                type.SelectedItem = BuildFit.Weapons[i]; name.SelectedIndex = 2;
                Check(series.Text == PlannerCatalog.Series[i] && group.Text == PlannerCatalog.Groups[i],
                    "Gog rolls were lost or restored from a different weapon");
            }
            Named<TextBox>(planner, "goalFilter").Text = "体术";
            Descendants(planner).OfType<Button>().Single(b => b.Text.Contains("添加")).PerformClick();
            var first = RunWindowSearch(planner).First();
            string originalSeries = series.Text, originalGroup = group.Text;
            int originalCount = first.Sets[originalSeries];
            series.SelectedIndex = 0;
            int count;
            Field<PlanResult>(planner, "current").Sets.TryGetValue(originalSeries, out count);
            Check(count == originalCount - 1 && plan.Weapon.Sets.Count == 1 && plan.Weapon.Sets[originalGroup] == 1,
                "Removing a series roll should immediately update the current result and retain the group roll");
            var manualName = Named<ComboBox>(editor, "goalWeapon");
            manualName.SelectedIndex = 2;
            var manualSeries = Named<ComboBox>(editor, "planGogSeries");
            var manualGroup = Named<ComboBox>(editor, "planGogGroup");
            CheckWeaponPickerLayout(editor);
            Check(editor.Current().Sets.Count == 0, "Manual planner inherited the automatic planner's Gog rolls");
            var manualParts = Named<ListBox>(editor, "plannerParts");
            manualParts.SelectedIndex = 1;
            manualSeries.SelectedItem = originalSeries; manualGroup.SelectedItem = PlannerCatalog.Groups[1];
            manualGroup.SelectedIndex = 0;
            Check(manualParts.SelectedIndex == 1, "Editing a weapon roll should keep the current manual armor part selected");
            string manualTotals = GridText(Named<DataGridView>(editor, "plannerSkillTotals"));
            Check(editor.Current().Sets.Count == 1 && editor.Current().Sets[originalSeries] == 1 &&
                manualTotals.Contains(originalSeries) && !manualTotals.Contains(PlannerCatalog.Groups[1]) &&
                plan.Weapon.Sets.Count == 1 && plan.Weapon.Sets[originalGroup] == 1,
                "Removing the manual group roll should retain the series and leave the automatic build untouched");
            manualName.SelectedIndex = 3;
            Check(!manualSeries.Visible && !manualGroup.Visible && editor.Current().Sets.Count == 0,
                "A regular weapon should remove the manual Gog bonuses and hide their editors");
            group.SelectedIndex = 0;
            Check(plan.Weapon.Sets.Count == 0 && PlannerCatalog.Weapons.Single(w => w.Key == plan.Weapon.Key).Sets.Count == 0,
                "Returning both rolls to unspecified must clear their effects without editing catalog equipment");
            name.SelectedIndex = 1;
            Check(configure.Visible && !series.Visible && !group.Visible, "Custom sockets should retain their own editor");
            VisitDialog<Form>(configure, dialog => {
                Descendants(dialog).OfType<ComboBox>().First().SelectedIndex = 3;
                dialog.AcceptButton.PerformClick();
            });
            VisitDialog<Form>(configure, dialog => {
                Descendants(dialog).OfType<ComboBox>().First().SelectedIndex = 1;
                dialog.CancelButton.PerformClick();
            });
            Check(plan.Weapon.Slots.Select(s => s.Level).SequenceEqual(new[] { 3 }), "Cancel modified custom weapon sockets");
        }
    }

    static void CheckWeaponGoalRestore(PlannerForm planner, DataGridView targets, Button add)
    {
        var weaponType = Named<ComboBox>(planner, "goalWeaponType");
        var filter = Named<TextBox>(planner, "goalFilter");
        var required = Descendants(planner).OfType<CheckBox>().Single(b => b.Text == "必需");
        weaponType.SelectedItem = "铳枪";
        filter.Text = "烧烤玉米炮";
        required.Checked = false; add.PerformClick();
        Check(targets.Rows.Count == 2, "Could not add an eligible weapon-specific goal");
        weaponType.SelectedItem = "弓";
        Check(targets.Rows.Count == 1 && (string)targets.Rows[0].Cells[0].Value == "体术",
            "Switching weapon should suspend only its incompatible goals");
        weaponType.SelectedItem = "铳枪";
        var restored = targets.Rows.Cast<DataGridViewRow>().Single(row => (string)row.Cells[0].Value == "烧烤玉米炮");
        Check(targets.Rows.Count == 2 && restored.Cells[2].Value.ToString() == "偏好" &&
            restored.Cells[1].Value.ToString().Replace(" ", "") == "Lv1", "Returning to a weapon lost its previous goal settings");
        ClickGoal(targets, restored.Index);
        Descendants(planner).OfType<Button>().Single(b => b.Text == "移除目标").PerformClick();
        Check(targets.Rows.Count == 1 && (string)targets.Rows[0].Cells[0].Value == "体术", "Failed to remove restored goal");
        weaponType.SelectedItem = "弓";
    }

    static void CheckGoalBrowser(PlannerForm planner, DataGridView targets, Button add)
    {
        var categories = Named<ListBox>(planner, "goalCategories");
        var skills = Named<ListBox>(planner, "goalSkills");
        var filter = Named<TextBox>(planner, "goalFilter");
        var levels = Named<ComboBox>(planner, "goalLevel");
        var effect = Named<Label>(planner, "goalEffect");
        var required = Descendants(planner).OfType<CheckBox>().Single(b => b.Text == "必需");
        var ordinary = Named<RadioButton>(planner, "goalOrdinary");
        var series = Named<RadioButton>(planner, "goalSeries");
        var group = Named<RadioButton>(planner, "goalGroup");
        Check(ordinary.Checked && ordinary.Visible && series.Visible && group.Visible && categories.Visible && skills.Visible,
            "The three skill sections and ordinary categories should be immediately visible");
        Check(!categories.Items.Contains("全部分类") && !categories.Items.Contains("套装技能") &&
            !categories.Items.Contains("组合技能"), "Non-purpose categories leaked into the ordinary section");
        Check((string)categories.SelectedItem == "攻击与会心", "New planners should open on a concrete use category");
        CheckWeaponBrowser(planner);
        foreach (string category in SkillCatalog.Categories.Where(c => c != "套装技能" && c != "组合技能" && c != "武器特有效果"))
        {
            categories.SelectedItem = category;
            var expected = PlannerCatalog.SkillCaps.Keys.Where(name => SkillCatalog.Category(name) == category);
            Check((string)categories.SelectedItem == category && expected.Any() &&
                new HashSet<string>(skills.Items.Cast<string>()).SetEquals(expected),
                "Category does not match the planner catalog: " + category);
        }

        categories.SelectedItem = "攻击与会心";
        filter.Text = "固定耐力";
        Check(!categories.Items.Contains("全部分类") && skills.Items.Contains("体术"),
            "Effect search should find Constitution outside the current category");
        filter.Clear();
        Check((string)categories.SelectedItem == "攻击与会心", "Clearing the search lost the browsing category");
        filter.Text = "体术";
        Check((string)skills.SelectedItem == "体术" && skills.GetItemText(skills.SelectedItem).Contains("耐力与机动"),
            "Exact-name search should select the matching skill and show its category");
        filter.Text = "zzzzzz";
        Check(skills.Items.Count == 0 && !add.Enabled, "Empty search must not add a stale skill");
        categories.SelectedItem = "耐力与机动";
        Check(filter.Text == "" && skills.Items.Contains("体术"), "Choosing a category did not leave search mode");
        skills.SelectedItem = "体术";
        levels.SelectedIndex = 2;
        Check(effect.Visible && effect.Text.Contains("30%"), "Current skill level's effect is not visible while browsing");
        required.Checked = false;
        add.PerformClick();
        Check(targets.Rows.Count == 1 && targets.Rows[0].Cells[0].Value.ToString() == "体术" &&
            targets.Rows[0].Cells[1].Value.ToString().Replace(" ", "") == "Lv3" &&
            targets.Rows[0].Cells[2].Value.ToString() == "偏好", "Selected skill, level or priority was lost");
        CheckWeaponGoalRestore(planner, targets, add);

        series.Checked = true;
        Check(!categories.Visible && new HashSet<string>(skills.Items.Cast<string>())
            .SetEquals(PlannerCatalog.SetThresholds.Keys.Where(n => SkillCatalog.Category(n) == "套装技能")),
            "Series must have a dedicated section containing every catalog series");
        filter.Text = "霸主之魂";
        Check(skills.Items.Count == 0, "Series effect search leaked into the group section");
        filter.Clear();
        skills.SelectedItem = "冻峰龙之反叛";
        required.Checked = true;
        Check(levels.Items.Cast<string>().Select(s => s.Replace(" ", "")).SequenceEqual(new[] { "2件", "4件" }),
            "Series skill must use its exact piece thresholds");
        levels.SelectedIndex = 1;
        Check(effect.Text.Contains("束缚反攻Ⅱ"), "Series preview did not switch to its four-piece effect");
        add.PerformClick();
        group.Checked = true;
        Check(!categories.Visible && new HashSet<string>(skills.Items.Cast<string>())
            .SetEquals(PlannerCatalog.SetThresholds.Keys.Where(n => SkillCatalog.Category(n) == "组合技能")),
            "Group must have a dedicated section containing every catalog group");
        skills.SelectedItem = "霸主之魂";
        Check(levels.Items.Count == 1 && levels.Text.Replace(" ", "") == "3件", "Group skill used ordinary skill levels");
        add.PerformClick();
        Check(targets.Rows.Count == 3 && targets.Rows[1].Cells[1].Value.ToString().Replace(" ", "") == "4件" &&
            targets.Rows[2].Cells[1].Value.ToString().Replace(" ", "") == "3件", "Set goals lost their piece counts");

        ClickGoal(targets, 1);
        Check(series.Checked && !categories.Visible && (string)skills.SelectedItem == "冻峰龙之反叛" &&
            levels.Text.Replace(" ", "") == "4件", "Editing a four-piece goal should select its own section and tier");
        ClickGoal(targets, 2);
        Check(group.Checked && !categories.Visible && (string)skills.SelectedItem == "霸主之魂", "Editing a group goal lost its section");
        ClickGoal(targets, 0);
        Check(ordinary.Checked && categories.Visible && (string)categories.SelectedItem == "耐力与机动" && (string)skills.SelectedItem == "体术" &&
            levels.SelectedIndex == 2 && !required.Checked, "Editing a goal should restore its category, level and priority");
        levels.SelectedIndex = 3;
        required.Checked = true;
        add.PerformClick();
        Check(targets.Rows.Count == 3 && targets.Rows[0].Cells[1].Value.ToString().Replace(" ", "") == "Lv4" &&
            targets.Rows[0].Cells[2].Value.ToString() == "必需", "Edited goal should be updated in place");
    }

    static void CheckOpenExtras(PlannerForm planner)
    {
        var open = Descendants(planner).OfType<Button>().Single(b => b.Text == "可追加技能");
        Check(open.Enabled, "A completed goal should allow checking additional skills");
        Exception error = null;
        bool visited = false;
        using (var timer = new System.Windows.Forms.Timer { Interval = 30 })
        {
            timer.Tick += delegate {
                var dialog = Application.OpenForms.OfType<PlannerExtrasForm>().FirstOrDefault();
                if (dialog == null) return;
                timer.Stop();
                try {
                    var categories = Named<ComboBox>(dialog, "extraSkillCategory");
                    var skills = Descendants(dialog).OfType<ListBox>().Single();
                    var filter = Descendants(dialog).OfType<TextBox>().Single(b => !b.Multiline);
                    Check(!categories.Items.Contains("全部分类") && categories.Items.Contains("武器特有效果"),
                        "Extras should offer only available ordinary categories");
                    categories.SelectedItem = "武器特有效果";
                    Check(skills.Items.Cast<object>().Any(x => x.ToString().StartsWith("耐性变换【水】", StringComparison.Ordinal)) &&
                        !skills.Items.Cast<object>().Any(x => x.ToString().StartsWith("烧烤玉米炮", StringComparison.Ordinal)),
                        "Extras did not inherit the planner's bow family when no real weapon was selected");
                    filter.Text = "龙击槽红光";
                    Check(skills.Items.Count == 0, "Other weapon effects leaked into extras search");
                    filter.Text = "固定耐力";
                    Check(skills.Items.Cast<object>().Any(x => x.ToString().StartsWith("体术", StringComparison.Ordinal)),
                        "Ordinary effect search failed in extras");
                    visited = true;
                }
                catch (Exception e) { error = e; }
                finally { dialog.Close(); }
            };
            timer.Start();
            open.PerformClick();
        }
        if (error != null) throw new Exception("Additional-skills browser failed", error);
        Check(visited, "Extra skills button did not open its dialog");
    }

    static void SelectChoice(ComboBox picker, string name)
    {
        picker.SelectedItem = picker.Items.Cast<object>().Single(item => item.ToString().Contains(name));
    }

    static void SetCustomSlots(Form window, params int[] levels)
    {
        VisitDialog<Form>(Named<Button>(window, "planWeaponConfigure"), dialog => {
            var slots = Descendants(dialog).OfType<ComboBox>().ToArray();
            for (int i = 0; i < slots.Length; i++) slots[i].SelectedIndex = i < levels.Length ? levels[i] : 0;
            dialog.AcceptButton.PerformClick();
        });
    }

    static void CheckCustomSockets(Form window, Func<PlanResult> current)
    {
        var names = Named<ComboBox>(window, "goalWeapon");
        var types = Named<ComboBox>(window, "goalWeaponType");
        var originalType = types.SelectedItem;
        SetCustomSlots(window, 2, 1);
        Check(current().Mounted.ContainsKey(0) && current().Mounted[0] == 101,
            "Adding a custom weapon socket should retain the previous decoration immediately");
        SetCustomSlots(window, 1, 2);
        Check(!current().Mounted.ContainsKey(0) && current().Mounted.ContainsKey(1) && current().Mounted[1] == 101,
            "A moved weapon socket should carry its compatible decoration");
        SetCustomSlots(window, 1);
        Check(!current().Mounted.ContainsValue(101), "Removing the last compatible socket must release its decoration");
        SetCustomSlots(window, 1, 3);
        names.SelectedIndex = 3;
        names.SelectedIndex = 1;
        Check(current().Pieces[0].Slots.Select(s => s.Level).SequenceEqual(new[] { 1, 3 }),
            "The custom socket layout should survive temporarily choosing a named weapon");
        types.SelectedIndex = (types.SelectedIndex + 1) % types.Items.Count;
        names.SelectedIndex = 1;
        Check(current().Pieces[0].Slots.Count == 0, "Another weapon type inherited the first type's custom sockets");
        SetCustomSlots(window, 2);
        types.SelectedItem = originalType;
        names.SelectedIndex = 1;
        Check(current().Pieces[0].Slots.Select(s => s.Level).SequenceEqual(new[] { 1, 3 }),
            "Returning from another weapon type lost the original custom socket layout");
    }

    static void CheckSocketMigration()
    {
        var resized = Piece(0, "测试武器");
        resized.Slots.Add(new PlanSlot { Level = 3, Weapon = true });
        resized.Slots.Add(new PlanSlot { Level = 1, Weapon = true });
        var stock = new[] {
            new PlanJewel { Id = 1, Level = 1, Weapon = true, Count = 1 },
            new PlanJewel { Id = 2, Level = 3, Weapon = true, Count = 1 }
        }.ToDictionary(j => j.Id);
        var mounts = new Dictionary<int, int> { { 0, 1 }, { 2, 2 }, { 10, 99 } };
        PlanRules.RefitJewels(resized, mounts, stock);
        Check(mounts.Count == 3 && mounts[0] == 2 && mounts[1] == 1 && mounts[10] == 99,
            "Resizing must keep both jewels when the smaller one can move out of the only large socket");
    }

    static void CheckCustomWeaponEditing()
    {
        using (var window = new PlannerForm(null, Decorations()))
        {
            window.Opacity = 0; window.ShowInTaskbar = false; window.Show();
            Named<ComboBox>(window, "goalWeapon").SelectedIndex = 1;
            SetCustomSlots(window, 2);
            Named<TextBox>(window, "goalFilter").Text = "攻击";
            Descendants(window).OfType<ListBox>().Single(l => l.Items.Contains("攻击")).SelectedItem = "攻击";
            Descendants(window).OfType<Button>().Single(b => b.Text.Contains("添加")).PerformClick();
            RunWindowSearch(window);
            CheckCustomSockets(window, () => Field<PlanResult>(window, "current"));
        }
        using (var editor = new PlannerEditor(PlanRules.MakeRequest(null, Decorations())))
        {
            editor.Opacity = 0; editor.ShowInTaskbar = false; editor.Show();
            Named<ComboBox>(editor, "goalWeapon").SelectedIndex = 1;
            SetCustomSlots(editor, 2);
            SelectChoice(Named<ComboBox>(editor, "plannerSocket0"), "测试复合武器珠");
            CheckCustomSockets(editor, editor.Current);
        }
    }

    static void CheckExtraPriorities()
    {
        foreach (bool? required in new bool?[] { false, true, null })
        {
            var owned = Decorations();
            owned.Single(j => j.id == 102).freeCount = 2;
            var request = PlanRules.MakeRequest(null, owned);
            if (required.HasValue) request.Goals.Add(Goal("体术", 1, required.Value, false));
            var pieces = Enumerable.Range(0, 7).Select(PlanRules.Empty).ToArray();
            pieces[1].Slots.Add(new PlanSlot { Level = 2 });
            pieces[1].Slots.Add(new PlanSlot { Level = 2 });
            var initial = PlanRules.Create(pieces, new Dictionary<int, int> { { 10, 102 } }, request.Jewels, request.Goals);
            using (var extra = new PlannerExtrasForm(request, initial))
            {
                extra.Opacity = 0; extra.ShowInTaskbar = false; extra.Show();
                Descendants(extra).OfType<TextBox>().Single(b => !b.Multiline).Text = "体术";
                var list = Descendants(extra).OfType<ListBox>().Single();
                list.SelectedItem = list.Items.Cast<object>().Single(i => i.ToString().StartsWith("体术 ", StringComparison.Ordinal));
                var apply = Descendants(extra).OfType<Button>().Single(b => b.Text == "添加并采用");
                Check(apply.Enabled, "A second Constitution jewel should be available for the extra goal");
                apply.PerformClick();
                Check(extra.Added != null && extra.Added.Name == "体术" && extra.Added.Level == 2 &&
                    extra.Added.Required == (required ?? true) && extra.Chosen.Skills["体术"] == 2,
                    "An extra skill upgrade should preserve an existing goal's priority and default a new goal to required");
            }
        }
    }

    static void CheckStandaloneManual()
    {
        var request = Fixture();
        using (var editor = new PlannerEditor(request))
        {
            editor.Opacity = 0;
            editor.ShowInTaskbar = false;
            editor.Show();
            var parts = Named<ListBox>(editor, "plannerParts");
            var equipment = Named<ComboBox>(editor, "plannerPiece");
            Check(editor.Current().Pieces.Skip(1).All(p => p.Key == PlanRules.Empty(p.Part).Key) &&
                editor.Current().Mounted.Count == 0, "Standalone manual equipment should begin empty");

            parts.SelectedIndex = 1;
            SelectChoice(equipment, "部位1");
            SelectChoice(Named<ComboBox>(editor, "plannerSocket0"), "测试防具珠");
            var current = editor.Current();
            Check(current.Mounted[10] == 102 && current.Skills["体术"] == 1 &&
                !Named<ComboBox>(editor, "plannerSocket1").Items.Cast<object>().Any(j => j.ToString().Contains("测试防具珠")),
                "Manual decorations should use a single available copy and update skill totals");
            CheckManualResize(editor, parts);
            SelectChoice(equipment, "解锁后可换的头");
            current = editor.Current();
            Check(!current.Mounted.ContainsKey(10) && !current.Skills.ContainsKey("体术") && current.Skills["攻击"] == 3,
                "Changing armor should recover its incompatible decoration");
            parts.SelectedIndex = 6;
            SelectChoice(equipment, "测试护石");
            var bow = PlannerCatalog.Weapons.First(w => w.WeaponType == "弓" && w.Skills.ContainsKey("耐性变换【水】"));
            Named<ComboBox>(editor, "goalWeaponType").SelectedItem = "弓";
            Named<ComboBox>(editor, "goalWeapon").SelectedItem = bow.Name;
            current = editor.Current();
            Check(current.Pieces[0].Key == bow.Key && current.Pieces[1].Key == "解锁后可换的头" &&
                current.Skills["耐性变换【水】"] > 0 && current.Skills["体术"] == 1,
                "Manual weapon selection lost gear or a weapon/charm skill");
            Check(Named<Button>(editor, "copyManualPlan").Enabled && Named<DataGridView>(editor, "plannerSkillTotals").Rows.Count > 0 &&
                PlannerBuildText.Describe(current, request.Jewels).Contains(bow.Name), "Manual skill totals or copy details unavailable");
            editor.Close();
        }
    }

    static void CheckManualResize(PlannerEditor editor, ListBox parts)
    {
        var original = editor.Size;
        var viewport = (ScrollableControl)parts.Parent.Parent;
        var lastSocket = Named<ComboBox>(editor, "plannerSocket1");
        int step = DeskTheme.Pixels(editor, 70);
        foreach (int n in new[] { 0, 2, 0, 3, 1, 0 }) {
            editor.Size = editor.MinimumSize + new Size(n * step, n * step);
            Application.DoEvents();
            viewport.ScrollControlIntoView(parts);
            viewport.ScrollControlIntoView(lastSocket);
            Application.DoEvents();
            Check(viewport.RectangleToScreen(viewport.ClientRectangle).Contains(lastSocket.Parent.RectangleToScreen(lastSocket.Bounds)),
                "Resizing the manual loadout left its last decoration socket below the scroll limit");
            foreach (var action in new[] { "copyManualPlan", "closeManualPlan" }) {
                var button = Named<Button>(editor, action);
                Check(editor.RectangleToScreen(editor.ClientRectangle).Contains(button.Parent.RectangleToScreen(button.Bounds)),
                    "Manual action outside the resized window: " + action);
            }
            Check(parts.SelectedIndex == 1 && editor.Current().Mounted[10] == 102, "Resizing changed the edited part or decoration");
        }
        editor.Size = original;
        Application.DoEvents();
    }

    static void CheckManualTranscendence()
    {
        var request = PlanRules.MakeRequest(Charms(), Decorations());
        var head = request.Candidates[1].Single(p => p.Key == "armor:0:71");
        var arms = request.Candidates[3].Single(p => p.Key == "armor:2:165");
        using (var editor = new PlannerEditor(request))
        {
            editor.Opacity = 0; editor.ShowInTaskbar = false; editor.Show();
            var parts = Named<ListBox>(editor, "plannerParts");
            var menu = Named<ComboBox>(editor, "plannerPiece");
            var armorMode = Named<CheckBox>(editor, "manualArmorTranscend");
            parts.SelectedIndex = 1;
            SelectChoice(menu, head.Name);
            Check(armorMode.Checked && armorMode.Visible && editor.Current().Defense == 90,
                "Selecting an eligible manual piece should default to fully transcended");
            SelectChoice(Named<ComboBox>(editor, "plannerSocket0"), "测试防具珠");
            parts.SelectedIndex = 3;
            SelectChoice(menu, arms.Name);
            Check(armorMode.Checked && editor.Current().Defense == 180 && editor.Current().Mounted[10] == 102,
                "Another part changed head decorations or used forged defense");
            parts.SelectedIndex = 1;
            armorMode.Checked = false;
            var mixed = editor.Current();
            Check(mixed.Pieces[1] == head && mixed.Pieces[3] == PlannerCatalog.Transcended(arms) &&
                mixed.Defense == 126 && !mixed.Mounted.ContainsValue(102) &&
                !Named<ComboBox>(editor, "plannerSocket0").Items.Cast<object>().Any(j => j.ToString().Contains("测试防具珠")),
                "A forged head mixed with transcended arms must release the incompatible jewel");
            var lines = PlannerBuildText.Describe(mixed, request.Jewels).Split('\n');
            Check(!lines.Single(l => l.Contains(head.Name)).Contains("极限强化") &&
                lines.Single(l => l.Contains(arms.Name)).Contains("极限强化") &&
                lines.Any(l => l.Contains("防御") && l.Contains("126") && !l.Contains("基础防御")),
                "Copied manual details must show which pieces were transcended and the actual defense total");
            parts.SelectedIndex = 3;
            Check(armorMode.Checked, "Downgrading the head altered the separately selected arms");
            SelectChoice(Named<ComboBox>(editor, "plannerSocket0"), "测试防具珠");
            parts.SelectedIndex = 1;
            Check(!armorMode.Checked && editor.Current().Mounted[30] == 102,
                "A freed jewel should be reusable in another part and the head should stay forged");
            var globalMode = Named<CheckBox>(editor, "manualUseTranscendedArmor");
            Check(globalMode.Checked && globalMode.Visible, "The whole-loadout upgrade switch is missing");
            globalMode.Checked = false;
            Check(!armorMode.Visible && editor.Current().Pieces[1] == head && editor.Current().Pieces[3] == arms &&
                editor.Current().Defense == 84 && editor.Current().Mounted[30] == 102,
                "Turning upgrades off must use forged gear for all parts and retain jewels that still fit");
            globalMode.Checked = true;
            Check(armorMode.Visible && !armorMode.Checked && editor.Current().Pieces[1] == head &&
                PlannerCatalog.IsTranscended(editor.Current().Pieces[3]) && editor.Current().Defense == 126,
                "Turning upgrades back on must restore the previous mixed loadout");
            armorMode.Checked = true;
            parts.SelectedIndex = 3;
            SelectChoice(Named<ComboBox>(editor, "plannerSocket0"), "空");
            parts.SelectedIndex = 1;
            SelectChoice(Named<ComboBox>(editor, "plannerSocket0"), "测试防具珠");
            globalMode.Checked = false;
            Check(editor.Current().Mounted.Count == 0 && !armorMode.Visible,
                "Turning off upgrades should return the jewel from a downgraded socket to inventory");
            editor.Close();
        }
    }

    static void CheckEntryCards(TabPage page, Button automatic, Button manual)
    {
        Application.DoEvents();
        var top = automatic.Parent;
        var bottom = manual.Parent;
        Check(top != bottom && !top.Contains(manual) && !bottom.Contains(automatic),
            "Each planner entry needs its own card");
        var topBounds = top.RectangleToScreen(top.ClientRectangle);
        var bottomBounds = bottom.RectangleToScreen(bottom.ClientRectangle);
        Check(topBounds.Bottom < bottomBounds.Top && topBounds.Left == bottomBounds.Left,
            "The automatic card must sit above the manual card with a visible gap");
        var visibleArea = page.RectangleToScreen(page.ClientRectangle);
        foreach (var button in new[] { automatic, manual })
            Check(button.Visible && button.Enabled && button.BackColor == DeskTheme.Accent &&
                visibleArea.Contains(button.RectangleToScreen(button.ClientRectangle)),
                "The complete planner entry button must be reachable at this window width");
    }

    static void CheckHomeEntries()
    {
        using (var home = new CharmDesk(false))
        {
            home.Opacity = 0;
            home.ShowInTaskbar = false;
            home.Show();
            var tabs = Descendants(home).OfType<TabControl>().Single(t => t.TabPages.Cast<TabPage>().Any(p => p.Text == "配装器"));
            Check(tabs.SelectedTab.Text == "配装器", "The field guide should open on its planner entry page");
            Named<Button>(home, "homeNavDecorations").PerformClick();
            Check(tabs.SelectedTab.Text == "装饰珠仓库", "Decoration inventory navigation did not select its page");
            Named<Button>(home, "homeNavCharms").PerformClick();
            Check(tabs.SelectedTab.Text == "护石仓库", "Charm inventory navigation did not select its page");
            Named<Button>(home, "homeNavPlanner").PerformClick();
            Check(tabs.SelectedTab.Text == "配装器", "Planner navigation did not return to its entry page");
            var openAuto = Named<Button>(home, "openPlanner");
            var openManual = Named<Button>(home, "openManualPlanner");
            Check(openAuto.Text == "按技能搜索配装" && openManual.Text == "自定义手动配装",
                "The planner home must label both entry buttons with their full names");
            CheckEntryCards(tabs.SelectedTab, openAuto, openManual);
            int originalWidth = home.Width;
            home.Width = home.MinimumSize.Width;
            CheckEntryCards(tabs.SelectedTab, openAuto, openManual);
            home.Width = originalWidth;
            var first = new Inventory { characterSlot = 1, characterName = "审计角色", talismans = Charms(), decorations = Decorations() };
            var second = new Inventory { characterSlot = 2, characterName = "另一角色", talismans = new List<Charm>(), decorations = new List<DecorationRow>() };
            var profile = Named<Button>(home, "homeSaveProfile");
            foreach (string navigation in new[] { "homeNavCharms", "homeNavDecorations", "homeNavPlanner" }) {
                Named<Button>(home, navigation).PerformClick();
                Check(!Descendants(home).Any(c => c.Visible && (c.Name == "characters" || c.Name == "saves" ||
                    c is Button && (c.Text.Contains("读取存档") || c.Text.Contains("选择文件")))),
                    "Save management should only appear after opening the current character");
                VisitDialog<Form>(profile, dialog => {
                    var characters = Named<ComboBox>(dialog, "characters");
                    var paths = Named<ComboBox>(dialog, "saves");
                    var browse = Named<Button>(dialog, "browse");
                    var read = Named<Button>(dialog, "read");
                    Check(characters.Visible && paths.Visible && browse.Visible && browse.Enabled && read.Visible &&
                        read.Enabled == (paths.SelectedIndex >= 0),
                        "Every tool must lead to the same file selector, reload button and character picker");
                    if (navigation == "homeNavCharms") {
                        string missing = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"), "data001Slot.bin");
                        paths.Items.Add(missing);
                        paths.SelectedItem = missing;
                        var wait = Stopwatch.StartNew();
                        while (!browse.Enabled && wait.ElapsedMilliseconds < 5000) {
                            Application.DoEvents(); Thread.Sleep(10);
                        }
                        Check(browse.Enabled && Descendants(dialog).OfType<Label>().Any(l => l.Visible && l.Text.Contains("读取失败")),
                            "An unavailable save should report the problem in the dialog and allow choosing another file");
                        paths.Items.Remove(missing);
                    }
                    if (navigation == "homeNavPlanner") {
                        characters.Items.Add(first);
                        characters.Items.Add(second);
                        characters.SelectedItem = first;
                    }
                });
            }
            Check(!Descendants(tabs.SelectedTab).OfType<Label>().Any(l => l.Text.Contains(first.DisplayName) ||
                l.Text.Contains("武器与防具从图鉴") || l.Text.Contains("基础防御")),
                "The planner home should not repeat the inventory or forged-armor notes below the cards");
            VisitDialog<PlannerEditor>(openManual, editor => {
                Named<ComboBox>(editor, "goalWeaponType").SelectedItem = "弓";
                Named<ListBox>(editor, "plannerParts").SelectedIndex = 6;
                SelectChoice(Named<ComboBox>(editor, "plannerPiece"), "测试护石");
            });
            VisitDialog<PlannerForm>(openAuto, planner => {
                var plan = Field<PlanRequest>(planner, "plan");
                Check(Named<ComboBox>(planner, "goalWeaponType").SelectedItem.ToString() != "弓" &&
                    plan.Locked.All(p => p == null) && plan.Candidates[6].Any(p => p.Skills.ContainsKey("体术")),
                    "Automatic mode should use the selected character's inventory and its own equipment");
                Named<TextBox>(planner, "goalFilter").Text = "体术";
                Descendants(planner).OfType<Button>().Single(b => b.Text.Contains("添加")).PerformClick();
                Named<Button>(planner, "backToPlanner").PerformClick();
                Check(!planner.Visible || planner.DialogResult != DialogResult.None,
                    "Returning to the planner home should close the automatic search dialog");
            });
            VisitDialog<PlannerEditor>(openManual, editor => {
                Check(Named<ComboBox>(editor, "goalWeaponType").SelectedItem.ToString() == "弓" &&
                    editor.Current().Pieces[6].Skills.ContainsKey("体术"), "Reopening manual mode lost its independent session");
            });
            VisitDialog<PlannerForm>(openAuto, planner => {
                Check(Field<PlanRequest>(planner, "plan").Goals.Any(g => g.Name == "体术"), "Manual mode overwrote automatic goals");
            });
            VisitDialog<Form>(profile, dialog => Named<ComboBox>(dialog, "characters").SelectedItem = second);
            VisitDialog<PlannerEditor>(openManual, editor => {
                Named<ListBox>(editor, "plannerParts").SelectedIndex = 6;
                Check(editor.Current().Pieces[6].Key == PlanRules.Empty(6).Key && Named<ComboBox>(editor, "plannerPiece").Items.Count == 1,
                    "Manual equipment or inventory leaked across characters");
            });
            VisitDialog<PlannerForm>(openAuto, planner => {
                var plan = Field<PlanRequest>(planner, "plan");
                Check(plan.Goals.Count == 0 && plan.Jewels.Count == 0 && plan.Candidates[6].Count == 1,
                    "Automatic goals or inventory leaked across characters");
            });
            home.Close();
        }
    }

    static void CheckWindow()
    {
        Control.CheckForIllegalCrossThreadCalls = true;
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.EnableVisualStyles();
        using (var planner = new PlannerForm(Charms(), Decorations()))
        {
            planner.Opacity = 0;
            planner.ShowInTaskbar = false;
            planner.Show();
            Application.DoEvents();
            var controls = Descendants(planner).ToList();
            var targets = controls.OfType<DataGridView>().Single(g => g.Columns[0].HeaderText == "目标");
            CheckGoalBrowser(planner, targets, controls.OfType<Button>().Single(b => b.Text.Contains("添加")));
            var results = controls.OfType<DataGridView>().Single(g => g.Columns[0].HeaderText == "方案");
            controls.OfType<Button>().Single(b => b.Text == "搜索配装").PerformClick();
            var elapsed = Stopwatch.StartNew();
            while (results.Rows.Count == 0 && elapsed.ElapsedMilliseconds < 30000)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            Check(results.Rows.Count > 0, "Real catalog goal search from the main planning window timed out");
            planner.Close();
            Console.WriteLine("Real catalog search via the planner window completed in " + elapsed.ElapsedMilliseconds + " ms.");
        }
        using (var owner = new Form())
        using (var planner = new PlannerForm(Charms(), Decorations()))
        using (var timer = new System.Windows.Forms.Timer { Interval = 20 })
        {
            owner.ShowInTaskbar = false;
            owner.Opacity = planner.Opacity = 0;
            owner.Show();
            var controls = Descendants(planner).ToList();
            var filter = Named<TextBox>(planner, "goalFilter");
            var add = controls.OfType<Button>().Single(b => b.Text.Contains("添加"));
            var search = controls.OfType<Button>().Single(b => b.Text == "搜索配装");
            var results = controls.OfType<DataGridView>().Single(g => g.Columns[0].HeaderText == "方案");
            int pass = 0, state = 0;
            var watch = new Stopwatch();
            Exception error = null;
            timer.Tick += delegate {
                try {
                    if (!planner.Visible) return;
                    if (watch.ElapsedMilliseconds > 30000) throw new TimeoutException("Reopened modal search did not finish");
                    if (state == 0)
                    {
                        if (pass == 0) {
                            Named<ComboBox>(planner, "goalWeaponType").SelectedItem = "弓";
                            filter.Text = "体术"; add.PerformClick();
                        }
                        else Check(search.Enabled && results.Rows.Count > 0, "Reopened session lost its goal or results");
                        search.PerformClick();
                        state = 1;
                    }
                    else if (state == 1 && search.Enabled && results.Rows.Count > 0)
                    {
                        state = 2;
                        timer.Stop();
                        if (pass == 0) CheckOpenExtras(planner);
                        planner.Close();
                    }
                }
                catch (Exception e) { error = e; planner.Close(); }
            };
            for (pass = 0; pass < 2; pass++)
            {
                state = 0;
                watch.Restart();
                timer.Start();
                planner.ShowDialog(owner);
                timer.Stop();
                if (error != null) throw new Exception("Modal planner round " + (pass + 1) + " failed", error);
                Check(state == 2, "Modal planner closed before completing the search");
            }
            owner.Close();
        }

        CheckInlineWeaponRolls();
        CheckCustomWeaponEditing();
        CheckExtraPriorities();
        CheckStandaloneManual();
        CheckDetailContent();
        CheckManualTranscendence();
        CheckAutomaticLocks();
        CheckHomeEntries();
    }

    [STAThread]
    static int Main()
    {
        try {
            CheckCatalog();
            Console.WriteLine("Catalog checks passed.");
            CheckSearch();
            CheckSocketMigration();
            CheckCandidateLimit();
            Console.WriteLine("Planner model and solver checks passed.");
            if (Environment.UserInteractive)
            {
                CheckWindow();
                Console.WriteLine("Planner home entries, separate sessions, manual equipment and automatic lock checks passed.");
            }
            Console.WriteLine("Planner catalog, owned inventory, locks, jewels, set counts, and search audit passed.");
            return 0;
        }
        catch (Exception error) {
            for (var cause = error; cause != null; cause = cause.InnerException)
            {
                Console.Error.WriteLine(cause.GetType().Name + ": " + cause.Message);
                Console.Error.WriteLine(cause.StackTrace);
            }
            return 1;
        }
    }
}

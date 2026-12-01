using System;
using System.Collections.Generic;
using System.Linq;

internal static class PlannerCatalog
{
    sealed class CatalogData
    {
        public GearRow[] gear { get; set; }
        public Dictionary<string, int[]> thresholds { get; set; }
        public Dictionary<string, int> caps { get; set; }
        public string[] gogSeries { get; set; }
        public string[] gogGroups { get; set; }
    }

    sealed class GearRow
    {
        public string key { get; set; }
        public string name { get; set; }
        public int part { get; set; }
        public int rarity { get; set; }
        public int defense { get; set; }
        public string weaponType { get; set; }
        public bool gog { get; set; }
        public int[] slots { get; set; }
        public Dictionary<string, int> skills { get; set; }
        public string[] sets { get; set; }

        internal PlanPiece Piece(bool transcend = false)
        {
            var piece = new PlanPiece { Key = key, Name = name, Part = part, Defense = defense, WeaponType = weaponType };
            if (skills != null) piece.Skills = new Dictionary<string, int>(skills);
            if (sets != null)
                foreach (string set in sets) piece.Sets.Add(set, 1);
            var baseSlots = slots ?? new int[0];
            int upgradedSlots = 0;
            if (transcend)
            {
                piece.Defense += 2 * (TranscendedLevelByRarity[rarity - 5] - 1);
                upgradedSlots = rarity == 5 ? 3 : rarity == 6 ? 2 : 0;
            }
            // Missing slots begin at zero. A slot already at level 3 still occupies its position.
            for (int i = 0; i < Math.Max(baseSlots.Length, upgradedSlots); i++)
            {
                int level = i < baseSlots.Length ? baseSlots[i] : 0;
                if (i < upgradedSlots) level = Math.Min(3, level + 1);
                piece.Slots.Add(new PlanSlot { Level = level, Weapon = part == 0 });
            }
            return piece;
        }
    }

    internal static readonly List<PlanPiece> Armor = new List<PlanPiece>();
    internal static readonly List<PlanPiece> Weapons = new List<PlanPiece>();
    internal static readonly Dictionary<string, int[]> SetThresholds;
    internal static readonly Dictionary<string, int> SkillCaps;
    internal static readonly string[] Series, Groups;
    static readonly HashSet<string> GogKeys = new HashSet<string>(StringComparer.Ordinal);
    static readonly int[] TranscendedLevelByRarity = { 28, 22, 16, 14 }; // Rarity 5 to 8
    static readonly Dictionary<PlanPiece, PlanPiece> ArmorUpgrades = new Dictionary<PlanPiece, PlanPiece>();
    static readonly HashSet<PlanPiece> UpgradedPieces = new HashSet<PlanPiece>();
    static readonly Dictionary<string, HashSet<string>> NativeSkillsByWeaponType;
    static readonly Dictionary<string, PlanPiece> WeaponsByKey;

    static PlannerCatalog()
    {
        var data = CharmFiles.Serializer().Deserialize<CatalogData>(CharmFiles.Resource("plannerCatalog"));
        SetThresholds = data.thresholds;
        SkillCaps = data.caps;
        // Set goals use piece counts, while ordinary skills use skill levels.
        foreach (string name in SetThresholds.Keys) SkillCaps.Remove(name);
        Series = data.gogSeries;
        Groups = data.gogGroups;
        foreach (var row in data.gear)
        {
            PlanPiece piece = row.Piece();
            if (row.part == 0) Weapons.Add(piece);
            else
            {
                Armor.Add(piece);
                if (row.rarity >= 5 && row.rarity <= 8)
                {
                    var upgrade = row.Piece(true);
                    ArmorUpgrades.Add(piece, upgrade);
                    UpgradedPieces.Add(upgrade);
                }
            }
            if (row.gog) GogKeys.Add(row.key);
        }
        NativeSkillsByWeaponType = Weapons.GroupBy(weapon => weapon.WeaponType).ToDictionary(
            type => type.Key, type => new HashSet<string>(type.SelectMany(weapon => weapon.Skills.Keys), StringComparer.Ordinal));
        WeaponsByKey = Weapons.ToDictionary(weapon => weapon.Key, StringComparer.Ordinal);
    }

    internal static PlanPiece Transcended(PlanPiece basePiece)
    {
        PlanPiece upgrade;
        return basePiece != null && ArmorUpgrades.TryGetValue(basePiece, out upgrade) ? upgrade : basePiece;
    }

    internal static bool IsTranscended(PlanPiece piece)
    {
        return UpgradedPieces.Contains(piece);
    }

    internal static bool SkillAppliesToWeapon(string skill, string weaponType)
    {
        return SkillAppliesToWeapon(skill, weaponType, null);
    }

    internal static bool SkillAppliesToWeapon(string skill, string weaponType, PlanPiece selectedWeapon)
    {
        if (String.IsNullOrEmpty(skill)) return false;
        if (SkillCatalog.Category(skill) != "武器特有效果") return true;
        if (String.IsNullOrEmpty(weaponType)) return false;
        PlanPiece catalogWeapon;
        if (selectedWeapon != null && selectedWeapon.Key != null && WeaponsByKey.TryGetValue(selectedWeapon.Key, out catalogWeapon))
            return catalogWeapon.WeaponType == weaponType && catalogWeapon.Skills.ContainsKey(skill);
        HashSet<string> nativeSkills;
        return NativeSkillsByWeaponType.TryGetValue(weaponType, out nativeSkills) && nativeSkills.Contains(skill);
    }

    internal static bool IsGog(PlanPiece piece)
    {
        return piece != null && GogKeys.Contains(piece.Key);
    }
}

using System;
using System.Collections.Generic;
using RealmzCore.Combat;

namespace RealmzCore.Rules
{
    public enum ClassSkillEffectKind
    {
        StrikeKnockback = 0,
        TauntBuff = 1,
        AoeStrike = 2,
        HolySmite = 3,
        AllyWard = 4,
        MarkWeakness = 5,
        PinningShot = 6,
        SneakBackstab = 7,
        SmokeEvade = 8,
        PoisonStrike = 9,
        TurnUndead = 10,
        PurifyHeal = 11,
        FrostControl = 12,
        ArcLightning = 13,
        ArcaneDispel = 14
    }

    public enum ClassSkillTargetMode
    {
        SingleEnemy = 0,
        Self = 1,
        SingleAlly = 2,
        AreaOfEffect = 3,
        GroundTile = 4
    }

    public sealed class ClassSkillDefinition
    {
        public ClassSkillDefinition(
            string skillId,
            string className,
            string name,
            string description,
            int requiredLevel,
            int apCost,
            int spCost,
            int cooldownRounds,
            int minRange,
            int maxRange,
            ClassSkillTargetMode targetMode,
            ClassSkillEffectKind effectKind,
            CombatDamageTag damageTag,
            string effectDice = "",
            int aoeRadius = 0,
            int shieldDamageBonus = 0,
            CharConditionId? appliedCondition = null,
            int conditionDuration = 0)
        {
            SkillId = skillId ?? throw new ArgumentNullException(nameof(skillId));
            ClassName = className ?? string.Empty;
            Name = name ?? string.Empty;
            Description = description ?? string.Empty;
            RequiredLevel = Math.Max(1, requiredLevel);
            ApCost = Math.Max(1, apCost);
            SpCost = Math.Max(0, spCost);
            CooldownRounds = Math.Max(0, cooldownRounds);
            MinRange = Math.Max(0, minRange);
            MaxRange = Math.Max(MinRange, maxRange);
            TargetMode = targetMode;
            EffectKind = effectKind;
            DamageTag = damageTag;
            EffectDice = effectDice ?? string.Empty;
            AoeRadius = Math.Max(0, aoeRadius);
            ShieldDamageBonus = Math.Max(0, shieldDamageBonus);
            AppliedCondition = appliedCondition;
            ConditionDuration = Math.Max(0, conditionDuration);
        }

        public string SkillId { get; }
        public string ClassName { get; }
        public string Name { get; }
        public string Description { get; }
        public int RequiredLevel { get; }
        public int ApCost { get; }
        public int SpCost { get; }
        public int CooldownRounds { get; }
        public int MinRange { get; }
        public int MaxRange { get; }
        public ClassSkillTargetMode TargetMode { get; }
        public ClassSkillEffectKind EffectKind { get; }
        public CombatDamageTag DamageTag { get; }
        public string EffectDice { get; }
        public int AoeRadius { get; }
        public int ShieldDamageBonus { get; }
        public CharConditionId? AppliedCondition { get; }
        public int ConditionDuration { get; }
    }

    public static class ClassSkillCatalog
    {
        public static readonly IReadOnlyList<ClassSkillDefinition> AllSkills = new[]
        {
            // Knight (3)
            new ClassSkillDefinition(
                skillId: "knight_shield_bash",
                className: "Knight",
                name: "Shield Bash",
                description: "Strike with heavy shield (1d6+2 Blunt), knock enemy back 1 tile, and strip +1 extra shield.",
                requiredLevel: 1,
                apCost: 2,
                spCost: 0,
                cooldownRounds: 2,
                minRange: 1,
                maxRange: 1,
                targetMode: ClassSkillTargetMode.SingleEnemy,
                effectKind: ClassSkillEffectKind.StrikeKnockback,
                damageTag: CombatDamageTag.Blunt,
                effectDice: "1d6+2",
                shieldDamageBonus: 1),
            new ClassSkillDefinition(
                skillId: "knight_iron_taunt",
                className: "Knight",
                name: "Iron Bulwark",
                description: "Brace (+Defense & ShieldFromHits for 2 rounds) and rattle adjacent foes (-ToHit).",
                requiredLevel: 1,
                apCost: 2,
                spCost: 0,
                cooldownRounds: 3,
                minRange: 0,
                maxRange: 0,
                targetMode: ClassSkillTargetMode.Self,
                effectKind: ClassSkillEffectKind.TauntBuff,
                damageTag: CombatDamageTag.Blunt,
                aoeRadius: 2,
                appliedCondition: CharConditionId.DefenseBonus,
                conditionDuration: 2),
            new ClassSkillDefinition(
                skillId: "knight_whirlwind_cleave",
                className: "Knight",
                name: "Whirlwind Cleave",
                description: "Sweep all adjacent enemies for 1d8+2 Slash damage.",
                requiredLevel: 2,
                apCost: 4,
                spCost: 0,
                cooldownRounds: 3,
                minRange: 0,
                maxRange: 1,
                targetMode: ClassSkillTargetMode.AreaOfEffect,
                effectKind: ClassSkillEffectKind.AoeStrike,
                damageTag: CombatDamageTag.Slash,
                effectDice: "1d8+2",
                aoeRadius: 1),

            // Paladin (3)
            new ClassSkillDefinition(
                skillId: "paladin_radiant_smite",
                className: "Paladin",
                name: "Radiant Smite",
                description: "Channel 2d6+2 Holy damage into a melee strike (+50% vs Evil/Undead, +1 Shield damage).",
                requiredLevel: 1,
                apCost: 3,
                spCost: 4,
                cooldownRounds: 2,
                minRange: 1,
                maxRange: 1,
                targetMode: ClassSkillTargetMode.SingleEnemy,
                effectKind: ClassSkillEffectKind.HolySmite,
                damageTag: CombatDamageTag.Holy,
                effectDice: "2d6+2",
                shieldDamageBonus: 1),
            new ClassSkillDefinition(
                skillId: "paladin_aegis_ward",
                className: "Paladin",
                name: "Aegis Ward",
                description: "Shield an ally (+Defense, +ProtectionFromEvil 3 rounds) and restore 1d4+1 HP.",
                requiredLevel: 1,
                apCost: 2,
                spCost: 3,
                cooldownRounds: 2,
                minRange: 0,
                maxRange: 4,
                targetMode: ClassSkillTargetMode.SingleAlly,
                effectKind: ClassSkillEffectKind.AllyWard,
                damageTag: CombatDamageTag.Holy,
                effectDice: "1d4+1",
                appliedCondition: CharConditionId.DefenseBonus,
                conditionDuration: 3),
            new ClassSkillDefinition(
                skillId: "paladin_judgment_seal",
                className: "Paladin",
                name: "Judgment Seal",
                description: "Reveal all target weaknesses, deal 1d6 Holy damage, and apply Hindered Defense (2 rounds).",
                requiredLevel: 2,
                apCost: 2,
                spCost: 4,
                cooldownRounds: 3,
                minRange: 1,
                maxRange: 5,
                targetMode: ClassSkillTargetMode.SingleEnemy,
                effectKind: ClassSkillEffectKind.MarkWeakness,
                damageTag: CombatDamageTag.Holy,
                effectDice: "1d6",
                appliedCondition: CharConditionId.HinderedDefense,
                conditionDuration: 2),

            // Ranger (3)
            new ClassSkillDefinition(
                skillId: "ranger_pinning_shot",
                className: "Ranger",
                name: "Pinning Shot",
                description: "Fire a barbed shaft (1d8+2 Pierce) that tangles and slows the target for 2 rounds.",
                requiredLevel: 1,
                apCost: 3,
                spCost: 0,
                cooldownRounds: 2,
                minRange: 1,
                maxRange: 7,
                targetMode: ClassSkillTargetMode.SingleEnemy,
                effectKind: ClassSkillEffectKind.PinningShot,
                damageTag: CombatDamageTag.Pierce,
                effectDice: "1d8+2",
                appliedCondition: CharConditionId.Slow,
                conditionDuration: 2),
            new ClassSkillDefinition(
                skillId: "ranger_hunters_mark",
                className: "Ranger",
                name: "Hunter's Mark",
                description: "Spot target vulnerabilities (reveals all weaknesses), deal 1d4 Pierce, and hinder defense.",
                requiredLevel: 1,
                apCost: 2,
                spCost: 0,
                cooldownRounds: 2,
                minRange: 1,
                maxRange: 8,
                targetMode: ClassSkillTargetMode.SingleEnemy,
                effectKind: ClassSkillEffectKind.MarkWeakness,
                damageTag: CombatDamageTag.Pierce,
                effectDice: "1d4",
                appliedCondition: CharConditionId.HinderedDefense,
                conditionDuration: 2),
            new ClassSkillDefinition(
                skillId: "ranger_volley_rain",
                className: "Ranger",
                name: "Arrow Volley",
                description: "Loose a 3x3 hail of arrows dealing 1d8+1 Pierce damage to enemies in the zone.",
                requiredLevel: 2,
                apCost: 4,
                spCost: 0,
                cooldownRounds: 3,
                minRange: 2,
                maxRange: 7,
                targetMode: ClassSkillTargetMode.AreaOfEffect,
                effectKind: ClassSkillEffectKind.AoeStrike,
                damageTag: CombatDamageTag.Pierce,
                effectDice: "1d8+1",
                aoeRadius: 1),

            // Rogue (3)
            new ClassSkillDefinition(
                skillId: "rogue_backstab",
                className: "Rogue",
                name: "Shadow Backstab",
                description: "Exploit openings for 2d6+3 Pierce damage with Advantage when flanking or vs Broken/Slow foes.",
                requiredLevel: 1,
                apCost: 3,
                spCost: 0,
                cooldownRounds: 2,
                minRange: 1,
                maxRange: 1,
                targetMode: ClassSkillTargetMode.SingleEnemy,
                effectKind: ClassSkillEffectKind.SneakBackstab,
                damageTag: CombatDamageTag.Pierce,
                effectDice: "2d6+3"),
            new ClassSkillDefinition(
                skillId: "rogue_smoke_bomb",
                className: "Rogue",
                name: "Smoke Bomb",
                description: "Create a 3x3 SteamCloud screen for 2 rounds and vanish into Invisibility for 1 round.",
                requiredLevel: 1,
                apCost: 2,
                spCost: 0,
                cooldownRounds: 3,
                minRange: 0,
                maxRange: 4,
                targetMode: ClassSkillTargetMode.GroundTile,
                effectKind: ClassSkillEffectKind.SmokeEvade,
                damageTag: CombatDamageTag.Mental,
                aoeRadius: 1,
                appliedCondition: CharConditionId.Invisible,
                conditionDuration: 1),
            new ClassSkillDefinition(
                skillId: "rogue_venom_blade",
                className: "Rogue",
                name: "Venom Blade",
                description: "Coat blade in nightshade: 1d6+2 Slash damage and inflicts Poisoned (3 rounds).",
                requiredLevel: 2,
                apCost: 3,
                spCost: 0,
                cooldownRounds: 2,
                minRange: 1,
                maxRange: 1,
                targetMode: ClassSkillTargetMode.SingleEnemy,
                effectKind: ClassSkillEffectKind.PoisonStrike,
                damageTag: CombatDamageTag.Slash,
                effectDice: "1d6+2",
                appliedCondition: CharConditionId.Poisoned,
                conditionDuration: 3),

            // Cleric (3)
            new ClassSkillDefinition(
                skillId: "cleric_turn_undead",
                className: "Cleric",
                name: "Turn Undead",
                description: "Radiant rebuke (2d6+2 Holy vs Undead, +1 Shield dmg, causes RunsAway; 1d6 vs non-undead Evil).",
                requiredLevel: 1,
                apCost: 3,
                spCost: 5,
                cooldownRounds: 2,
                minRange: 0,
                maxRange: 4,
                targetMode: ClassSkillTargetMode.AreaOfEffect,
                effectKind: ClassSkillEffectKind.TurnUndead,
                damageTag: CombatDamageTag.Holy,
                effectDice: "2d6+2",
                aoeRadius: 2,
                shieldDamageBonus: 1,
                appliedCondition: CharConditionId.RunsAway,
                conditionDuration: 2),
            new ClassSkillDefinition(
                skillId: "cleric_sacred_mend",
                className: "Cleric",
                name: "Sacred Mend",
                description: "Restore 2d6+2 HP to an ally and cleanse Poison, Disease, Curse, and Burning.",
                requiredLevel: 1,
                apCost: 2,
                spCost: 4,
                cooldownRounds: 2,
                minRange: 0,
                maxRange: 5,
                targetMode: ClassSkillTargetMode.SingleAlly,
                effectKind: ClassSkillEffectKind.PurifyHeal,
                damageTag: CombatDamageTag.Holy,
                effectDice: "2d6+2"),
            new ClassSkillDefinition(
                skillId: "cleric_sanctuary_ward",
                className: "Cleric",
                name: "Sanctuary Ward",
                description: "Ward an ally with ShieldFromHits, ShieldFromProjectiles, and Regenerating for 3 rounds.",
                requiredLevel: 2,
                apCost: 2,
                spCost: 5,
                cooldownRounds: 3,
                minRange: 0,
                maxRange: 5,
                targetMode: ClassSkillTargetMode.SingleAlly,
                effectKind: ClassSkillEffectKind.AllyWard,
                damageTag: CombatDamageTag.Holy,
                appliedCondition: CharConditionId.ShieldFromHits,
                conditionDuration: 3),

            // Mage (3)
            new ClassSkillDefinition(
                skillId: "mage_frost_lance",
                className: "Mage",
                name: "Frost Lance",
                description: "Hurl an ice spear (2d6+2 Cold), apply Slow (2 rounds), and create an Ice surface.",
                requiredLevel: 1,
                apCost: 3,
                spCost: 4,
                cooldownRounds: 2,
                minRange: 1,
                maxRange: 7,
                targetMode: ClassSkillTargetMode.SingleEnemy,
                effectKind: ClassSkillEffectKind.FrostControl,
                damageTag: CombatDamageTag.Cold,
                effectDice: "2d6+2",
                appliedCondition: CharConditionId.Slow,
                conditionDuration: 2),
            new ClassSkillDefinition(
                skillId: "mage_arc_lightning",
                className: "Mage",
                name: "Arc Lightning",
                description: "Shock target (2d6+2 Electric), electrify Water pools, and arc 1d6 Electric to a nearby foe.",
                requiredLevel: 1,
                apCost: 3,
                spCost: 5,
                cooldownRounds: 2,
                minRange: 1,
                maxRange: 7,
                targetMode: ClassSkillTargetMode.SingleEnemy,
                effectKind: ClassSkillEffectKind.ArcLightning,
                damageTag: CombatDamageTag.Electric,
                effectDice: "2d6+2"),
            new ClassSkillDefinition(
                skillId: "mage_arcane_dispel",
                className: "Mage",
                name: "Arcane Dispel",
                description: "Unravel enemy wards for 1d8+2 Magic damage, strip active buffs, and shatter 1 shield.",
                requiredLevel: 2,
                apCost: 2,
                spCost: 4,
                cooldownRounds: 3,
                minRange: 1,
                maxRange: 7,
                targetMode: ClassSkillTargetMode.SingleEnemy,
                effectKind: ClassSkillEffectKind.ArcaneDispel,
                damageTag: CombatDamageTag.Magic,
                effectDice: "1d8+2",
                shieldDamageBonus: 1)
        };

        private static readonly Dictionary<string, ClassSkillDefinition> ById = BuildLookup();

        private static Dictionary<string, ClassSkillDefinition> BuildLookup()
        {
            Dictionary<string, ClassSkillDefinition> map =
                new Dictionary<string, ClassSkillDefinition>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < AllSkills.Count; i++)
            {
                map[AllSkills[i].SkillId] = AllSkills[i];
            }

            return map;
        }

        public static ClassSkillDefinition? GetById(string? skillId)
        {
            if (string.IsNullOrWhiteSpace(skillId))
            {
                return null;
            }

            return ById.TryGetValue(skillId.Trim(), out ClassSkillDefinition? def) ? def : null;
        }

        public static string InferCanonicalClassName(string? heroId, string? className)
        {
            string cls = (className ?? string.Empty).Trim().ToLowerInvariant();
            string id = (heroId ?? string.Empty).Trim().ToLowerInvariant();
            string combined = string.IsNullOrEmpty(cls) ? id : $"{cls} {id}";

            if (combined.Contains("paladin") || combined.Contains("crusader") || combined.Contains("templar") || combined.Contains("seraphina"))
            {
                return "Paladin";
            }

            if (combined.Contains("cleric") || combined.Contains("priest") || combined.Contains("healer") || combined.Contains("liora"))
            {
                return "Cleric";
            }

            if (combined.Contains("ranger") || combined.Contains("archer") || combined.Contains("hunter") || combined.Contains("kaelen"))
            {
                return "Ranger";
            }

            if (combined.Contains("mage") || combined.Contains("sorcer") || combined.Contains("wizard") || combined.Contains("theron"))
            {
                return "Mage";
            }

            if (combined.Contains("rogue") || combined.Contains("thief") || combined.Contains("assassin") || combined.Contains("vex"))
            {
                return "Rogue";
            }

            if (combined.Contains("knight") || combined.Contains("fighter") || combined.Contains("warrior") || combined.Contains("aldric"))
            {
                return "Knight";
            }

            return string.Empty;
        }

        public static IReadOnlyList<ClassSkillDefinition> GetUnlockedSkillsForHero(
            string heroId,
            int level,
            string? className)
        {
            string canonical = InferCanonicalClassName(heroId, className);
            if (string.IsNullOrEmpty(canonical))
            {
                return Array.Empty<ClassSkillDefinition>();
            }

            int effectiveLevel = Math.Max(1, level);
            List<ClassSkillDefinition> result = new List<ClassSkillDefinition>(3);
            for (int i = 0; i < AllSkills.Count; i++)
            {
                ClassSkillDefinition skill = AllSkills[i];
                if (string.Equals(skill.ClassName, canonical, StringComparison.OrdinalIgnoreCase) &&
                    skill.RequiredLevel <= effectiveLevel)
                {
                    result.Add(skill);
                }
            }

            return result;
        }

        public static IReadOnlyList<string> GetUnlockedSkillIdsForHero(
            string heroId,
            int level,
            string? className)
        {
            IReadOnlyList<ClassSkillDefinition> skills = GetUnlockedSkillsForHero(heroId, level, className);
            if (skills.Count == 0)
            {
                return Array.Empty<string>();
            }

            string[] ids = new string[skills.Count];
            for (int i = 0; i < skills.Count; i++)
            {
                ids[i] = skills[i].SkillId;
            }

            return ids;
        }
    }
}

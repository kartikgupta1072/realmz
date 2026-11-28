using System;
using System.Collections.Generic;
using RealmzCore.Data;

namespace RealmzCore.Combat
{
    public enum CombatDamageTag
    {
        Slash = 0,
        Pierce = 1,
        Blunt = 2,
        Heat = 3,
        Cold = 4,
        Electric = 5,
        Magic = 6,
        Holy = 7,
        Mental = 8
    }

    public static class WeaknessAndBreakHelper
    {
        public static void GetDefaultsForMonster(
            string? monsterId,
            string? monsterName,
            string? role,
            bool isUndead,
            out int maxShields,
            out CombatDamageTag[] weaknesses)
        {
            string id = (monsterId ?? string.Empty).Trim().ToLowerInvariant();
            string name = (monsterName ?? string.Empty).Trim().ToLowerInvariant();
            string r = (role ?? string.Empty).Trim().ToLowerInvariant();

            if (id.Contains("crypt_lord") || name.Contains("crypt lord") || r == "boss")
            {
                maxShields = 6;
                weaknesses = new[]
                {
                    CombatDamageTag.Holy,
                    CombatDamageTag.Blunt,
                    CombatDamageTag.Heat,
                    CombatDamageTag.Magic
                };
                return;
            }

            if (id.Contains("orc_warrior") || name.Contains("orc warrior"))
            {
                maxShields = 4;
                weaknesses = new[]
                {
                    CombatDamageTag.Magic,
                    CombatDamageTag.Cold,
                    CombatDamageTag.Pierce
                };
                return;
            }

            if (id.Contains("orc_archer") || name.Contains("orc archer"))
            {
                maxShields = 3;
                weaknesses = new[]
                {
                    CombatDamageTag.Slash,
                    CombatDamageTag.Magic,
                    CombatDamageTag.Cold
                };
                return;
            }

            if (isUndead ||
                id.Contains("skeleton") ||
                id.Contains("skeletal") ||
                id.Contains("zombie") ||
                name.Contains("skeleton") ||
                name.Contains("skeletal") ||
                name.Contains("zombie"))
            {
                maxShields = 3;
                weaknesses = new[]
                {
                    CombatDamageTag.Blunt,
                    CombatDamageTag.Holy,
                    CombatDamageTag.Heat
                };
                return;
            }

            if (id.Contains("bandit") || name.Contains("bandit"))
            {
                maxShields = 3;
                weaknesses = new[]
                {
                    CombatDamageTag.Slash,
                    CombatDamageTag.Mental
                };
                return;
            }

            if (id.Contains("giant_frog") || name.Contains("giant frog") || name.Contains("frog"))
            {
                maxShields = 2;
                weaknesses = new[]
                {
                    CombatDamageTag.Pierce,
                    CombatDamageTag.Electric,
                    CombatDamageTag.Cold
                };
                return;
            }

            if (id.Contains("goblin_shaman") || name.Contains("goblin shaman") ||
                id.Contains("goblin_champion") || name.Contains("goblin champion"))
            {
                maxShields = 3;
                weaknesses = new[]
                {
                    CombatDamageTag.Slash,
                    CombatDamageTag.Heat,
                    CombatDamageTag.Pierce
                };
                return;
            }

            if (id.Contains("goblin") || name.Contains("goblin"))
            {
                maxShields = 2;
                weaknesses = new[]
                {
                    CombatDamageTag.Slash,
                    CombatDamageTag.Heat
                };
                return;
            }

            if (id.Contains("rat") || name.Contains("rat"))
            {
                maxShields = 2;
                weaknesses = new[]
                {
                    CombatDamageTag.Slash,
                    CombatDamageTag.Heat
                };
                return;
            }

            if (id.Contains("spider") || name.Contains("spider"))
            {
                maxShields = 2;
                weaknesses = new[]
                {
                    CombatDamageTag.Heat,
                    CombatDamageTag.Slash
                };
                return;
            }

            maxShields = r == "bruiser" || r == "caster" ? 3 : 2;
            weaknesses = new[]
            {
                CombatDamageTag.Slash,
                CombatDamageTag.Magic
            };
        }

        public static CombatDamageTag InferWeaponDamageTag(string? itemName, bool isRanged)
        {
            string n = (itemName ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(n))
            {
                return isRanged ? CombatDamageTag.Pierce : CombatDamageTag.Slash;
            }

            if (n.Contains("mace") ||
                n.Contains("flail") ||
                n.Contains("morning star") ||
                n.Contains("hammer") ||
                n.Contains("club") ||
                n.Contains("cudgel") ||
                n.Contains("staff") ||
                n.Contains("maul") ||
                n.Contains("sling"))
            {
                return CombatDamageTag.Blunt;
            }

            if (n.Contains("dagger") ||
                n.Contains("bow") ||
                n.Contains("arrow") ||
                n.Contains("dart") ||
                n.Contains("spear") ||
                n.Contains("pike") ||
                n.Contains("rapier") ||
                n.Contains("dirk") ||
                n.Contains("crossbow") ||
                n.Contains("javelin") ||
                n.Contains("bolt"))
            {
                return CombatDamageTag.Pierce;
            }

            if (n.Contains("sword") ||
                n.Contains("axe") ||
                n.Contains("blade") ||
                n.Contains("scimitar") ||
                n.Contains("halberd") ||
                n.Contains("cleaver") ||
                n.Contains("saber"))
            {
                return CombatDamageTag.Slash;
            }

            return isRanged ? CombatDamageTag.Pierce : CombatDamageTag.Slash;
        }

        public static CombatDamageTag InferSpellDamageTag(SpellDefinition? spell)
        {
            if (spell == null)
            {
                return CombatDamageTag.Magic;
            }

            string dt = (spell.DamageType ?? string.Empty).Trim().ToLowerInvariant();
            if (dt == "heat" || dt == "fire")
            {
                return CombatDamageTag.Heat;
            }

            if (dt == "cold" || dt == "ice" || dt == "frost")
            {
                return CombatDamageTag.Cold;
            }

            if (dt == "electric" || dt == "electrical" || dt == "shock" || dt == "lightning")
            {
                return CombatDamageTag.Electric;
            }

            if (dt == "holy" || dt == "divine" || dt == "radiant" || dt == "sacred")
            {
                return CombatDamageTag.Holy;
            }

            if (dt == "mental" || dt == "mind" || dt == "psychic")
            {
                return CombatDamageTag.Mental;
            }

            string name = (spell.Name ?? string.Empty).Trim().ToLowerInvariant();
            if (name.Contains("holy") || name.Contains("smite") || name.Contains("turn undead") || name.Contains("sacred"))
            {
                return CombatDamageTag.Holy;
            }

            if (name.Contains("flame") || name.Contains("fire") || name.Contains("brimstone") || name.Contains("burn"))
            {
                return CombatDamageTag.Heat;
            }

            if (name.Contains("frost") || name.Contains("ice") || name.Contains("cold"))
            {
                return CombatDamageTag.Cold;
            }

            if (name.Contains("lightning") || name.Contains("shock") || name.Contains("spark"))
            {
                return CombatDamageTag.Electric;
            }

            return CombatDamageTag.Magic;
        }

        public static bool IsTelegraphEligible(CombatantState? unit)
        {
            if (unit == null || unit.Side != CombatSide.Monster || !unit.IsConscious || unit.IsBroken)
            {
                return false;
            }

            if (unit.MaxShields >= 3)
            {
                return true;
            }

            string id = (unit.Id ?? string.Empty).Trim().ToLowerInvariant();
            string name = (unit.Name ?? string.Empty).Trim().ToLowerInvariant();
            return id.Contains("orc_warrior") ||
                   name.Contains("orc warrior") ||
                   id.Contains("goblin_shaman") ||
                   name.Contains("goblin shaman") ||
                   id.Contains("giant_frog") ||
                   name.Contains("giant frog") ||
                   id.Contains("crypt_lord") ||
                   name.Contains("crypt lord");
        }

        public static string ChooseTelegraphSkillName(CombatantState unit)
        {
            string id = (unit.Id ?? string.Empty).Trim().ToLowerInvariant();
            string name = (unit.Name ?? string.Empty).Trim().ToLowerInvariant();
            string role = (unit.Role ?? string.Empty).Trim().ToLowerInvariant();

            if (id.Contains("crypt_lord") || name.Contains("crypt lord") || role == "boss")
            {
                return "Grave Cleave";
            }

            if (id.Contains("goblin_shaman") || name.Contains("goblin shaman") || role == "caster" || unit.SpellIds.Count > 0)
            {
                return "Dark Ritual";
            }

            if (id.Contains("giant_frog") || name.Contains("giant frog") || role == "controller" || unit.PrefersRanged)
            {
                return "Venom Volley";
            }

            return "Heavy Cleave";
        }
    }
}

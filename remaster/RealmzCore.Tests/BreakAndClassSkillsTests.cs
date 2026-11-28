using System;
using System.Collections.Generic;
using RealmzCore.Combat;
using RealmzCore.Data;
using RealmzCore.Exploration;
using RealmzCore.Rules;
using Xunit;

namespace RealmzCore.Tests
{
    public class BreakAndClassSkillsTests
    {
        private static CombatantState CreateMonsterFromDef(
            string id,
            string name,
            GridCoord pos,
            int hp = 40,
            string role = "",
            bool isUndead = false,
            int dexterity = 10)
        {
            MonsterDefinition def = new MonsterDefinition(
                index: 1,
                id: id,
                name: name,
                hpMin: hp,
                hpMax: hp,
                hpDefault: hp,
                ac: 5,
                toHitBonus: 12,
                dexterity: dexterity,
                movementMax: 6,
                numAttacks: 1,
                attackDice: "1d8",
                damageBonus: 2,
                isEvil: true,
                isUndead: isUndead,
                role: role);
            return CombatantState.FromMonster(def, id, pos);
        }

        private static CombatantState CreateHero(
            string heroId,
            string name,
            string className,
            GridCoord pos,
            int level = 2,
            int hp = 30,
            int sp = 25,
            int dex = 20,
            CombatDamageTag weaponTag = CombatDamageTag.Slash)
        {
            PartyMemberState member = new PartyMemberState(new HeroPresetData(
                id: heroId,
                name: name,
                archetype: className,
                level: level,
                hp: hp,
                maxHp: hp,
                sp: sp,
                maxSp: sp,
                ac: 12,
                toHit: 25,
                dodge: 10,
                missile: 25,
                movementMax: 10,
                attacksPerRound: 1.0,
                brawn: 16,
                knowledge: 16,
                judgment: 16,
                agility: 16,
                vitality: 14,
                luck: 14));
            CombatantState hero = CombatantState.FromHero(member, pos);
            hero.Dexterity = dex;
            hero.WeaponDamageTag = weaponTag;
            return hero;
        }

        [Fact]
        public void FromMonster_PopulatesExpectedShieldsAndWeaknesses_ForAllArchetypes()
        {
            CombatantState frog = CreateMonsterFromDef("giant_frog", "Giant Frog", new GridCoord(5, 5), role: "Controller");
            Assert.Equal(2, frog.MaxShields);
            Assert.Contains(CombatDamageTag.Pierce, frog.Weaknesses);
            Assert.Contains(CombatDamageTag.Electric, frog.Weaknesses);
            Assert.Contains(CombatDamageTag.Cold, frog.Weaknesses);

            CombatantState goblin = CreateMonsterFromDef("goblin", "Goblin", new GridCoord(5, 5));
            Assert.Equal(2, goblin.MaxShields);
            Assert.Contains(CombatDamageTag.Slash, goblin.Weaknesses);
            Assert.Contains(CombatDamageTag.Heat, goblin.Weaknesses);

            CombatantState orc = CreateMonsterFromDef("orc_warrior", "Orc Warrior", new GridCoord(5, 5), role: "Bruiser");
            Assert.Equal(4, orc.MaxShields);
            Assert.Contains(CombatDamageTag.Magic, orc.Weaknesses);
            Assert.Contains(CombatDamageTag.Cold, orc.Weaknesses);
            Assert.Contains(CombatDamageTag.Pierce, orc.Weaknesses);

            CombatantState skeleton = CreateMonsterFromDef("skeletal_warrior", "Skeletal Warrior", new GridCoord(5, 5), isUndead: true);
            Assert.Equal(3, skeleton.MaxShields);
            Assert.Contains(CombatDamageTag.Blunt, skeleton.Weaknesses);
            Assert.Contains(CombatDamageTag.Holy, skeleton.Weaknesses);
            Assert.Contains(CombatDamageTag.Heat, skeleton.Weaknesses);

            CombatantState bandit = CreateMonsterFromDef("bandit", "Bandit", new GridCoord(5, 5));
            Assert.Equal(3, bandit.MaxShields);
            Assert.Contains(CombatDamageTag.Slash, bandit.Weaknesses);
            Assert.Contains(CombatDamageTag.Mental, bandit.Weaknesses);

            CombatantState rat = CreateMonsterFromDef("giant_rat", "Giant Rat", new GridCoord(5, 5));
            Assert.Equal(2, rat.MaxShields);
            Assert.Contains(CombatDamageTag.Slash, rat.Weaknesses);
            Assert.Contains(CombatDamageTag.Heat, rat.Weaknesses);

            CombatantState boss = CreateMonsterFromDef("crypt_lord", "Crypt Lord", new GridCoord(5, 5), hp: 90, role: "Boss", isUndead: true);
            Assert.Equal(6, boss.MaxShields);
            Assert.Contains(CombatDamageTag.Holy, boss.Weaknesses);
            Assert.Contains(CombatDamageTag.Blunt, boss.Weaknesses);
            Assert.Contains(CombatDamageTag.Heat, boss.Weaknesses);
            Assert.Contains(CombatDamageTag.Magic, boss.Weaknesses);
        }

        [Fact]
        public void WeaknessHit_DiscoversWeakness_Adds25PctDamage_AndStripsShields()
        {
            CombatGrid grid = new CombatGrid(8, 8);
            CombatantState hero = CreateHero("hero_rogue", "Vex", "Rogue", new GridCoord(3, 4), weaponTag: CombatDamageTag.Pierce);
            hero.WeaponDice = "1d4+3"; // roll 1 + 1 brawn bonus = 5 base -> 5 * 1.25 = 6
            CombatantState orc = CreateMonsterFromDef("orc_warrior", "Orc Warrior", new GridCoord(4, 4), hp: 40, dexterity: 10);

            TacticalCombatSession session = new TacticalCombatSession(
                grid,
                new[] { hero, orc },
                roller: new QueuedDiceRoller(30, 1, 1, 1));

            Assert.Empty(orc.DiscoveredWeaknesses);
            CombatActionResult res1 = session.ExecuteMeleeAttack("orc_warrior");
            Assert.True(res1.Success);
            Assert.True(res1.HitWeakness);
            Assert.False(res1.TriggeredBreak);
            Assert.Equal(1, res1.ShieldDamageDealt);
            Assert.Equal(3, orc.CurrentShields);
            Assert.Contains(CombatDamageTag.Pierce, orc.DiscoveredWeaknesses);
            Assert.Equal(6, res1.DamageDealt);

            session.EndTurn();
            session.EndTurn();

            CombatActionResult res2 = session.ExecuteMeleeAttack("orc_warrior");
            Assert.True(res2.Success);
            Assert.True(res2.HitWeakness);
            Assert.Equal(2, res2.ShieldDamageDealt); // CriticalHit strips 2 shields
            Assert.Equal(1, orc.CurrentShields);
        }

        [Fact]
        public void ShieldBreak_StaggersTarget_InterruptsTelegraph_Deals50PctBonus_AndRecoversAfterTurn()
        {
            CombatGrid grid = new CombatGrid(8, 8);
            CombatantState knight = CreateHero("hero_knight", "Aldric", "Knight", new GridCoord(3, 4), weaponTag: CombatDamageTag.Blunt);
            knight.WeaponDice = "1d4+3"; // roll 1 + 1 brawn = 5 base -> 6 with weakness
            knight.MeleeApCost = 3; // allow 2 swings in 6 AP turn
            CombatantState skeleton = CreateMonsterFromDef("skeletal_warrior", "Skeletal Warrior", new GridCoord(4, 4), hp: 50, isUndead: true, dexterity: 10);
            skeleton.CurrentShields = 1;
            skeleton.SetTelegraph("Heavy Cleave", knight.Id);

            // Swing 1: 5 * 1.25 = 6 dmg -> breaks shield!
            // Swing 2: 5 * 1.5 (broken) = 8 -> 8 * 1.25 (weakness) = 10 dmg!
            TacticalCombatSession session = new TacticalCombatSession(
                grid,
                new[] { knight, skeleton },
                roller: new QueuedDiceRoller(30, 1, 30, 1));

            CombatActionResult breakHit = session.ExecuteMeleeAttack(skeleton.Id);
            Assert.True(breakHit.Success);
            Assert.True(breakHit.HitWeakness);
            Assert.True(breakHit.TriggeredBreak);
            Assert.Equal(skeleton.Id, breakHit.BrokenTargetId);
            Assert.True(breakHit.InterruptedTelegraph);
            Assert.True(skeleton.IsBroken);
            Assert.False(skeleton.HasActiveTelegraph);
            Assert.True(skeleton.Conditions.Has(CharConditionId.Helpless));

            // Follow-up hit while broken deals +50% bonus damage (and +25% weakness).
            CombatActionResult followUp = session.ExecuteMeleeAttack(skeleton.Id);
            Assert.True(followUp.Success);
            Assert.Equal(10, followUp.DamageDealt);
            Assert.Equal(34, skeleton.Hp); // 50 - 6 - 10 = 34

            // Advance to skeleton's turn: it is Helpless so it skips its turn, then recovers shields cleanly!
            session.EndTurn();
            Assert.Equal(skeleton.Id, session.CurrentActorId);
            CombatActionResult skelSkip = session.ExecuteMonsterAiTurn();
            Assert.True(skelSkip.Success);
            Assert.Contains("incapacitated", skelSkip.Message);
            Assert.False(skeleton.IsBroken);
            Assert.Equal(skeleton.MaxShields, skeleton.CurrentShields);
            Assert.False(skeleton.Conditions.Has(CharConditionId.Helpless));
        }

        [Fact]
        public void ShoveIntoWall_StripsShield_TriggersBreak_AndInterruptsTelegraph()
        {
            CombatGrid grid = new CombatGrid(8, 8);
            grid.SetBlocked(5, 4, blocksLos: true);

            CombatantState knight = CreateHero("hero_knight", "Aldric", "Knight", new GridCoord(3, 4));
            CombatantState orc = CreateMonsterFromDef("orc_warrior", "Orc Warrior", new GridCoord(4, 4), hp: 40, dexterity: 10);
            orc.CurrentShields = 1;
            orc.SetTelegraph("Heavy Cleave", knight.Id);

            // Roll 10 (shove succeeds), crush dmg 1d4 -> 3
            TacticalCombatSession session = new TacticalCombatSession(
                grid,
                new[] { knight, orc },
                roller: new QueuedDiceRoller(10, 3));

            CombatActionResult shove = session.TryShove(orc.Id);
            Assert.True(shove.Success);
            Assert.True(shove.TriggeredBreak);
            Assert.True(shove.InterruptedTelegraph);
            Assert.Equal(1, shove.ShieldDamageDealt);
            Assert.True(orc.IsBroken);
            Assert.False(orc.HasActiveTelegraph);
        }

        [Fact]
        public void MonsterTelegraph_Executes150PctChargedMoveNextTurn_AndPredictsIntent()
        {
            CombatGrid grid = new CombatGrid(8, 8);
            CombatantState knight = CreateHero("hero_knight", "Aldric", "Knight", new GridCoord(3, 4), hp: 50, dex: 10);
            CombatantState orc = CreateMonsterFromDef("orc_warrior", "Orc Warrior", new GridCoord(4, 4), hp: 40, role: "Bruiser", dexterity: 20);
            orc.SetTelegraph("Heavy Cleave", knight.Id);

            // 1d8 roll 6 + damageBonus 2 = 8 -> 1.5x = 12 damage!
            TacticalCombatSession session = new TacticalCombatSession(
                grid,
                new[] { knight, orc },
                roller: new QueuedDiceRoller(6));

            EnemyIntentPrediction intent = session.PredictNextIntent(orc.Id);
            Assert.Equal("Heavy Cleave", intent.ActionType);
            Assert.Equal(knight.Id, intent.TargetId);

            CombatActionResult res = session.ExecuteMonsterAiTurn();
            Assert.True(res.Success);
            Assert.Equal(12, res.DamageDealt);
            Assert.Equal(38, knight.Hp);
            Assert.False(orc.HasActiveTelegraph);
        }

        [Fact]
        public void ClassSkillCatalog_Has18Skills_3PerClass_AndInfersFromHeroId()
        {
            Assert.Equal(18, ClassSkillCatalog.AllSkills.Count);

            string[] classes = { "Knight", "Paladin", "Ranger", "Rogue", "Cleric", "Mage" };
            string[] heroIds = { "hero_knight", "hero_paladin", "hero_ranger", "hero_rogue", "hero_cleric", "hero_mage" };
            for (int i = 0; i < classes.Length; i++)
            {
                IReadOnlyList<ClassSkillDefinition> lv1 = ClassSkillCatalog.GetUnlockedSkillsForHero(heroIds[i], 1, null);
                IReadOnlyList<ClassSkillDefinition> lv2 = ClassSkillCatalog.GetUnlockedSkillsForHero(heroIds[i], 2, null);
                Assert.Equal(2, lv1.Count);
                Assert.Equal(3, lv2.Count);

                PartyMemberState m = new PartyMemberState(new HeroPresetData(heroIds[i], classes[i], archetype: string.Empty, level: 2));
                Assert.Equal(3, m.GetUnlockedClassSkills().Count);
                CombatantState combatant = CombatantState.FromHero(m, new GridCoord(0, 0));
                Assert.Equal(3, combatant.ActiveClassSkillIds.Count);
            }
        }

        [Fact]
        public void KnightSkills_ShieldBash_IronBulwark_WhirlwindCleave_Work()
        {
            CombatGrid grid = new CombatGrid(8, 8);
            grid.SetBlocked(5, 4, blocksLos: true);

            CombatantState knight = CreateHero("hero_knight", "Aldric", "Knight", new GridCoord(3, 4), level: 2, dex: 20);
            CombatantState skeleton = CreateMonsterFromDef("skeletal_warrior", "Skeletal Warrior", new GridCoord(4, 4), hp: 40, isUndead: true, dexterity: 10);
            CombatantState goblin = CreateMonsterFromDef("goblin", "Goblin", new GridCoord(3, 5), hp: 30, dexterity: 10);

            TacticalCombatSession session = new TacticalCombatSession(
                grid,
                new[] { knight, skeleton, goblin },
                roller: new DeterministicDiceRoller(0x11223344UL));

            // Shield Bash (2 AP): knocks skeleton into wall -> Blunt weakness + ShieldDamageBonus + wall crush breaks all 3 shields!
            CombatActionResult bash = session.ExecuteClassSkill(knight.Id, "knight_shield_bash", skeleton.Position);
            Assert.True(bash.Success);
            Assert.True(bash.HitWeakness);
            Assert.True(bash.TriggeredBreak);
            Assert.True(bash.ShieldDamageDealt >= 2);

            // Iron Bulwark (2 AP): buffs knight and hinders adjacent goblin
            CombatActionResult taunt = session.ExecuteClassSkill(knight.Id, "knight_iron_taunt", knight.Position);
            Assert.True(taunt.Success);
            Assert.True(knight.Conditions.Has(CharConditionId.DefenseBonus));
            Assert.True(knight.Conditions.Has(CharConditionId.ShieldFromHits));
            Assert.True(goblin.Conditions.Has(CharConditionId.HinderedAttacks));

            // Advance 2 rounds to test Whirlwind Cleave (4 AP) hitting both enemies
            session.EndTurn();
            session.EndTurn();
            session.EndTurn();
            CombatActionResult cleave = session.ExecuteClassSkill(knight.Id, "knight_whirlwind_cleave", knight.Position);
            Assert.True(cleave.Success);
            Assert.True(cleave.DamageDealt > 0);
            Assert.True(goblin.Hp < 30);
        }

        [Fact]
        public void PaladinSkills_RadiantSmite_AegisWard_JudgmentSeal_Work()
        {
            CombatGrid grid = new CombatGrid(8, 8);
            CombatantState paladin = CreateHero("hero_paladin", "Seraphina", "Paladin", new GridCoord(3, 4), level: 2, hp: 20, sp: 20, dex: 20);
            paladin.Hp = 15;
            CombatantState zombie = CreateMonsterFromDef("zombie", "Zombie", new GridCoord(4, 4), hp: 50, isUndead: true, dexterity: 10);

            TacticalCombatSession session = new TacticalCombatSession(
                grid,
                new[] { paladin, zombie },
                roller: new QueuedDiceRoller(4, 4, 3, 4));

            CombatActionResult smite = session.ExecuteClassSkill(paladin.Id, "paladin_radiant_smite", zombie.Position);
            Assert.True(smite.Success);
            Assert.True(smite.HitWeakness);
            Assert.Equal(2, smite.ShieldDamageDealt); // 1 weakness + 1 ShieldDamageBonus vs Undead

            CombatActionResult ward = session.ExecuteClassSkill(paladin.Id, "paladin_aegis_ward", paladin.Position);
            Assert.True(ward.Success);
            Assert.True(paladin.Conditions.Has(CharConditionId.DefenseBonus));
            Assert.True(paladin.Conditions.Has(CharConditionId.ProtectionFromEvil));
            Assert.True(paladin.Hp > 15);

            session.EndTurn();
            session.EndTurn();

            CombatActionResult seal = session.ExecuteClassSkill(paladin.Id, "paladin_judgment_seal", zombie.Position);
            Assert.True(seal.Success);
            Assert.Equal(zombie.Weaknesses.Count, zombie.DiscoveredWeaknesses.Count);
            Assert.True(zombie.Conditions.Has(CharConditionId.HinderedDefense));
        }

        [Fact]
        public void RangerSkills_PinningShot_HuntersMark_ArrowVolley_Work()
        {
            CombatGrid grid = new CombatGrid(10, 10);
            CombatantState ranger = CreateHero("hero_ranger", "Kaelen", "Ranger", new GridCoord(1, 4), level: 2, dex: 20);
            CombatantState frog = CreateMonsterFromDef("giant_frog", "Giant Frog", new GridCoord(6, 4), hp: 40, dexterity: 10);

            TacticalCombatSession session = new TacticalCombatSession(
                grid,
                new[] { ranger, frog },
                roller: new DeterministicDiceRoller(0x55667788UL));

            CombatActionResult mark = session.ExecuteClassSkill(ranger.Id, "ranger_hunters_mark", frog.Position);
            Assert.True(mark.Success);
            Assert.Equal(frog.Weaknesses.Count, frog.DiscoveredWeaknesses.Count);
            Assert.True(frog.Conditions.Has(CharConditionId.HinderedDefense));

            CombatActionResult pin = session.ExecuteClassSkill(ranger.Id, "ranger_pinning_shot", frog.Position);
            Assert.True(pin.Success);
            Assert.True(pin.HitWeakness);
            Assert.True(pin.TriggeredBreak);
            Assert.True(frog.Conditions.Has(CharConditionId.Slow));

            session.EndTurn();
            session.EndTurn();

            CombatActionResult volley = session.ExecuteClassSkill(ranger.Id, "ranger_volley_rain", frog.Position);
            Assert.True(volley.Success);
            Assert.True(volley.DamageDealt > 0);
        }

        [Fact]
        public void RogueSkills_ShadowBackstab_SmokeBomb_VenomBlade_Work()
        {
            CombatGrid grid = new CombatGrid(8, 8);
            CombatantState rogue = CreateHero("hero_rogue", "Vex", "Rogue", new GridCoord(3, 4), level: 2, dex: 20);
            CombatantState knight = CreateHero("hero_knight", "Aldric", "Knight", new GridCoord(5, 4), level: 2, dex: 12);
            CombatantState bandit = CreateMonsterFromDef("bandit", "Bandit", new GridCoord(4, 4), hp: 50, dexterity: 10);

            TacticalCombatSession session = new TacticalCombatSession(
                grid,
                new[] { rogue, knight, bandit },
                roller: new QueuedDiceRoller(20, 25, 5, 4, 4));

            // Backstab while flanking with Aldric -> Advantage roll + Pierce damage
            CombatActionResult backstab = session.ExecuteClassSkill(rogue.Id, "rogue_backstab", bandit.Position);
            Assert.True(backstab.Success);
            Assert.True(backstab.DamageDealt > 0);

            // Smoke Bomb (2 AP) -> SteamCloud surface & Invisible
            CombatActionResult smoke = session.ExecuteClassSkill(rogue.Id, "rogue_smoke_bomb", bandit.Position);
            Assert.True(smoke.Success);
            Assert.True(rogue.Conditions.Has(CharConditionId.Invisible));
            Assert.Equal(SurfaceType.SteamCloud, grid.GetSurface(bandit.Position));

            session.EndTurn();
            session.EndTurn();
            session.EndTurn();

            CombatActionResult venom = session.ExecuteClassSkill(rogue.Id, "rogue_venom_blade", bandit.Position);
            Assert.True(venom.Success);
            Assert.True(venom.HitWeakness); // Bandit weak to Slash
            Assert.True(bandit.Conditions.Has(CharConditionId.Poisoned));
        }

        [Fact]
        public void ClericSkills_TurnUndead_SacredMend_SanctuaryWard_Work()
        {
            CombatGrid grid = new CombatGrid(8, 8);
            CombatantState cleric = CreateHero("hero_cleric", "Liora", "Cleric", new GridCoord(2, 4), level: 2, hp: 30, sp: 25, dex: 20);
            cleric.Hp = 10;
            cleric.Conditions.Apply(CharConditionId.Poisoned, 2, 3);
            cleric.Conditions.Apply(CharConditionId.Burning, 1, 2);
            CombatantState skeleton = CreateMonsterFromDef("skeletal_warrior", "Skeletal Warrior", new GridCoord(4, 4), hp: 40, isUndead: true, dexterity: 10);

            TacticalCombatSession session = new TacticalCombatSession(
                grid,
                new[] { cleric, skeleton },
                roller: new QueuedDiceRoller(4, 4, 95, 5, 5, 95)); // 95 keeps skeleton RunsAway through EndTurn save check

            CombatActionResult turn = session.ExecuteClassSkill(cleric.Id, "cleric_turn_undead", skeleton.Position);
            Assert.True(turn.Success);
            Assert.True(turn.HitWeakness);
            Assert.Equal(2, turn.ShieldDamageDealt);
            Assert.True(skeleton.Conditions.Has(CharConditionId.RunsAway));

            CombatActionResult mend = session.ExecuteClassSkill(cleric.Id, "cleric_sacred_mend", cleric.Position);
            Assert.True(mend.Success);
            Assert.True(mend.HealingDone > 0);
            Assert.False(cleric.Conditions.Has(CharConditionId.Poisoned));
            Assert.False(cleric.Conditions.Has(CharConditionId.Burning));

            session.EndTurn();
            session.EndTurn();

            CombatActionResult sanctuary = session.ExecuteClassSkill(cleric.Id, "cleric_sanctuary_ward", cleric.Position);
            Assert.True(sanctuary.Success);
            Assert.True(cleric.Conditions.Has(CharConditionId.ShieldFromHits));
            Assert.True(cleric.Conditions.Has(CharConditionId.ShieldFromProjectiles));
            Assert.True(cleric.Conditions.Has(CharConditionId.Regenerating));
        }

        [Fact]
        public void MageSkills_FrostLance_ArcLightningOnWater_ArcaneDispel_AndCooldownsWork()
        {
            CombatGrid grid = new CombatGrid(10, 10);
            grid.SetSurface(5, 4, SurfaceType.Water, -1);

            CombatantState mage = CreateHero("hero_mage", "Theron", "Mage", new GridCoord(2, 4), level: 2, sp: 30, dex: 20);
            CombatantState orc = CreateMonsterFromDef("orc_warrior", "Orc Warrior", new GridCoord(5, 4), hp: 60, role: "Bruiser", dexterity: 10);
            orc.Conditions.Apply(CharConditionId.DefenseBonus, 1, 3);
            CombatantState frog = CreateMonsterFromDef("giant_frog", "Giant Frog", new GridCoord(6, 4), hp: 40, dexterity: 10);

            TacticalCombatSession session = new TacticalCombatSession(
                grid,
                new[] { mage, orc, frog },
                roller: new DeterministicDiceRoller(0x99AABBCCUL));

            // Arc Lightning on water electrifies water & chains to nearby frog
            CombatActionResult arc = session.ExecuteClassSkill(mage.Id, "mage_arc_lightning", orc.Position);
            Assert.True(arc.Success);
            Assert.Equal(SurfaceType.ElectrifiedWater, grid.GetSurface(5, 4));
            Assert.True(frog.Hp < 40);

            // Cooldown prevents casting Arc Lightning twice in a row
            ClassSkillPreview cdPreview = session.PreviewClassSkill(mage.Id, "mage_arc_lightning", orc.Position);
            Assert.False(cdPreview.CanExecute);
            Assert.Contains("cooldown", cdPreview.Reason);

            // Frost Lance (3 AP) hits Cold weakness on Orc, applies Slow, and creates Ice surface
            CombatActionResult frost = session.ExecuteClassSkill(mage.Id, "mage_frost_lance", orc.Position);
            Assert.True(frost.Success);
            Assert.True(frost.HitWeakness);
            Assert.True(orc.Conditions.Has(CharConditionId.Slow));
            Assert.Equal(SurfaceType.Ice, grid.GetSurface(5, 4));

            // Pass turns so Mage gets Turn 2 and can cast Arcane Dispel
            session.EndTurn();
            session.EndTurn();
            session.EndTurn();

            CombatActionResult dispel = session.ExecuteClassSkill(mage.Id, "mage_arcane_dispel", orc.Position);
            Assert.True(dispel.Success);
            Assert.False(orc.Conditions.Has(CharConditionId.DefenseBonus));
            Assert.True(dispel.ShieldDamageDealt >= 1);
        }
    }
}

using System;
using System.Collections.Generic;
using RealmzCore.Data;

namespace RealmzCore.Exploration
{
    public enum ScenarioEventKind
    {
        StoryChoice = 0,
        TownRumor = 1,
        TrapChest = 2,
        LockedDoor = 3,
        SecretDiscovery = 4,
        BossEncounter = 5
    }

    public enum ScenarioSkillStat
    {
        None = 0,
        Brawn = 1,
        Knowledge = 2,
        Judgment = 3,
        Agility = 4,
        Vitality = 5,
        Luck = 6
    }

    public sealed class ScenarioChoiceOption
    {
        public ScenarioChoiceOption(
            string id,
            string label,
            ScenarioSkillStat skillStat = ScenarioSkillStat.None,
            int skillDc = 0,
            bool rogueAdvantage = false,
            string requiredFlag = "",
            string excludeFlag = "",
            int goldCost = 0,
            string setFlag = "",
            int goldDelta = 0,
            int xpDelta = 0,
            int rewardItemId = 0,
            int fatigueDelta = 0,
            int healParty = 0,
            int damageOnFail = 0,
            int triggerBattleId = 0,
            string successText = "",
            string failureText = "")
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Label = label ?? string.Empty;
            SkillStat = skillStat;
            SkillDc = Math.Max(0, skillDc);
            RogueAdvantage = rogueAdvantage;
            RequiredFlag = requiredFlag ?? string.Empty;
            ExcludeFlag = excludeFlag ?? string.Empty;
            GoldCost = Math.Max(0, goldCost);
            SetFlag = setFlag ?? string.Empty;
            GoldDelta = goldDelta;
            XpDelta = Math.Max(0, xpDelta);
            RewardItemId = Math.Max(0, rewardItemId);
            FatigueDelta = fatigueDelta;
            HealParty = Math.Max(0, healParty);
            DamageOnFail = Math.Max(0, damageOnFail);
            TriggerBattleId = Math.Max(0, triggerBattleId);
            SuccessText = successText ?? string.Empty;
            FailureText = failureText ?? string.Empty;
        }

        public string Id { get; }
        public string Label { get; }
        public ScenarioSkillStat SkillStat { get; }
        public int SkillDc { get; }
        public bool RogueAdvantage { get; }
        public string RequiredFlag { get; }
        public string ExcludeFlag { get; }
        public int GoldCost { get; }
        public string SetFlag { get; }
        public int GoldDelta { get; }
        public int XpDelta { get; }
        public int RewardItemId { get; }
        public int FatigueDelta { get; }
        public int HealParty { get; }
        public int DamageOnFail { get; }
        public int TriggerBattleId { get; }
        public string SuccessText { get; }
        public string FailureText { get; }
    }

    public sealed class ScenarioEventNode
    {
        public ScenarioEventNode(
            string eventId,
            string mapId,
            GridCoord coord,
            ScenarioEventKind kind,
            string title,
            string description,
            string oneTimeFlag = "",
            IReadOnlyList<ScenarioChoiceOption>? choices = null)
        {
            EventId = eventId ?? throw new ArgumentNullException(nameof(eventId));
            MapId = mapId ?? string.Empty;
            Coord = coord;
            Kind = kind;
            Title = title ?? string.Empty;
            Description = description ?? string.Empty;
            OneTimeFlag = oneTimeFlag ?? string.Empty;
            Choices = choices ?? Array.Empty<ScenarioChoiceOption>();
        }

        public string EventId { get; }
        public string MapId { get; }
        public GridCoord Coord { get; }
        public ScenarioEventKind Kind { get; }
        public string Title { get; }
        public string Description { get; }
        public string OneTimeFlag { get; }
        public IReadOnlyList<ScenarioChoiceOption> Choices { get; }
    }

    public sealed class ScenarioChoiceResolution
    {
        public ScenarioChoiceResolution(
            bool success,
            string eventId,
            string choiceId,
            int rolledD20,
            int rollTotal,
            int dc,
            bool usedAdvantage,
            string message,
            int goldDelta = 0,
            int xpDelta = 0,
            int rewardItemId = 0,
            int triggerBattleId = 0,
            string flagSet = "")
        {
            Success = success;
            EventId = eventId ?? string.Empty;
            ChoiceId = choiceId ?? string.Empty;
            RolledD20 = rolledD20;
            RollTotal = rollTotal;
            Dc = dc;
            UsedAdvantage = usedAdvantage;
            Message = message ?? string.Empty;
            GoldDelta = goldDelta;
            XpDelta = xpDelta;
            RewardItemId = rewardItemId;
            TriggerBattleId = triggerBattleId;
            FlagSet = flagSet ?? string.Empty;
        }

        public bool Success { get; }
        public string EventId { get; }
        public string ChoiceId { get; }
        public int RolledD20 { get; }
        public int RollTotal { get; }
        public int Dc { get; }
        public bool UsedAdvantage { get; }
        public string Message { get; }
        public int GoldDelta { get; }
        public int XpDelta { get; }
        public int RewardItemId { get; }
        public int TriggerBattleId { get; }
        public string FlagSet { get; }
    }

    public static class ScenarioEventCatalog
    {
        public static readonly IReadOnlyList<ScenarioEventNode> AllEvents = new[]
        {
            // land_0 (8 authentic City of Bywater events)
            new ScenarioEventNode(
                eventId: "inn_rumors",
                mapId: "land_0",
                coord: new GridCoord(10, 12),
                kind: ScenarioEventKind.TownRumor,
                title: "Bywater Inn Rumor Table",
                description: "Veteran caravan guards huddle by the hearth of the Bywater Fine Tavern, speaking in hushed tones about the old crypt beneath Thornwood.",
                oneTimeFlag: "heard_crypt_rumor",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "buy_ale",
                        label: "Buy a round of ale (5g) and listen closely",
                        skillStat: ScenarioSkillStat.None,
                        goldCost: 5,
                        setFlag: "heard_crypt_rumor",
                        xpDelta: 25,
                        successText: "A scarred scout leans in: 'The undead in Bywater Crypt shudder at Blunt steel, Holy light, and Fire. Beware the Crypt Lord's Grave Cleave!'"),
                    new ScenarioChoiceOption(
                        id: "question_guards",
                        label: "Press the travelers for crypt details (Judgment DC 11)",
                        skillStat: ScenarioSkillStat.Judgment,
                        skillDc: 11,
                        setFlag: "heard_crypt_rumor",
                        xpDelta: 35,
                        successText: "Your steady tone earns their trust: the Crypt Lord's bone ward yields to Holy blessings, maces, and flame.",
                        failureText: "The guards clamp their mouths shut and turn back to their mugs."),
                    new ScenarioChoiceOption(
                        id: "leave_table",
                        label: "Leave the rumor table",
                        skillStat: ScenarioSkillStat.None,
                        successText: "You step back into the Bywater plaza.")
                }),

            new ScenarioEventNode(
                eventId: "magistrate_dispatch",
                mapId: "land_0",
                coord: new GridCoord(16, 8),
                kind: ScenarioEventKind.StoryChoice,
                title: "Magistrate's Sealed Dispatch",
                description: "A wax-sealed ledger rests beside the Bywater notice post, stamped with the Magistrate's ciphered crest.",
                oneTimeFlag: "quest_shadow_completed",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "accept_shadow_quest",
                        label: "Accept Quest: Shadow Beneath Bywater",
                        skillStat: ScenarioSkillStat.None,
                        excludeFlag: "quest_shadow_accepted",
                        setFlag: "quest_shadow_accepted",
                        xpDelta: 20,
                        successText: "You accept the Magistrate's commission: enter Bywater Cavern (89, 48) and destroy the Crypt Lord! (Press [J] anytime for your Quest Journal.)"),
                    new ScenarioChoiceOption(
                        id: "turnin_shadow_quest",
                        label: "Turn In Quest: Shadow Beneath Bywater (Crypt Lord Slain!)",
                        skillStat: ScenarioSkillStat.None,
                        requiredFlag: "crypt_lord_defeated",
                        excludeFlag: "quest_shadow_completed",
                        setFlag: "quest_shadow_completed",
                        goldDelta: 250,
                        xpDelta: 300,
                        rewardItemId: 913,
                        successText: "The Magistrate seals the ledger in awe! You receive 250g, 300 XP, and a Consecrated Buckler."),
                    new ScenarioChoiceOption(
                        id: "decipher_ledger",
                        label: "Decipher the magistrate's margin cipher (Knowledge DC 11)",
                        skillStat: ScenarioSkillStat.Knowledge,
                        skillDc: 11,
                        excludeFlag: "magistrate_dispatch_read",
                        setFlag: "magistrate_dispatch_read",
                        goldDelta: 30,
                        xpDelta: 40,
                        successText: "You decode a hidden requisition slip worth 30 gold at the Bywater treasury and learn of goblin supply trails.",
                        failureText: "The archaic shorthand resists your reading, leaving only the public bounty writ."),
                    new ScenarioChoiceOption(
                        id: "claim_writ",
                        label: "Take the standard frontier patrol writ",
                        skillStat: ScenarioSkillStat.None,
                        excludeFlag: "magistrate_dispatch_read",
                        setFlag: "magistrate_dispatch_read",
                        goldDelta: 15,
                        xpDelta: 20,
                        successText: "You pocket the sealed patrol writ and a 15 gold travel stipend.")
                }),

            new ScenarioEventNode(
                eventId: "temple_acolyte_ward",
                mapId: "land_0",
                coord: new GridCoord(9, 16),
                kind: ScenarioEventKind.StoryChoice,
                title: "Temple Acolyte's Blessing",
                description: "An acolyte tends the brazier outside the Bywater shrine, offering a quiet prayer of endurance for those bound for the wilds.",
                oneTimeFlag: "temple_blessed",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "pray_ward",
                        label: "Kneel and invoke the Shrine's ward (Judgment DC 11)",
                        skillStat: ScenarioSkillStat.Judgment,
                        skillDc: 11,
                        setFlag: "temple_blessed",
                        xpDelta: 30,
                        fatigueDelta: -20,
                        healParty: 8,
                        successText: "Warm golden light washes over the party, mending wounds and lifting travel fatigue.",
                        failureText: "The evening breeze scatters the incense; you rise unharmed but unblessed."),
                    new ScenarioChoiceOption(
                        id: "offer_tithe",
                        label: "Offer 15g alms for a consecrated blessing",
                        skillStat: ScenarioSkillStat.None,
                        goldCost: 15,
                        setFlag: "temple_blessed",
                        xpDelta: 25,
                        fatigueDelta: -25,
                        healParty: 10,
                        successText: "The acolyte anoints your brow with temple oil, restoring vigor and soothing every bruise.")
                }),

            new ScenarioEventNode(
                eventId: "smuggler_cache",
                mapId: "land_0",
                coord: new GridCoord(49, 61),
                kind: ScenarioEventKind.TrapChest,
                title: "Riverside Smuggler's Locked Cache",
                description: "Half-buried in river reeds sits an iron-banded chest rigged with a hair-trigger spring. Your inspection has detected a trap!",
                oneTimeFlag: "smuggler_cache_opened",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "disarm_trap",
                        label: "Disarm the spring needle trap (Agility DC 12, Rogue Advantage)",
                        skillStat: ScenarioSkillStat.Agility,
                        skillDc: 12,
                        rogueAdvantage: true,
                        excludeFlag: "smuggler_trap_disarmed",
                        setFlag: "smuggler_trap_disarmed",
                        xpDelta: 40,
                        damageOnFail: 4,
                        successText: "You have been successful at disarming the trap.",
                        failureText: "A rusted needle snaps against your gauntlet, grazing the party for 4 damage!"),
                    new ScenarioChoiceOption(
                        id: "pick_lock",
                        label: "Pick the corroded padlock (Agility DC 12, Rogue Advantage)",
                        skillStat: ScenarioSkillStat.Agility,
                        skillDc: 12,
                        rogueAdvantage: true,
                        requiredFlag: "smuggler_trap_disarmed",
                        setFlag: "smuggler_cache_opened",
                        goldDelta: 65,
                        xpDelta: 50,
                        rewardItemId: 905,
                        successText: "The lock is now open. Inside you claim 65 gold and Stalker Boots!",
                        failureText: "The lockpick slips inside the damp tumblers without catching."),
                    new ScenarioChoiceOption(
                        id: "pick_lock_armed",
                        label: "Pick the lock while the trap is still armed (Agility DC 14, Rogue Advantage)",
                        skillStat: ScenarioSkillStat.Agility,
                        skillDc: 14,
                        rogueAdvantage: true,
                        excludeFlag: "smuggler_trap_disarmed",
                        setFlag: "smuggler_cache_opened",
                        goldDelta: 65,
                        xpDelta: 50,
                        rewardItemId: 905,
                        damageOnFail: 5,
                        successText: "The lock is now open. Inside you claim 65 gold and Stalker Boots!",
                        failureText: "The needle trap fires as the tumbler resists, dealing 5 damage!"),
                    new ScenarioChoiceOption(
                        id: "force_cache",
                        label: "Wrench the iron hasp apart (Brawn DC 15)",
                        skillStat: ScenarioSkillStat.Brawn,
                        skillDc: 15,
                        setFlag: "smuggler_cache_opened",
                        goldDelta: 55,
                        xpDelta: 35,
                        damageOnFail: 6,
                        successText: "The lock is now open after a shattering wrench of iron! You gather 55 gold.",
                        failureText: "The hasp holds and the trap snaps shut on your fingers for 6 damage!")
                }),

            new ScenarioEventNode(
                eventId: "tollhouse_riddle",
                mapId: "land_0",
                coord: new GridCoord(36, 15),
                kind: ScenarioEventKind.StoryChoice,
                title: "Abandoned Tollhouse Riddle",
                description: "Carved into the stone lintel of the ruined tollhouse is an old guild cipher guarding a recessed strongbox.",
                oneTimeFlag: "tollhouse_riddle_solved",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "solve_cipher",
                        label: "Speak the road-warden's answer (Knowledge DC 12)",
                        skillStat: ScenarioSkillStat.Knowledge,
                        skillDc: 12,
                        setFlag: "tollhouse_riddle_solved",
                        goldDelta: 40,
                        xpDelta: 50,
                        rewardItemId: 908,
                        successText: "The stone catch slides open, revealing 40 gold and an Arcanist Signet!",
                        failureText: "The stone tumblers click once and remain sealed."),
                    new ScenarioChoiceOption(
                        id: "sift_ashes",
                        label: "Search the collapsed toll hearth (Luck DC 12)",
                        skillStat: ScenarioSkillStat.Luck,
                        skillDc: 12,
                        setFlag: "tollhouse_riddle_solved",
                        goldDelta: 25,
                        xpDelta: 25,
                        successText: "Beneath charred timbers you unearth a pouch of 25 silver-minted gold.",
                        failureText: "Only cold ash and broken slate turn up beneath the beams.")
                }),

            new ScenarioEventNode(
                eventId: "cursed_shrine",
                mapId: "land_0",
                coord: new GridCoord(21, 51),
                kind: ScenarioEventKind.StoryChoice,
                title: "Haunted Quarter Cursed Shrine",
                description: "Blackened moss clings to a cracked wayside altar in the Haunted Quarter, humming with restless malice.",
                oneTimeFlag: "cursed_shrine_purified",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "purify_altar",
                        label: "Consecrate the defiled altar (Judgment DC 13)",
                        skillStat: ScenarioSkillStat.Judgment,
                        skillDc: 13,
                        setFlag: "cursed_shrine_purified",
                        xpDelta: 75,
                        healParty: 6,
                        damageOnFail: 5,
                        successText: "The dark mist parts in a chime of silver light! The party recovers 6 HP and gains 75 XP.",
                        failureText: "A backlash of necrotic chill lashes the party for 5 damage!"),
                    new ScenarioChoiceOption(
                        id: "snatch_amulet",
                        label: "Snatch the silver amulet from the offering bowl (Agility DC 13, Rogue Advantage)",
                        skillStat: ScenarioSkillStat.Agility,
                        skillDc: 13,
                        rogueAdvantage: true,
                        setFlag: "cursed_shrine_purified",
                        xpDelta: 50,
                        rewardItemId: 911,
                        damageOnFail: 6,
                        successText: "With nimble precision you lift the Silver Sun Amulet before the ward triggers!",
                        failureText: "The cursed ward flares as your hand nears the bowl, burning the party for 6 damage!")
                }),

            new ScenarioEventNode(
                eventId: "meadow_herbs",
                mapId: "land_0",
                coord: new GridCoord(60, 52),
                kind: ScenarioEventKind.SecretDiscovery,
                title: "East Meadow Herbalist Patch",
                description: "Sheltered beside a mossy stone wall grows a rare cluster of moonleaf and silverroot.",
                oneTimeFlag: "meadow_herbs_gathered",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "harvest_herbs",
                        label: "Harvest and distill the medicinal herbs (Knowledge DC 11)",
                        skillStat: ScenarioSkillStat.Knowledge,
                        skillDc: 11,
                        setFlag: "meadow_herbs_gathered",
                        xpDelta: 35,
                        healParty: 6,
                        rewardItemId: 611,
                        successText: "You prepare a fresh Heal Small Wounds draught and tend minor wounds (+6 HP).",
                        failureText: "You bruise several stems while uprooting them, leaving the patch unusable."),
                    new ScenarioChoiceOption(
                        id: "bind_scrapes",
                        label: "Use broad leaves to bind cuts and catch breath",
                        skillStat: ScenarioSkillStat.None,
                        setFlag: "meadow_herbs_gathered",
                        healParty: 4,
                        fatigueDelta: -10,
                        xpDelta: 15,
                        successText: "Cool poultices restore 4 HP and ease 10% travel fatigue.")
                }),

            new ScenarioEventNode(
                eventId: "thornwood_stash",
                mapId: "land_0",
                coord: new GridCoord(64, 24),
                kind: ScenarioEventKind.SecretDiscovery,
                title: "Thornwood Scout Stash",
                description: "Faint ranger notches on an ancient oak mark a hollow root wrapped in oiled canvas.",
                oneTimeFlag: "thornwood_stash_looted",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "follow_marks",
                        label: "Read the scout trail-markers and open the cache (Agility DC 11, Rogue Advantage)",
                        skillStat: ScenarioSkillStat.Agility,
                        skillDc: 11,
                        rogueAdvantage: true,
                        setFlag: "thornwood_stash_looted",
                        goldDelta: 25,
                        xpDelta: 40,
                        rewardItemId: 805,
                        successText: "You recover a dry Torch, 25 gold, and scout notes on Thornwood goblin patrols.",
                        failureText: "Briars snag your pack before you can locate the hidden latch."),
                    new ScenarioChoiceOption(
                        id: "take_quiver",
                        label: "Claim the weatherproof arrow bundle",
                        skillStat: ScenarioSkillStat.None,
                        setFlag: "thornwood_stash_looted",
                        xpDelta: 20,
                        rewardItemId: 803,
                        successText: "You add a Quiver of Arrows to the party stash.")
                }),

            // dungeon_0 (4 authentic Bywater Cavern & Crypt events)
            new ScenarioEventNode(
                eventId: "cavern_tripwire",
                mapId: "dungeon_0",
                coord: new GridCoord(35, 72),
                kind: ScenarioEventKind.TrapChest,
                title: "Cavern Entrance Tripwire",
                description: "A taut brass wire stretches ankle-high across the damp flagstone archway. Your inspection has detected a trap!",
                oneTimeFlag: "cavern_tripwire_cleared",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "disarm_tripwire",
                        label: "Disarm the stone-drop tripwire (Agility DC 13, Rogue Advantage)",
                        skillStat: ScenarioSkillStat.Agility,
                        skillDc: 13,
                        rogueAdvantage: true,
                        setFlag: "cavern_tripwire_cleared",
                        xpDelta: 50,
                        damageOnFail: 5,
                        successText: "You have been successful at disarming the trap.",
                        failureText: "The wire snaps! Loose cavern slate rains down for 5 damage."),
                    new ScenarioChoiceOption(
                        id: "vault_tripwire",
                        label: "Vault cleanly over the anchor bolts (Agility DC 12)",
                        skillStat: ScenarioSkillStat.Agility,
                        skillDc: 12,
                        setFlag: "cavern_tripwire_cleared",
                        xpDelta: 30,
                        damageOnFail: 4,
                        successText: "The entire party clears the wire without disturbing the ceiling counterweight.",
                        failureText: "A boot catches the brass line, triggering a 4 damage rockfall!")
                }),

            new ScenarioEventNode(
                eventId: "crypt_reliquary",
                mapId: "dungeon_0",
                coord: new GridCoord(36, 78),
                kind: ScenarioEventKind.TrapChest,
                title: "Warded Crypt Reliquary",
                description: "An engraved bronze reliquary gleams in the torchlight, sealed by a twin-tumbler lock and poison-dart vent. Your inspection has detected a trap!",
                oneTimeFlag: "crypt_reliquary_opened",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "disarm_reliquary_trap",
                        label: "Jam the poison-dart vent (Agility DC 14, Rogue Advantage)",
                        skillStat: ScenarioSkillStat.Agility,
                        skillDc: 14,
                        rogueAdvantage: true,
                        excludeFlag: "crypt_reliquary_disarmed",
                        setFlag: "crypt_reliquary_disarmed",
                        xpDelta: 60,
                        damageOnFail: 6,
                        successText: "You have been successful at disarming the trap.",
                        failureText: "A barbed dart grazes the vanguard for 6 damage!"),
                    new ScenarioChoiceOption(
                        id: "pick_reliquary_lock",
                        label: "Pick the twin-tumbler lock (Agility DC 14, Rogue Advantage)",
                        skillStat: ScenarioSkillStat.Agility,
                        skillDc: 14,
                        rogueAdvantage: true,
                        requiredFlag: "crypt_reliquary_disarmed",
                        setFlag: "crypt_reliquary_opened",
                        goldDelta: 90,
                        xpDelta: 80,
                        rewardItemId: 912,
                        successText: "The lock is now open. Inside rests 90 gold and a gleaming Silvered Longsword!",
                        failureText: "The ancient tumblers hold fast against your picks."),
                    new ScenarioChoiceOption(
                        id: "pick_reliquary_direct",
                        label: "Pick lock without disarming vent (Agility DC 15, Rogue Advantage)",
                        skillStat: ScenarioSkillStat.Agility,
                        skillDc: 15,
                        rogueAdvantage: true,
                        excludeFlag: "crypt_reliquary_disarmed",
                        setFlag: "crypt_reliquary_opened",
                        goldDelta: 90,
                        xpDelta: 80,
                        rewardItemId: 902,
                        damageOnFail: 7,
                        successText: "The lock is now open. Inside lies 90 gold and Shadowstep Boots!",
                        failureText: "The dart trap fires point-blank as the pick slips, dealing 7 damage!")
                }),

            new ScenarioEventNode(
                eventId: "crypt_secret_alcove",
                mapId: "dungeon_0",
                coord: new GridCoord(56, 11),
                kind: ScenarioEventKind.SecretDiscovery,
                title: "Sunken Crypt Secret Alcove",
                description: "Cool air drafts through a hairline seam in the carved crypt masonry, hinting at a hidden burial niche.",
                oneTimeFlag: "crypt_secret_alcove_found",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "inspect_masonry",
                        label: "Trace the recessed flagstones (Knowledge DC 13)",
                        skillStat: ScenarioSkillStat.Knowledge,
                        skillDc: 13,
                        setFlag: "crypt_secret_alcove_found",
                        goldDelta: 110,
                        xpDelta: 90,
                        rewardItemId: 914,
                        successText: "A pivot stone yields, revealing 110 gold and a Crypt Ward Ring!",
                        failureText: "The masonry refuses to budge under your fingertips."),
                    new ScenarioChoiceOption(
                        id: "pry_masonry",
                        label: "Wedge open the mortar seam (Brawn DC 14)",
                        skillStat: ScenarioSkillStat.Brawn,
                        skillDc: 14,
                        setFlag: "crypt_secret_alcove_found",
                        goldDelta: 80,
                        xpDelta: 60,
                        damageOnFail: 4,
                        successText: "The stone slab grinds aside, uncovering 80 ancient gold pieces.",
                        failureText: "The crowbar slips against wet stone, bruising the vanguard for 4 damage.")
                }),

            new ScenarioEventNode(
                eventId: "crypt_lord_sanctum",
                mapId: "dungeon_0",
                coord: new GridCoord(75, 10),
                kind: ScenarioEventKind.BossEncounter,
                title: "Sanctum of the Crypt Lord",
                description: "Blue bale-fire flares across a blackened dais as the Crypt Lord rises in rusted plate, gripping a grave-forged greatsword.",
                oneTimeFlag: "crypt_lord_defeated",
                choices: new[]
                {
                    new ScenarioChoiceOption(
                        id: "invoke_crypt_lore",
                        label: "Call out the Crypt Lord's weaknesses (Requires Inn Rumor)",
                        skillStat: ScenarioSkillStat.None,
                        requiredFlag: "heard_crypt_rumor",
                        setFlag: "crypt_lord_engaged",
                        xpDelta: 50,
                        triggerBattleId: 138,
                        successText: "Armed with Bywater lore, the party braces for the Crypt Lord's Holy, Blunt, and Fire weaknesses!"),
                    new ScenarioChoiceOption(
                        id: "confront_crypt_lord",
                        label: "Confront the Crypt Lord",
                        skillStat: ScenarioSkillStat.None,
                        setFlag: "crypt_lord_engaged",
                        triggerBattleId: 138,
                        successText: "Steel rings in the dark as the Crypt Lord advances!")
                })
        };

        private static readonly Dictionary<string, ScenarioEventNode> ById = BuildById();

        private static Dictionary<string, ScenarioEventNode> BuildById()
        {
            Dictionary<string, ScenarioEventNode> map =
                new Dictionary<string, ScenarioEventNode>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < AllEvents.Count; i++)
            {
                map[AllEvents[i].EventId] = AllEvents[i];
            }

            return map;
        }

        public static ScenarioEventNode? GetById(string? eventId)
        {
            if (string.IsNullOrWhiteSpace(eventId))
            {
                return null;
            }

            return ById.TryGetValue(eventId.Trim(), out ScenarioEventNode? ev) ? ev : null;
        }

        public static IReadOnlyList<ScenarioEventNode> GetEventsForMap(string? mapId)
        {
            if (string.IsNullOrWhiteSpace(mapId))
            {
                return Array.Empty<ScenarioEventNode>();
            }

            List<ScenarioEventNode> list = new List<ScenarioEventNode>();
            for (int i = 0; i < AllEvents.Count; i++)
            {
                if (string.Equals(AllEvents[i].MapId, mapId, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(AllEvents[i]);
                }
            }

            return list;
        }
    }
}

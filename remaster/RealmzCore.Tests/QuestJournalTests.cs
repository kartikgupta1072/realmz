using System;
using System.Collections.Generic;
using System.IO;
using RealmzCore.Data;
using RealmzCore.Exploration;
using RealmzCore.Rules;
using Xunit;

namespace RealmzCore.Tests
{
    public class QuestJournalTests
    {
        private static string FindBywaterM1StreamingAssetsDir()
        {
            DirectoryInfo? current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                string candidate = Path.Combine(current.FullName, "remaster", "RealmzUnity", "Assets", "StreamingAssets", "bywater_m1");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }

                string directCandidate = Path.Combine(current.FullName, "RealmzUnity", "Assets", "StreamingAssets", "bywater_m1");
                if (Directory.Exists(directCandidate))
                {
                    return directCandidate;
                }

                current = current.Parent;
            }

            return @"C:\Users\karti\realmz\remaster\RealmzUnity\Assets\StreamingAssets\bywater_m1";
        }

        private static (ExplorationSession Session, BywaterM1Bundle Bundle) CreateTestSession(
            IDiceRoller? roller = null,
            string startMap = "land_0",
            GridCoord? startPos = null)
        {
            string dir = FindBywaterM1StreamingAssetsDir();
            BywaterM1Bundle bundle = BywaterJsonLoader.LoadFromDirectory(dir);
            PartyState party = PartyState.FromBundle(bundle);
            ExplorationSession session = new ExplorationSession(
                bundle.Maps,
                startMap,
                party,
                roller: roller ?? new QueuedDiceRoller(15, 15, 15, 15, 15, 15),
                startPosition: startPos,
                balanceOverrides: bundle.BalanceOverrides);
            return (session, bundle);
        }

        [Fact]
        public void StoryQuest_FullLifecycle_AvailableToCompleted_AndRejectsDoubleTurnIn()
        {
            (ExplorationSession session, BywaterM1Bundle bundle) = CreateTestSession();
            QuestJournalState journal = session.QuestJournal;

            // 1. Available
            ActiveQuestObjective available = journal.GetStoryQuestObjective("land_0");
            Assert.Equal("quest_shadow_beneath_bywater", available.QuestId);
            Assert.Equal("Shadow Beneath Bywater", available.Title);
            Assert.Equal(QuestStatus.Available, available.Status);
            Assert.Equal("land_0", available.TargetMapId);
            Assert.Equal(new GridCoord(16, 8), available.TargetCoord);
            Assert.Equal(0, available.ProgressCurrent);
            Assert.Equal(1, available.ProgressTarget);
            Assert.True(available.IsStoryQuest);
            Assert.Equal("250g | 300 XP | Consecrated Buckler", available.RewardSummary);

            // Cannot turn in prematurely
            Assert.False(journal.TryTurnInStoryQuest(session.Party, bundle.Items, out _));

            // 2. Accept -> land_0 target
            Assert.True(journal.AcceptStoryQuest());
            Assert.False(journal.AcceptStoryQuest());
            Assert.True(session.HasScenarioFlag("quest_shadow_accepted"));

            ActiveQuestObjective activeLand = journal.GetStoryQuestObjective("land_0");
            Assert.Equal(QuestStatus.Active, activeLand.Status);
            Assert.Equal("land_0", activeLand.TargetMapId);
            Assert.Equal(new GridCoord(89, 48), activeLand.TargetCoord);
            Assert.Contains("Ask Bywater Inn travelers", activeLand.OptionalLeadHint);
            Assert.Equal(0, activeLand.ProgressCurrent);

            // 3. Optional rumor updates lead hint & dungeon_0 target
            session.SetScenarioFlag("heard_crypt_rumor");
            ActiveQuestObjective activeDungeon = journal.GetStoryQuestObjective("dungeon_0");
            Assert.Equal(QuestStatus.Active, activeDungeon.Status);
            Assert.Equal("dungeon_0", activeDungeon.TargetMapId);
            Assert.Equal(new GridCoord(75, 10), activeDungeon.TargetCoord);
            Assert.Contains("Holy, Blunt & Fire", activeDungeon.OptionalLeadHint);

            // 4. Objective done -> ReadyToTurnIn on both dungeon_0 and land_0
            session.SetScenarioFlag("crypt_lord_defeated");
            ActiveQuestObjective readyDungeon = journal.GetStoryQuestObjective("dungeon_0");
            Assert.Equal(QuestStatus.ReadyToTurnIn, readyDungeon.Status);
            Assert.Equal("dungeon_0", readyDungeon.TargetMapId);
            Assert.Equal(new GridCoord(33, 72), readyDungeon.TargetCoord);
            Assert.Equal(1, readyDungeon.ProgressCurrent);
            Assert.Equal(1, readyDungeon.ProgressTarget);

            ActiveQuestObjective readyLand = journal.GetStoryQuestObjective("land_0");
            Assert.Equal(QuestStatus.ReadyToTurnIn, readyLand.Status);
            Assert.Equal("land_0", readyLand.TargetMapId);
            Assert.Equal(new GridCoord(16, 8), readyLand.TargetCoord);

            // 5. Turn in rewards 250g, 300 XP via AwardXp (pending level ups, no direct AddXp), item 913
            int goldBefore = session.Party.Gold;
            int totalXpBefore = 0;
            for (int i = 0; i < session.Party.Members.Count; i++)
            {
                totalXpBefore += session.Party.Members[i].Xp;
            }

            Assert.True(journal.TryTurnInStoryQuest(session.Party, bundle.Items, out string turnInMsg));
            Assert.Contains("250g", turnInMsg);
            Assert.Contains("300 XP", turnInMsg);
            Assert.Contains("Consecrated Buckler", turnInMsg);

            Assert.Equal(goldBefore + 250, session.Party.Gold);
            int totalXpAfter = 0;
            for (int i = 0; i < session.Party.Members.Count; i++)
            {
                totalXpAfter += session.Party.Members[i].Xp;
            }
            Assert.Equal(totalXpBefore + 300, totalXpAfter);
            Assert.Contains(session.Party.Stash, item => item.ItemId == 913 && item.IsIdentified);
            Assert.True(session.HasScenarioFlag("quest_shadow_completed"));

            // 6. Completed & reject double turn-in
            ActiveQuestObjective completed = journal.GetStoryQuestObjective("land_0");
            Assert.Equal(QuestStatus.Completed, completed.Status);
            Assert.Null(completed.TargetCoord);
            Assert.Equal(1, completed.ProgressCurrent);
            Assert.Equal(1, completed.ProgressTarget);

            Assert.False(journal.TryTurnInStoryQuest(session.Party, bundle.Items, out _));
            Assert.Equal(goldBefore + 250, session.Party.Gold);
        }

        [Fact]
        public void StoryQuest_TryTurnIn_UsesAwardXpForPendingLevelUp()
        {
            (ExplorationSession session, BywaterM1Bundle bundle) = CreateTestSession();
            PartyMemberState hero = session.Party.Members[0];
            int levelBefore = hero.Level;
            int needed = PartyMemberState.GetXpRequiredForLevel(levelBefore + 1) - hero.Xp;
            if (needed > 50)
            {
                hero.AwardXp(needed - 40);
            }

            session.SetScenarioFlag("crypt_lord_defeated");
            Assert.True(session.QuestJournal.TryTurnInStoryQuest(session.Party, bundle.Items, out _));

            // Level stays unapplied until LevelUpModal applies it; PendingLevelUps increments instead.
            Assert.Equal(levelBefore, hero.Level);
            Assert.True(hero.HasPendingLevelUp);
        }

        [Fact]
        public void ScenarioEvent_MagistrateDispatch_AcceptTurnInAndCipherChoicesWork()
        {
            (ExplorationSession session, _) = CreateTestSession(
                roller: new QueuedDiceRoller(18, 18, 18),
                startPos: new GridCoord(16, 8));

            ScenarioEventNode dispatch = session.TryGetInteractableEventAt(new GridCoord(16, 8))!;
            Assert.Equal("magistrate_dispatch", dispatch.EventId);
            Assert.Equal("quest_shadow_completed", dispatch.OneTimeFlag);

            // Turn-in is blocked before defeating Crypt Lord
            ScenarioChoiceResolution prematureTurnIn = session.ResolveScenarioChoice(dispatch, "turnin_shadow_quest");
            Assert.False(prematureTurnIn.Success);

            // Accept quest via scenario event
            ScenarioChoiceResolution acceptRes = session.ResolveScenarioChoice(dispatch, "accept_shadow_quest");
            Assert.True(acceptRes.Success);
            Assert.Equal(20, acceptRes.XpDelta);
            Assert.True(session.HasScenarioFlag("quest_shadow_accepted"));
            Assert.Equal(QuestStatus.Active, session.QuestJournal.GetStoryQuestObjective("land_0").Status);

            // Accepting again is blocked by excludeFlag
            ScenarioChoiceResolution reAccept = session.ResolveScenarioChoice(dispatch, "accept_shadow_quest");
            Assert.False(reAccept.Success);

            // Existing cipher/writ options still work cleanly
            ScenarioChoiceResolution decipher = session.ResolveScenarioChoice(dispatch, "decipher_ledger");
            Assert.True(decipher.Success);
            Assert.True(session.HasScenarioFlag("magistrate_dispatch_read"));
            Assert.False(session.ResolveScenarioChoice(dispatch, "claim_writ").Success);

            // Dispatch remains interactable until quest_shadow_completed
            Assert.NotNull(session.TryGetInteractableEventAt(new GridCoord(16, 8)));

            // Defeat Crypt Lord and turn in via scenario event
            session.SetScenarioFlag("crypt_lord_defeated");
            int goldBefore = session.Party.Gold;
            ScenarioChoiceResolution turnIn = session.ResolveScenarioChoice(dispatch, "turnin_shadow_quest");
            Assert.True(turnIn.Success);
            Assert.Equal(250, turnIn.GoldDelta);
            Assert.Equal(300, turnIn.XpDelta);
            Assert.Equal(913, turnIn.RewardItemId);
            Assert.Equal(goldBefore + 250, session.Party.Gold);
            Assert.Contains(session.Party.Stash, s => s.ItemId == 913);
            Assert.True(session.HasScenarioFlag("quest_shadow_completed"));
            Assert.Equal(QuestStatus.Completed, session.QuestJournal.GetStoryQuestObjective("land_0").Status);

            // One-time flag hides magistrate_dispatch after quest completion
            Assert.Null(session.TryGetInteractableEventAt(new GridCoord(16, 8)));
        }

        [Fact]
        public void Bounties_MonsterKillNormalizationCapAndTurnIn_WorkCorrectly()
        {
            (ExplorationSession session, BywaterM1Bundle bundle) = CreateTestSession();
            QuestJournalState journal = session.QuestJournal;

            Assert.Equal(4, journal.Bounties.Count);
            Assert.Equal(QuestStatus.Available, journal.GetBountyStatus("bounty_river_frogs"));
            Assert.Equal(0, journal.GetBountyProgress("bounty_river_frogs"));

            // Kills before accepting do not advance bounties
            Assert.Empty(journal.RecordMonsterKill("Giant Frog"));
            Assert.Equal(0, journal.GetBountyProgress("bounty_river_frogs"));

            // Accept all 4 bounties
            Assert.True(journal.AcceptBounty("bounty_river_frogs"));
            Assert.False(journal.AcceptBounty("bounty_river_frogs"));
            Assert.True(journal.AcceptBounty("bounty_road_goblins"));
            Assert.True(journal.AcceptBounty("bounty_cavern_undead"));
            Assert.True(journal.AcceptBounty("bounty_thornwood_orcs"));

            // Frog kills (4 required): mix display name & slug
            Assert.Empty(journal.RecordMonsterKill("Giant Frog"));
            Assert.Empty(journal.RecordMonsterKill("giant_frog"));
            Assert.Empty(journal.RecordMonsterKill("Giant Frog"));
            IReadOnlyList<string> readyFrog = journal.RecordMonsterKill("giant_frog");
            Assert.Single(readyFrog);
            Assert.Equal("Clear the Riverbed Frogs", readyFrog[0]);
            Assert.Equal(QuestStatus.ReadyToTurnIn, journal.GetBountyStatus("bounty_river_frogs"));

            // Extra frog kills cap at TargetCount (4) and do not re-emit ready title
            Assert.Empty(journal.RecordMonsterKill("Giant Frog"));
            Assert.Equal(4, journal.GetBountyProgress("bounty_river_frogs"));

            // Goblin kills (6 required): Raider, Archer, slugs
            Assert.Empty(journal.RecordMonsterKill("Goblin Raider"));
            Assert.Empty(journal.RecordMonsterKill("Goblin Archer"));
            Assert.Empty(journal.RecordMonsterKill("goblin_raider"));
            Assert.Empty(journal.RecordMonsterKill("goblin_archer"));
            Assert.Empty(journal.RecordMonsterKill("Goblin"));
            IReadOnlyList<string> readyGoblin = journal.RecordMonsterKill("Goblin Raider");
            Assert.Single(readyGoblin);
            Assert.Equal("Break the Road Goblin Ambush", readyGoblin[0]);

            // Skeletal Warrior kills (5 required): Skeleton Warrior / Skeletal Warrior / skeletal_warrior
            Assert.Empty(journal.RecordMonsterKill("Skeleton Warrior"));
            Assert.Empty(journal.RecordMonsterKill("Skeletal Warrior"));
            Assert.Empty(journal.RecordMonsterKill("skeleton_warrior"));
            Assert.Empty(journal.RecordMonsterKill("skeletal_warrior"));
            IReadOnlyList<string> readyUndead = journal.RecordMonsterKill("Skeleton Warrior");
            Assert.Single(readyUndead);
            Assert.Equal("Purge the Cavern Undead", readyUndead[0]);

            // Orc Warrior (3 required) - premature turn-in rejected after 2 kills
            Assert.Empty(journal.RecordMonsterKill("Orc Warrior"));
            Assert.Empty(journal.RecordMonsterKill("orc_warrior"));
            Assert.Equal(QuestStatus.Active, journal.GetBountyStatus("bounty_thornwood_orcs"));
            Assert.False(journal.TryTurnInBounty("bounty_thornwood_orcs", session.Party, bundle.Items, out _));

            IReadOnlyList<string> readyOrc = journal.RecordMonsterKill("Orc Warrior");
            Assert.Single(readyOrc);

            // Turn in frogs bounty: awards gold, XP via AwardXp, and reward item 905
            int goldBefore = session.Party.Gold;
            PartyMemberState hero = session.Party.Members[0];
            int heroLevelBefore = hero.Level;
            int need = PartyMemberState.GetXpRequiredForLevel(heroLevelBefore + 1) - hero.Xp;
            if (need > 20)
            {
                hero.AwardXp(need - 10);
            }

            Assert.True(journal.TryTurnInBounty("bounty_river_frogs", session.Party, bundle.Items, out string frogMsg));
            Assert.Contains("120g", frogMsg);
            Assert.Equal(goldBefore + 120, session.Party.Gold);
            Assert.Contains(session.Party.Stash, s => s.ItemId == 905 && s.IsIdentified);
            Assert.Equal(heroLevelBefore, hero.Level);
            Assert.True(hero.HasPendingLevelUp);
            Assert.Equal(QuestStatus.Completed, journal.GetBountyStatus("bounty_river_frogs"));

            // Double turn-in rejected
            Assert.False(journal.TryTurnInBounty("bounty_river_frogs", session.Party, bundle.Items, out _));
            Assert.Equal(goldBefore + 120, session.Party.Gold);
        }

        [Fact]
        public void GetPrimaryTrackedObjective_PrioritizesStoryThenReadyBountyThenActiveBounty()
        {
            (ExplorationSession session, _) = CreateTestSession();
            QuestJournalState journal = session.QuestJournal;

            // Initially no active/ready quest -> returns Available story quest
            ActiveQuestObjective initial = journal.GetPrimaryTrackedObjective("land_0");
            Assert.True(initial.IsStoryQuest);
            Assert.Equal(QuestStatus.Available, initial.Status);

            // Active bounty takes priority over Available story quest
            journal.AcceptBounty("bounty_cavern_undead");
            journal.RecordMonsterKill("Skeleton Warrior");
            ActiveQuestObjective activeBounty = journal.GetPrimaryTrackedObjective("land_0");
            Assert.False(activeBounty.IsStoryQuest);
            Assert.Equal("bounty_cavern_undead", activeBounty.QuestId);
            Assert.Equal(QuestStatus.Active, activeBounty.Status);
            Assert.Equal("dungeon_0", activeBounty.TargetMapId);
            Assert.Null(activeBounty.TargetCoord);
            Assert.Equal(1, activeBounty.ProgressCurrent);
            Assert.Equal(5, activeBounty.ProgressTarget);

            // ReadyToTurnIn bounty takes priority over Active bounty
            journal.AcceptBounty("bounty_river_frogs");
            for (int i = 0; i < 4; i++)
            {
                journal.RecordMonsterKill("Giant Frog");
            }
            ActiveQuestObjective readyBounty = journal.GetPrimaryTrackedObjective("land_0");
            Assert.False(readyBounty.IsStoryQuest);
            Assert.Equal("bounty_river_frogs", readyBounty.QuestId);
            Assert.Equal(QuestStatus.ReadyToTurnIn, readyBounty.Status);
            Assert.Equal("land_0", readyBounty.TargetMapId);
            Assert.Equal(new GridCoord(16, 8), readyBounty.TargetCoord);

            // Active story quest takes priority over ReadyToTurnIn bounty
            journal.AcceptStoryQuest();
            ActiveQuestObjective activeStory = journal.GetPrimaryTrackedObjective("land_0");
            Assert.True(activeStory.IsStoryQuest);
            Assert.Equal(QuestStatus.Active, activeStory.Status);

            // ReadyToTurnIn story quest takes priority
            session.SetScenarioFlag("crypt_lord_defeated");
            ActiveQuestObjective readyStory = journal.GetPrimaryTrackedObjective("dungeon_0");
            Assert.True(readyStory.IsStoryQuest);
            Assert.Equal(QuestStatus.ReadyToTurnIn, readyStory.Status);
            Assert.Equal(new GridCoord(33, 72), readyStory.TargetCoord);
        }

        [Fact]
        public void Snapshot_ExportAndRestore_RoundTripsBountiesAndStoryProgress()
        {
            (ExplorationSession source, BywaterM1Bundle bundle) = CreateTestSession();
            QuestJournalState srcJournal = source.QuestJournal;

            srcJournal.AcceptStoryQuest();
            srcJournal.AcceptBounty("bounty_river_frogs");
            for (int i = 0; i < 4; i++)
            {
                srcJournal.RecordMonsterKill("Giant Frog");
            }
            Assert.True(srcJournal.TryTurnInBounty("bounty_river_frogs", source.Party, bundle.Items, out _));

            srcJournal.AcceptBounty("bounty_road_goblins");
            srcJournal.RecordMonsterKill("Goblin Raider");
            srcJournal.RecordMonsterKill("Goblin Archer");

            srcJournal.AcceptBounty("bounty_thornwood_orcs");
            for (int i = 0; i < 3; i++)
            {
                srcJournal.RecordMonsterKill("Orc Warrior");
            }

            IReadOnlyList<QuestProgressSnapshotEntry> snapshot = srcJournal.ExportSnapshot();

            (ExplorationSession target, _) = CreateTestSession();
            target.QuestJournal.RestoreSnapshot(snapshot);

            Assert.Equal(QuestStatus.Active, target.QuestJournal.GetStoryQuestObjective("land_0").Status);
            Assert.Equal(QuestStatus.Completed, target.QuestJournal.GetBountyStatus("bounty_river_frogs"));
            Assert.Equal(4, target.QuestJournal.GetBountyProgress("bounty_river_frogs"));
            Assert.Equal(QuestStatus.Active, target.QuestJournal.GetBountyStatus("bounty_road_goblins"));
            Assert.Equal(2, target.QuestJournal.GetBountyProgress("bounty_road_goblins"));
            Assert.Equal(QuestStatus.ReadyToTurnIn, target.QuestJournal.GetBountyStatus("bounty_thornwood_orcs"));
            Assert.Equal(3, target.QuestJournal.GetBountyProgress("bounty_thornwood_orcs"));
            Assert.Equal(QuestStatus.Available, target.QuestJournal.GetBountyStatus("bounty_cavern_undead"));
            Assert.Equal(0, target.QuestJournal.GetBountyProgress("bounty_cavern_undead"));
        }
    }
}

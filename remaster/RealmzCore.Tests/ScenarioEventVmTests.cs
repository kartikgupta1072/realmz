using System;
using System.Collections.Generic;
using System.IO;
using RealmzCore.Data;
using RealmzCore.Exploration;
using RealmzCore.Rules;
using Xunit;

namespace RealmzCore.Tests
{
    public class ScenarioEventVmTests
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

        private static ExplorationSession CreateTestSession(
            IDiceRoller? roller = null,
            bool includeRogue = true,
            string startMap = "land_0",
            GridCoord? startPos = null)
        {
            string dir = FindBywaterM1StreamingAssetsDir();
            BywaterM1Bundle bundle = BywaterJsonLoader.LoadFromDirectory(dir);
            PartyState party = PartyState.FromBundle(bundle);
            if (!includeRogue)
            {
                List<PartyMemberState> nonRogues = new List<PartyMemberState>();
                for (int i = 0; i < party.Members.Count; i++)
                {
                    PartyMemberState m = party.Members[i];
                    if (m.Id != "hero_rogue" && m.Id != "hero_ranger")
                    {
                        nonRogues.Add(m);
                    }
                }
                party = new PartyState(nonRogues, gold: party.Gold);
            }

            return new ExplorationSession(
                bundle.Maps,
                startMap,
                party,
                roller: roller ?? new QueuedDiceRoller(15, 15, 15, 15, 15, 15),
                startPosition: startPos);
        }

        [Fact]
        public void Catalog_Has12AuthenticBywaterEvents_8LandAnd4Dungeon()
        {
            Assert.Equal(12, ScenarioEventCatalog.AllEvents.Count);

            IReadOnlyList<ScenarioEventNode> landEvents = ScenarioEventCatalog.GetEventsForMap("land_0");
            IReadOnlyList<ScenarioEventNode> dungeonEvents = ScenarioEventCatalog.GetEventsForMap("dungeon_0");

            Assert.Equal(8, landEvents.Count);
            Assert.Equal(4, dungeonEvents.Count);

            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasDetectedTrapPhrase = false;
            bool hasDisarmSuccessPhrase = false;
            bool hasLockOpenPhrase = false;

            for (int i = 0; i < ScenarioEventCatalog.AllEvents.Count; i++)
            {
                ScenarioEventNode ev = ScenarioEventCatalog.AllEvents[i];
                Assert.True(ids.Add(ev.EventId), $"Duplicate EventId {ev.EventId}");
                Assert.NotEmpty(ev.Choices);
                if (ev.Description.Contains("Your inspection has detected a trap!"))
                {
                    hasDetectedTrapPhrase = true;
                }

                for (int c = 0; c < ev.Choices.Count; c++)
                {
                    string txt = ev.Choices[c].SuccessText;
                    if (txt.Contains("You have been successful at disarming the trap."))
                    {
                        hasDisarmSuccessPhrase = true;
                    }
                    if (txt.Contains("The lock is now open."))
                    {
                        hasLockOpenPhrase = true;
                    }
                }
            }

            Assert.True(hasDetectedTrapPhrase);
            Assert.True(hasDisarmSuccessPhrase);
            Assert.True(hasLockOpenPhrase);
        }

        [Fact]
        public void All12BywaterEvents_SitOnPassableNonWaterTilesInRealMaps()
        {
            string dir = FindBywaterM1StreamingAssetsDir();
            BywaterM1Bundle bundle = BywaterJsonLoader.LoadFromDirectory(dir);

            for (int i = 0; i < ScenarioEventCatalog.AllEvents.Count; i++)
            {
                ScenarioEventNode ev = ScenarioEventCatalog.AllEvents[i];
                Assert.True(bundle.Maps.TryGetValue(ev.MapId, out TileMapData? map), $"Missing map {ev.MapId}");
                Assert.True(map!.InBounds(ev.Coord), $"{ev.EventId} out of bounds at {ev.Coord}");
                Assert.True(
                    map.IsPassable(ev.Coord.X, ev.Coord.Y, hasBoat: false),
                    $"{ev.EventId} on {ev.MapId} at {ev.Coord} is NOT passable without boat!");
            }
        }

        [Fact]
        public void ExplorationSession_GetActiveEventsAndAdjacentInteraction_Works()
        {
            ExplorationSession session = CreateTestSession(startPos: new GridCoord(10, 12));
            Assert.Equal(8, session.GetActiveEventsOnCurrentMap().Count);

            ScenarioEventNode? exact = session.TryGetInteractableEventAt(new GridCoord(10, 12));
            Assert.NotNull(exact);
            Assert.Equal("inn_rumors", exact!.EventId);

            ScenarioEventNode? adjacent = session.TryGetInteractableEventAt(new GridCoord(11, 13));
            Assert.NotNull(adjacent);
            Assert.Equal("inn_rumors", adjacent!.EventId);

            ScenarioEventNode? far = session.TryGetInteractableEventAt(new GridCoord(2, 2));
            Assert.Null(far);
        }

        [Fact]
        public void SmugglerCache_DisarmThenPickLock_UsesRogueAdvantageAndAwardsLoot()
        {
            ExplorationSession session = CreateTestSession(
                roller: new QueuedDiceRoller(9, 14, 10, 12),
                includeRogue: true,
                startPos: new GridCoord(49, 61));

            ScenarioEventNode? cache = session.TryGetInteractableEventAt(new GridCoord(49, 61));
            Assert.NotNull(cache);
            Assert.Equal(ScenarioEventKind.TrapChest, cache!.Kind);

            // Picking clean lock before disarming is blocked by RequiredFlag.
            ScenarioChoiceResolution blockedPick = session.ResolveScenarioChoice(cache, "pick_lock");
            Assert.False(blockedPick.Success);
            Assert.Contains("smuggler_trap_disarmed", blockedPick.Message);

            int goldBefore = session.Party.Gold;
            ScenarioChoiceResolution disarm = session.ResolveScenarioChoice(cache, "disarm_trap");
            Assert.True(disarm.Success);
            Assert.True(disarm.UsedAdvantage);
            Assert.Equal(14, disarm.RolledD20); // Max(9, 14) with Rogue Advantage
            Assert.Equal("You have been successful at disarming the trap.", disarm.Message);
            Assert.True(session.HasScenarioFlag("smuggler_trap_disarmed"));

            ScenarioChoiceResolution pick = session.ResolveScenarioChoice(cache, "pick_lock");
            Assert.True(pick.Success);
            Assert.True(pick.UsedAdvantage);
            Assert.Contains("The lock is now open.", pick.Message);
            Assert.Equal(905, pick.RewardItemId);
            Assert.Equal(goldBefore + 65, session.Party.Gold);
            Assert.True(session.HasScenarioFlag("smuggler_cache_opened"));
            Assert.Contains(session.Party.Stash, item => item.ItemId == 905);

            // One-time event disappears from active events once opened.
            Assert.Null(session.TryGetInteractableEventAt(new GridCoord(49, 61)));
            Assert.Equal(7, session.GetActiveEventsOnCurrentMap().Count);
        }

        [Fact]
        public void SmugglerCache_FailedDisarm_DealsTrapDamageWithoutRogueAdvantage()
        {
            ExplorationSession session = CreateTestSession(
                roller: new QueuedDiceRoller(2),
                includeRogue: false,
                startPos: new GridCoord(49, 61));

            ScenarioEventNode cache = ScenarioEventCatalog.GetById("smuggler_cache")!;
            int hpBefore = session.Party.Members[0].Hp;

            ScenarioChoiceResolution fail = session.ResolveScenarioChoice(cache, "disarm_trap");
            Assert.False(fail.Success);
            Assert.False(fail.UsedAdvantage);
            Assert.Equal(2, fail.RolledD20);
            Assert.False(session.HasScenarioFlag("smuggler_trap_disarmed"));
            Assert.Equal(Math.Max(1, hpBefore - 4), session.Party.Members[0].Hp);
        }

        [Fact]
        public void InnRumor_SetsFlag_ThatUnlocksBossLoreOptionInCryptSanctum()
        {
            ExplorationSession session = CreateTestSession(startPos: new GridCoord(10, 12));
            ScenarioEventNode inn = ScenarioEventCatalog.GetById("inn_rumors")!;
            ScenarioEventNode sanctum = ScenarioEventCatalog.GetById("crypt_lord_sanctum")!;

            // Without rumor flag, lore option is gated.
            ScenarioChoiceResolution blockedLore = session.ResolveScenarioChoice(sanctum, "invoke_crypt_lore");
            Assert.False(blockedLore.Success);

            int goldBefore = session.Party.Gold;
            ScenarioChoiceResolution rumor = session.ResolveScenarioChoice(inn, "buy_ale");
            Assert.True(rumor.Success);
            Assert.Equal(goldBefore - 5, session.Party.Gold);
            Assert.True(session.HasScenarioFlag("heard_crypt_rumor"));

            ScenarioChoiceResolution unlockedLore = session.ResolveScenarioChoice(sanctum, "invoke_crypt_lore");
            Assert.True(unlockedLore.Success);
            Assert.Equal(138, unlockedLore.TriggerBattleId);
            Assert.Equal("crypt_lord_engaged", unlockedLore.FlagSet);
            Assert.True(session.HasScenarioFlag("crypt_lord_engaged"));
        }

        [Fact]
        public void TempleAcolyteWard_HealsPartyAndReducesFatigue()
        {
            ExplorationSession session = CreateTestSession(startPos: new GridCoord(9, 16));
            session.Party.Members[0].Hp = 5;
            session.Party.AddPartyFatigue(40.0);

            ScenarioEventNode templeEv = session.TryGetInteractableEventAt(new GridCoord(9, 16))!;
            Assert.Equal("temple_acolyte_ward", templeEv.EventId);

            int goldBefore = session.Party.Gold;
            ScenarioChoiceResolution res = session.ResolveScenarioChoice(templeEv, "offer_tithe");
            Assert.True(res.Success);
            Assert.Equal(goldBefore - 15, session.Party.Gold);
            Assert.Equal(15, session.Party.Members[0].Hp);
            Assert.True(session.Party.PartyFatigue < 20.0);
            Assert.True(session.HasScenarioFlag("temple_blessed"));
        }

        [Fact]
        public void LandEvents_MagistrateTollhouseHerbsThornwoodCursedShrine_ResolveCleanly()
        {
            ExplorationSession session = CreateTestSession(roller: new QueuedDiceRoller(18, 18, 18, 18, 18, 18, 18, 18));

            ScenarioChoiceResolution mag = session.ResolveScenarioChoice(ScenarioEventCatalog.GetById("magistrate_dispatch")!, "decipher_ledger");
            Assert.True(mag.Success);
            Assert.True(session.HasScenarioFlag("magistrate_dispatch_read"));

            ScenarioChoiceResolution toll = session.ResolveScenarioChoice(ScenarioEventCatalog.GetById("tollhouse_riddle")!, "solve_cipher");
            Assert.True(toll.Success);
            Assert.Equal(908, toll.RewardItemId);

            ScenarioChoiceResolution shrine = session.ResolveScenarioChoice(ScenarioEventCatalog.GetById("cursed_shrine")!, "purify_altar");
            Assert.True(shrine.Success);
            Assert.True(session.HasScenarioFlag("cursed_shrine_purified"));

            ScenarioChoiceResolution herbs = session.ResolveScenarioChoice(ScenarioEventCatalog.GetById("meadow_herbs")!, "harvest_herbs");
            Assert.True(herbs.Success);
            Assert.Equal(611, herbs.RewardItemId);

            ScenarioChoiceResolution stash = session.ResolveScenarioChoice(ScenarioEventCatalog.GetById("thornwood_stash")!, "follow_marks");
            Assert.True(stash.Success);
            Assert.Equal(805, stash.RewardItemId);
        }

        [Fact]
        public void DungeonEvents_AndPersistenceRestore_WorkEndToEnd()
        {
            ExplorationSession session = CreateTestSession(
                roller: new QueuedDiceRoller(18, 18, 18, 18, 18, 18, 18, 18),
                startMap: "dungeon_0",
                startPos: new GridCoord(35, 72));

            Assert.Equal(4, session.GetActiveEventsOnCurrentMap().Count);

            ScenarioChoiceResolution tripwire = session.ResolveScenarioChoice(
                session.TryGetInteractableEventAt(new GridCoord(35, 72))!,
                "disarm_tripwire");
            Assert.True(tripwire.Success);
            Assert.Equal("You have been successful at disarming the trap.", tripwire.Message);

            ScenarioChoiceResolution relDisarm = session.ResolveScenarioChoice(
                ScenarioEventCatalog.GetById("crypt_reliquary")!,
                "disarm_reliquary_trap");
            Assert.True(relDisarm.Success);

            ScenarioChoiceResolution relPick = session.ResolveScenarioChoice(
                ScenarioEventCatalog.GetById("crypt_reliquary")!,
                "pick_reliquary_lock");
            Assert.True(relPick.Success);
            Assert.Equal(912, relPick.RewardItemId);

            ScenarioChoiceResolution alcove = session.ResolveScenarioChoice(
                ScenarioEventCatalog.GetById("crypt_secret_alcove")!,
                "inspect_masonry");
            Assert.True(alcove.Success);
            Assert.Equal(914, alcove.RewardItemId);

            List<string> savedFlags = new List<string>(session.ScenarioFlags);
            ExplorationSession restored = CreateTestSession(startMap: "dungeon_0");
            restored.RestorePersistenceState(10, null, scenarioFlags: savedFlags);
            Assert.True(restored.HasScenarioFlag("cavern_tripwire_cleared"));
            Assert.True(restored.HasScenarioFlag("crypt_reliquary_opened"));
            Assert.True(restored.HasScenarioFlag("crypt_secret_alcove_found"));
            Assert.Single(restored.GetActiveEventsOnCurrentMap()); // only crypt_lord_sanctum remains
        }
    }
}

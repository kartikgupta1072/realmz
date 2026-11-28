# Realmz HD-2D Remaster - Architectural & Design Decision Ledger

Append-only `§N` decision log for `C:\Users\karti\realmz`.

## Ledger Rules

- Record every **non-trivial design, balance, UX, architecture, or art-rule change** as a numbered `§N` entry BEFORE coding (what changed, why, key numbers/contracts, and which earlier rule or section it supersedes).
- Tiny bugfixes, typos, and single-line cleanups do **not** need a `§N` entry.
- Never delete or renumber existing `§N` entries; supersede them explicitly in a newer entry.
- Reference the relevant `(§N)` in commit messages when implementing or amending a logged decision.

---

## §1 - Split 4 MP + 6 AP Tactical Combat & 120-Minute Time-Based Torches

- **Status:** Locked (`#direct`)
- **What & Why:** Replace shared single-pool turn budgets with deterministic, BG3-inspired tactical action economy and real survival time pressure in exploration and combat.
- **Key Numbers & Contracts:**
  - Every conscious unit receives `4 MP` base movement (`GetDndBaseMoveBudget()` = `4` base for heroes, `3..5` tiered for monsters; `Mud`/`Water` = `2 MP`), `6 AP` base actions (Light weapons/cantrips `3 AP`, Standard weapons/spells `4 AP`, Heavy spells `5 AP`, Dash/Shove/Guard/Potion/Torch `2 AP`; monsters tiered `4/5/6 AP`), and `1 Reaction` (Opportunity Attack / Overwatch) via `CombatActionEconomy` (`ResetSplitMpApTurn` in `remaster/RealmzCore/Rules/CombatRules.cs`).
  - `Dash` (`[D]` / `ExecuteDash()`) spends `2 AP` to add `+BaseMoveBudget MP` (`+4 MP`).
  - `Advantage` / `Disadvantage` (`RollAdvantageState` in `Dice.cs`; opposing sources cancel to `Normal`) rolls 2 dice for combat attacks and `d20` exploration checks (`Evade (DC X)` and `Quick Resolve (DC X)`).
  - 6 live M1 Equipment Sets modify `MP`/`AP`/Guard efficiency (`Scout's Leather` 2pc `+2 MP` / 3pc `+1 Max AP`, `Iron Vanguard` 2pc `+2 AC` / 3pc `Guard 1 AP & +1 Max AP`, plus `Thornwood Stalker`, `Bywater Arcanist`, `Sanctuary Acolyte`, `Cryptbreaker`).
  - Torches burn for `120` in-game minutes (`DefaultTorchDurationMinutes = 120`), ticking with overland/dungeon time (`+2` min/step, `1` min/combat round).

## §2 - Option 2 Pure Selectable Victory Loot Screen

- **Status:** Locked (`#direct`)
- **What & Why:** Keep post-combat reward flow fast, legible, and free of auto-equip clutter or redundant MVP callouts while preserving manual gear evaluation in the Party drawer.
- **Key Numbers & Contracts:**
  - `4`-across compact loot cards (`73c288c`), pre-checked by default, showing inline stats with zero text truncation.
  - Green up-arrow `Hero` class-valid tags, gold up-arrow and heart-cross symbols beside `Lv`, Gold Coins icon, zero `MVP` panel/text, single `Take Selected` CTA, and manual equipping inside `[P]`.

## §3 - Zero `_UnitSunRimStrength` on All 8 Bywater Buildings & All 85 Unit Materials

- **Status:** Locked (Commit `e80cfc33` / `e80cfc3` + unit material pass)
- **Supersedes:** Earlier M1.10 / M1.11 `_UnitSunRimStrength = 0.72` and `0.56` values.
- **What & Why:** High `_UnitSunRimStrength` created harsh white alpha-edge halos around billboard silhouettes against dark cobblestone, turf, and interior edges. Setting `_UnitSunRimStrength = 0` across all `8` Bywater building materials (`Cartography_Prop_*.mat`) and all `85` unit materials (`Cartography_Unit_*.mat`) restores clean `#11131F` ink contour grounding while preserving `_UnitDepthSculpt = 0.85` (units), `_BuildingDepthSculpt = 0.90` (buildings), and albedo-multiplied `_GlobalNightRimStrength` at night.

## §4 - Realmz Heritage HD-2D UI ("Chiseled Slate & Forged Gold") & 3-Zone Paper Doll Drawer

- **Status:** Locked (M1.15, commits `8ebee28`, `5af8b62`)
- **What & Why:** Unify classic 1994 *Realmz* stone-and-gemstone heritage with the sunlit HD-2D Bywater art direction and replace text-heavy formation rows with a clear visual equipment stage.
- **Key Numbers & Contracts:**
  - `14` deterministic `64` PPU `Point` RGBA 9-slice chrome sprites + `BlackChancery.ttf` (`RealmzDisplayFont.asset`) under `Assets/Art/Cartography/UI/` (`ChromePpuMultiplier = 0.78125f`), `ModalBackdropScrim`, ornamental `HeaderRule` dividers, and gem-pip AP/loot counters.
  - Two-pass ungraded UI proof compositing in `CaptureCameraToPng` so URP `SplitToning` never tints captured UI PNGs blue.
  - 3-zone Party/Camp drawer: `HeroProfileCol` (`128 px` portrait, XP bar, 6 stat tiles) | open icon-first `82x82` anatomical `PaperDollPanel` orbiting `PaperDollHeroFigure` (zero `FormationRow` UI) | `StashCampCol`.

## §5 - Party Fatigue (`0..100%`), Combat Spell Power Overcasting (`1x/2x/3x`) & Out-of-Combat Camp Magic

- **Status:** Locked (M1.16, commit `f894a45`)
- **What & Why:** Restore classic *Realmz* endurance, overcasting depth, and field ritual utility without violating the `4 MP` combat movement invariant.
- **Key Numbers & Contracts:**
  - **Party Fatigue (`0..100%`):** `Fresh`, `Winded` (`>= 70%`, imposes `Disadvantage` on `Evade Patrol`), and `Exhausted` (`100%`, grants `+1 ExhaustionStack` up to `3` stacks at `-1 AC` / `-2 To-Hit` while keeping `4 MP` movement intact). Rises during non-safe-zone steps and post-combat (`+12%`); clears via `FullRest`, Temple healing, or `Refresh Potion`.
  - **Spell Power Overcasting (`1x / 2x / 3x`):** Clickable `[1x] [2x] [3x]` controls in `TargetingModeBanner` scaling SP cost, dice count/modifiers, buff/CC duration (`+2` rounds/tier), and spell save DC (`+8%`/tier).
  - **Camp Magic (3rd Party/Camp tab):** 5 Field Rituals (`Heal Injured`, `Conjure Light +60m`, `Purify Ailments`, `Ward Camp / Sentry` blocking the `15%` hostile ambush, `Invigorate -40% Fatigue`) plus known `Heal`/`Cure`/`Buff` field spells whose buff conditions (`MagicAura`, etc.) carry into combat.

## §6 - AI Gamedev Workflow Upgrades (Docs, Feel Config, Perf Soak & Audio Pipeline)

- **Status:** Active
- **What & Why:** Standardize visual rules, decision tracking, tunable game-feel parameters, automated performance soak validation, and audio/provenance hygiene across parallel agent lanes.
- **Key Contracts:**
  - Canonical docs added in `remaster/docs/`: `ART-BIBLE.md`, `DECISIONS.md` (`§N` ledger), and `CREDITS.md`.
  - Tunable game-feel parameters centralized in `RealmzFeelConfig`.
  - Automated performance/memory soak harness via `BywaterPerfSoakDriver` and `remaster/dev.ps1 perf`.
  - Audio audit, gain/pitch normalization, and SFX synthesis pipeline under `remaster/audio-pipeline/`.
  - Mandatory `Out of Scope (M1)` guardrails, `TEMP:` throwaway commit tag, and `Human Feel Handoff` instructions in `GEMINI.md`.

## §7 - HD-2D Evaluation Bar & Round 1/2 Remediation

- **Status:** Locked (Verified Round 2 PASS: `8.71 / 10` overall, all `8` pillars `>= 8.4 / 10`)
- **What & Why:** Establish an explicit `8`-pillar HD-2D evaluation benchmark (`remaster/docs/HD2D-EVAL-BENCHMARK.md`) anchored to *Octopath Traveler II*, *Dragon Quest III HD-2D Remake*, and *Triangle Strategy*, and remediate all failing Round 1 baseline pillars (`7.52 / 10` overall).
- **Key Numbers & Contracts:**
  - **Evaluation Gate:** `Overall >= 8.5 / 10`, every pillar `>= 8.0 / 10`, `0` P0/P1 visual defects, `0` BGM loudness outliers, and `0` `Player.log` errors.
  - **Shader Highlight Shoulder, Torch Soft-Cap & Night Rim:** Tighten `rawLit` shoulder compression (`0.86h` / `3.20h`), soft-cap per-sprite `addLighting` (`0.60h` / `3.8h`) and `lanternPool` (`0.42h` / `3.0h`), and lift night rim floor (`max(albedo, half3(0.18h, 0.21h, 0.28h))`) so Night Combat preserves dark caster silhouettes (Goblin Shaman) without blowing out hero faces (Liora/Vex).
  - **Dusk/Night Atmosphere & Party Lantern:** Lift Dusk/Night fill (`BuildDuskState`, `BuildNightState`, `BuildCombatNightState`) and raise `_partyLantern` (`+2.65m Y`, `-1.25m Z`, `10.5-11.5f` intensity) so warm party light washes evenly without hotspot clipping on hero sprites.
  - **Riverbank Mud Decals & Water Perimeter:** Replace `DecalShoreFoam` on `RiverbankCrossing` mud tiles with `DecalPebbles`/`DecalMossSkirt` (`0.95f, 0.65f`), clamp `CombatArenaBorder` elevations above `TileMapWaterSurfaceElevation`, and refine `EnsureArenaBorderLine` to `0.045m` forged gold (`0.90, 0.74, 0.36, 0.42`).
  - **Safe Viewport Framing & Subtle Tactical Overlays:** Tighten `DefaultSafeViewportRect` to `(0.145f, 0.19f, 0.775f, 0.58f)` (`xMax=0.920`, `yMax=0.770`), auto-reframe on hero turn start if any combatant drifted outside `DefaultSafeViewportRect`, and tone grid overlay alpha to `0.15f`.
  - **HUD Badge Spacing:** Unify `ShoveBtn` onto `AddCombatSkillButton` (`82f`) using `TintPanelSprite` for `_combatShoveSwiftBadgeBg` so `2 AP` never collides with 9-slice corner clasps.
  - **Localized Scatter, Fast Midphase Collider & Soak Telemetry:** Use `UpdateScatterForRegion` on combat entry, `MeshColliderCookingOptions.UseFastMidphase` in `BywaterElevationBuilder`, startup warmup (`>= 0.75s` / `10` frames), and `steadyMinFps` / `transitionMaxFrameMs` reporting in `BywaterPerfSoakDriver` (cutting `maxDrawCalls` from `60,140` to `736`, with `avgFps=504.30` and `steadyMinFps=44.22`).
  - **BGM Leveling (`-15.5 LUFS`):** Loudness-normalize `dungeon.ogg` (`-15.0 LUFS`), `indoor.ogg` (`-14.8 LUFS`), and `temple.ogg` (`-14.9 LUFS`) via `remaster/audio-pipeline/audio_tools.py normalize --target-lufs -15.5` so all `11` BGM `.ogg` files sit within `+/-4 LUFS` of `-16.0 LUFS` with `0` `loudness_outlier` flags.

## §8 - Recalibrated Strict HD-2D Bar & Gameplay/Adventure/Audio/Perf Overhaul

- **Status:** Locked (Verified PASS: `8.54 / 10` overall, every pillar `>= 8.3 / 10`)
- **Supersedes:** Earlier optimistic Round 2 `8.71 / 10` rubric framing in `HD2D-EVAL-BENCHMARK.md` (while preserving all shipped Round 1/2 technical invariants).
- **What & Why:** Recalibrate the M1 evaluation rubric directly against *Octopath Traveler II*, *Dragon Quest III HD-2D Remake*, and *Classic Realmz* with an uninflated `6.1 / 10` baseline across `8` gameplay-first pillars, and execute a coordinated Phase 2/3 overhaul across adventure/progression, living HD-2D diorama, battle juice, audio hygiene, and zero-hitch combat entry.
- **Key Numbers & Contracts:**
  - **Recalibrated Baseline -> Verified Phase 2 (`6.1 -> 8.54 / 10` PASS):** Adventure/Exploration `4.2 -> 8.5`, Progression/Class Identity `5.6 -> 8.5`, World Diorama `5.8 -> 8.5`, Combat Depth/Juice `6.2 -> 8.7`, Audio Mix/Foley `6.4 -> 8.5`, Sprite Craft/Animation `7.2 -> 8.3`, Performance/Frame Pacing `7.2 -> 8.6`, UI Chrome/HUD `7.6 -> 8.7`.
  - **Classic *Bywater* Scenario Events (`RealmzCore/Exploration/ScenarioEventVm.cs` & Save v5):** `12` authored story/trap/lock/secret/boss encounters (`8` `land_0`, `4` `dungeon_0`, boss battle `#138`), golden map beacons, Chiseled Slate `[E]` `ScenarioEventModal`, persistent `scenarioFlags` (`CurrentSaveVersion = 5`, backward-compatible with v1-v4), and `4` ambient Bywater townsfolk (`villager_*` IDs at `1.85f` human parity).
  - **Class Active Skills & Weakness/Shield-Break Combat (`ClassSkillCatalog.cs`, `WeaknessAndBreak.cs`, `BywaterUnitView.cs`):** `18` class active skills (`ClassSkillsBar` above `TacticalActionBar`), weakness discovery (`+25%`), shield breaking (`+50%` + `Helpless` + telegraph cancel), crisp 2-line above-nameplate `BreakWeaknessPill` clear of turn diamonds, 18% lunge anticipation pullback, and directional hit/break recoil shake.
  - **SFX De-Clipping & Combat Foley (`remaster/audio-pipeline/audio_tools.py`):** De-clipped `79` SFX WAVs via `declip-sfx` (`--target-peak-db -1.5`, `--threshold-db -0.1`) so `clipping_count == 0` and `ogg_outliers == 0` across `163` assets, plus `7` synthesized UI/combat foley WAVs (`sfx_shield_break.wav`, `sfx_weakness_hit.wav`) and startup preload of `"battle"` BGM + UI clips.
  - **Zero-Hitch Combat Arena Patch, Localized Lightmap & Unit View Pooling:** `ApplyCombatArenaPatch` / `ClearCombatArenaPatch`, `BywaterTopDownLightmap.UpdateWorldStaticRegion` (tile-patch static lightmap update without full 90x90 BFS), pre-warmed `BywaterUnitView` pool (`10` instances), and skipped redundant map light/VFX rescans slash `transitionMaxFrameMs` by `70.3%` (`427.75 ms -> 126.95 ms`), verified with `avgFps=509.45`, `p99FrameMs=5.77 ms`, `steadyMinFps=43.16`, `0` `Player.log` errors, `151/151` `RealmzCore.Tests`, `67/67` EditMode, `10/10` PlayMode, `32/32` Python tests, and `0` P0/P1 proof defects.

## §9 - Reusable Quest Journal Engine & End-to-End M1 Quest ("Shadow Beneath Bywater")

- **Status:** Locked (Verified PASS: `157/157` `RealmzCore.Tests`, `68/68` EditMode, `11/11` PlayMode, `M1_QuestJournal_Modal_Proof.png` & `stage2_proof_01_town_day.png` zero clipping/warnings, `Realmz.exe` `0` `Player.log` errors)
- **What & Why:** Wire an end-to-end reusable Quest Journal runtime across `RealmzCore`, Save v5, exploration HUD, `[J]` Chiseled Slate Quest Journal modal, and combat victory kill tracking, validated in M1 via the multi-stage flagship quest *"Shadow Beneath Bywater"* plus the `4` Notice Board kill bounties in `QuestCatalog`.
- **Key Numbers & Contracts:**
  - **Core Runtime (`remaster/RealmzCore/Exploration/QuestJournal.cs`):** `QuestStatus` (`Available`, `Active`, `ReadyToTurnIn`, `Completed`), `ActiveQuestObjective`, `StoryQuestDefinition` (`ShadowBeneathBywater`), `QuestProgressSnapshotEntry`, and `QuestJournalState` exposed via `ExplorationSession.QuestJournal`.
  - **Flagship Story Quest (*Shadow Beneath Bywater*):** `questId="quest_shadow_beneath_bywater"`; Accept at Magistrate's Notice Post (`land_0` `(16, 8)`) or Quest Journal -> Optional Lead at Bywater Inn Rumor Table (`land_0` `(10, 12)`, `heard_crypt_rumor`) -> Descend to `dungeon_0` via `(89, 48)` & slay the Crypt Lord (`#138`, `(75, 10)`, sets `crypt_lord_defeated`) -> Turn in at `(16, 8)` / Bywater Plaza for `250g`, `300 XP` (`AwardXp`), and `Consecrated Buckler` (`#913`).
  - **4 Notice Board Bounties (`QuestCatalog.BywaterNoticeBoardBounties`):** Accept, track kills via `RecordMonsterKill` across combat & Quick Resolve victories, and turn in for Gold, XP, and items.
  - **Persistence & HUD (`BywaterSaveService.cs`, `BywaterHudController*.cs`):** Backward-compatible `BywaterSaveData.quests`, exploration-only top-right `QuestTrackerPill` (`396x82` 2-line wrap, hidden in combat), `[J]` Quest Journal modal (`>= 15pt` font floor), and zero em/en-dashes.

## Milestone 2 Deferred Backlog Notes

- **Monster AI Depth (`remaster/RealmzCore/Combat/MonsterAi.cs`):**
  - **Enemy Buff & Cure Casting:** Allow enemy casters/shamans to cast `Buff` and `Cure` spells rather than skipping them during turn evaluation.
  - **Arena Hazards & Shove:** Teach melee bruisers to use `Shove` (knocks heroes off high ground or into surfaces) and teach ranged enemies to target explosive `OilKeg` clusters near clustered heroes.
  - **Squad Coordination:** Add frontline screening behavior (protecting allied shamans/archers), cross-turn oil + fire combos, and shared kill focus.
  - **Overwatch & Threat Memory:** Evaluate enemy `Guard`/`Overwatch` threat zones before moving past frontliners and honor taunt/aggro modifiers.
  - **Multi-Tile & Multi-Phase Boss Telegraphs:** Upgrade single-target telegraphs to painted multi-tile AoE shapes (cones/lines/rings) and phase transitions (weakness shifts or summons at HP thresholds).
- **Questing Depth (`remaster/RealmzCore/Exploration/QuestJournal.cs`, `BywaterHudController*.cs`):**
  - **Data-Driven Multi-Quest Graph:** Replace the single hardcoded `StoryQuestDefinition.ShadowBeneathBywater` with a JSON-driven quest graph supporting multiple concurrent multi-stage *City of Bywater* quests, prerequisites, and chains.
  - **Non-Kill Objective Types:** Add Key-Item / Fetch delivery, Investigate / Interact, Rescue / Escort, and Map / Zone Discovery objectives alongside monster kill bounties.
  - **Portrait Dialogue & Overhead `!` / `?` Markers:** Dedicated quest-giver NPCs with portrait-framed reactive dialogue (before, during, and after quests) and golden `!` (available) / `?` (turn-in) overhead markers in town.
  - **Branching Choices & Persistent World State Consequences:** Quest decisions that visibly alter Bywater (e.g., unlocking a Boat, lowering shop prices, opening blocked paths, or altering later encounters).
  - **Quest Pinning & Map Waypoints:** A `"Track"` toggle in `[J]` Quest Journal to pin any story quest or bounty onto `QuestTrackerPill` and highlight its destination on the map/minimap.

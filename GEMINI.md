# Realmz HD-2D Remaster - Standalone Antigravity Workspace

You are working inside Kartik Gupta's dedicated gamedev workspace for **Realmz HD-2D Remaster** (`C:\Users\karti\realmz`, `https://github.com/kartikgupta1072/realmz`), completely independent of `LifeTwin`.

---

## 1. Locked `#direct` Game Design & Architectural Invariants

1. **Creative North Star:** **Tactical Survival RPG** - classic *Realmz* Option B exploration encounters where geography, Day/Night torchlight cycles, biome/water ecology, party scouting, finite bandages/torches, and weather/resource tension make every journey meaningful.
2. **Split 4 MP + 6 AP Tactical Combat & Time-Based Torches:**
   - Every conscious unit gets separate **`4 MP` base movement** (`GetDndBaseMoveBudget()` = `4` base for heroes, `3..5` for monsters; Mud/Water = `2 MP`), **`6 AP` base actions** (Melee/Ranged `2..3 AP`, Spells `2..4 AP`, Shove/Potion/Torch `2 AP`, Guard/Overwatch `2 AP`), and **`1 Reaction`** (Opportunity Attack / Overwatch) via `CombatActionEconomy` (`ResetSplitMpApTurn` in `remaster/RealmzCore/Rules/CombatRules.cs`).
   - `Dash` (`[D]` / `ExecuteDash()`) spends `2 AP` to add `+BaseMoveBudget MP` (`+4 MP`).
   - `Advantage` / `Disadvantage` (`RollAdvantageState` in `Dice.cs`, opposing sources cancel to `Normal`) rolls 2 dice for combat attacks and BG3-style `d20` exploration skill checks (`Evade (DC X)` & `Quick Resolve (DC X)`).
   - Equipment Sets modify `MP` / `AP` / Guard efficiency cleanly (`Scout's Leather` 2pc `+2 MP` / 3pc `+1 Max AP`, `Iron Vanguard` 2pc `+2 AC` / 3pc `Guard 1 AP & +1 Max AP`).
   - Torches burn for `120` in-game minutes (`DefaultTorchDurationMinutes = 120`, ticking with overland/dungeon exploration time, `+2m` per step, and `1m` per combat round).
3. **Victory Screen Contract:** Option 2 Pure Selectable Loot (`4`-across compact cards, default selected, inline stats, green up-arrow `Hero` class-valid tags, gold up-arrow & heart-cross symbols beside `Lv`, Gold Coins icon, zero `MVP`, manual equip in `[P]`).
4. **Core Architecture (`RealmzCore`):** `C:\Users\karti\realmz\remaster\RealmzCore\RealmzCore.csproj` (`netstandard2.1`) MUST maintain strictly ZERO `UnityEngine` or external NuGet dependencies. All Unity gameplay glue communicates with the compiled Release DLL at `remaster/RealmzUnity/Assets/Plugins/RealmzCore/RealmzCore.dll`.
5. **Standalone Player Safety:** Keep strictly one `MonoBehaviour` per `.cs` file named identically to its class so Windows Standalone builds (`Realmz.exe`) never hit `level0` deserialization corruption.
6. **Git Branch Safety:** All commits and pushes target `Remaster` / `origin/Remaster` only. Never modify or push to `main` (untouched at `21a951c`).
7. **Explicit Out of Scope (M1 Vertical Slice):** No multiplayer/co-op, no full character-creation wizard, no rigged 3D characters, no scenario editor, no monetization/analytics/SDKs, and no second scenario beyond City of Bywater (`land_0` + `dungeon_0`) until M1 sign-off; ask before deviating.

---

## 2. Workspace Layout, Scratch Policy & Hygiene

- **Canonical Design Docs & Audits:** Store persistent design docs, audits, and state snapshots in `remaster/docs/` (see [PROJECT-STATE.md](file:///C:/Users/karti/realmz/remaster/docs/PROJECT-STATE.md), [ART-BIBLE.md](file:///C:/Users/karti/realmz/remaster/docs/ART-BIBLE.md), [DECISIONS.md](file:///C:/Users/karti/realmz/remaster/docs/DECISIONS.md), and [CREDITS.md](file:///C:/Users/karti/realmz/remaster/docs/CREDITS.md)).
- **Temporary Workspace Scratch (`.scratch/`):** Temporary art packs, proof screenshots (`.scratch/proofs/`), test XMLs/logs/scripts (`.scratch/runs/`), and agent task prompts (`.scratch/prompts/`) belong strictly inside gitignored `C:\Users\karti\realmz\.scratch\`. Never write Realmz files into `C:\Users\karti\LifeTwin`.
- **Formatting & Subprocess Hygiene:** Enforce strictly zero em-dashes (`\u2014`) and zero en-dashes (`\u2013`) in every file, code comment, log, and message (use ASCII hyphens `-` or ` - ` only). Use `CREATE_NO_WINDOW = 0x08000000` on Windows Python `subprocess` calls.

---

## 3. Local Toolchain & Verification Commands (`Home-PC`)

- **.NET SDK 8.0.428** (`C:\Users\karti\AppData\Local\Microsoft\dotnet\dotnet.exe`):
  - Core VM tests: `C:\Users\karti\AppData\Local\Microsoft\dotnet\dotnet.exe test C:\Users\karti\realmz\remaster\RealmzCore.Tests\RealmzCore.Tests.csproj -c Release`
- **Unity `6000.0.85f2`** (`C:\Unity\Editors\6000.0.85f2\Editor\Unity.exe`, Unity Personal license active) & **Unity CLI `1.0.1`** (`C:\Users\karti\AppData\Local\Unity\bin\unity.exe`):
  - Unity project: `C:\Users\karti\realmz\remaster\RealmzUnity` (primary scene `Assets/Scenes/M1_Bywater_Slice.unity`)
  - Check running editor: `C:\Users\karti\AppData\Local\Unity\bin\unity.exe status --project-path C:\Users\karti\realmz\remaster\RealmzUnity --json`
  - Strict recompile: `C:\Users\karti\AppData\Local\Unity\bin\unity.exe recompile --strict --project-path C:\Users\karti\realmz\remaster\RealmzUnity`
  - Proof screenshot override env var: `REALMZ_PROOF_DIR` (defaults to `C:\Users\karti\realmz\.scratch\proofs`)
- **Realmz Asset Foundry & Cartography:**
  - CLI: `realmz-foundry` (`C:\Users\karti\realmz\remaster\asset-foundry\bin\realmz-foundry.py` mirrored with SHA-256 parity to `C:\Users\karti\.local\bin\realmz-foundry.py`)
  - Tests: `C:\Users\karti\realmz\tools\asset-foundry\.venv\Scripts\python.exe -m unittest discover -s C:\Users\karti\realmz\remaster\asset-foundry\tests -v`
  - `64 px/m` Cartography pipeline: `C:\Users\karti\realmz\remaster\art-pipeline\cartography`
- **Scenario Exporter & Classic Resource Tooling:**
  - Exporter: `C:\Users\karti\realmz\remaster\realmz-exporter\export_realmz.py` (`Python 3`, `17/17` `unittest`)
  - `resource_dasm` (`v2026-09-03`): `C:\Users\karti\.local\tools\resource_dasm\bin\release-windows`
- **Standalone Build Output:** `C:\Users\karti\realmz\remaster\builds\Realmz_M1\Realmz.exe`

---

## 4. Workspace Automation & Quality Gates

- **Unified Dev CLI (`remaster/dev.ps1`):** Run `powershell -ExecutionPolicy Bypass -File C:\Users\karti\realmz\remaster\dev.ps1 <command>` for `status`, `check` (architectural/hygiene lints), `sync-core` (Release build + `RealmzCore.Tests` + DLL copy/hash check), `test-python`, `test-fast`, `unity-recompile`, `unity-tests`, `proof`, `perf`, `build`, `smoke`, and `test-all`.
- **Decision Log & Throwaway Commits:** Record non-trivial design, balance, UX, or art-rule changes in `remaster/docs/DECISIONS.md` (`§N`) before coding, and reference `(§N)` in commits; prefix throwaway debug hooks or sandboxes with `TEMP:`.
- **Human Feel Handoff:** After any gameplay, UI, camera, audio, or shader change, end the reply with how to launch/repro plus `3-5` specific things to try by hand for feel.
- **Automated Lifecycle Hooks (`.agents/hooks.json`):** `SessionStart` injects live branch, `RealmzCore.dll` sync status, and Unity Editor state; `PreToolUse` guards block `main` branch mutations, writes to `LifeTwin`, em/en-dashes, `UnityEngine` refs inside `RealmzCore`, and multi-`MonoBehaviour` files in `RealmzUnity/Assets/Scripts/`.
- **Project Skills (`.agents/skills/`):**
  - `realmz-m1-ship-gate`: End-to-end M1 (*City of Bywater*) completion and 7-gate release verification.
  - `realmz-core-sync`: Pure `RealmzCore` build, unit test, and Unity plugin DLL sync workflow.
  - `realmz-visual-qa`: In-engine proof capture (`REALMZ_CAPTURE_PROOFS=1`) and 5-pillar Art Director visual inspection.
  - `realmz-art-pipeline`: `64 px/m` Cartography and `realmz-foundry` staging, normal-map, and import verification workflow.
  - `realmz-delegation`: Sub-worker lane routing (`invoke_subagent` / `run_workflow`) and local GPU offload (`remaster/dev.ps1 local-ai`).

---

## 5. Sub-Worker Delegation & Local GPU Routing

- **Mandatory Pre-Edit Delegation Gate:** Whenever a task spans `2+` disjoint repo lanes (`RealmzCore`, `RealmzUnity`, `Exporter/Art`, `Research`), you MUST fan out parallel `invoke_subagent` workers (`Model="flash"` for bounded edits/tests, or `run_workflow` for `4+` parallel targets) BEFORE editing sequentially on the lead model. Phase out `flash_lite` in favor of free local models for read/triage and `flash` for tool-calling code lanes. Only execute directly on the lead model for trivial `<= 10`-line single-file edits, HLSL/rendering math, game-feel/UX tuning, diff review, final Art Director visual sign-off, or the single-locked Unity batchmode lane.
- **Unity Single-Lock Invariant:** Only one worker owns `Unity.exe` batchmode (`sync-core` -> `unity-tests` -> `proof` -> `build`) at a time; run `dev.ps1 sync-core` before the Unity lane verifies.
- **Mandatory Local GPU First-Pass (`remaster/dev.ps1 local-ai` via standalone `llama.cpp`):** Primary backend is standalone Vulkan `llama.cpp` (`C:\Users\karti\.local\tools\llama.cpp`, zero background daemon, instant VRAM release on exit, optional Ollama fallback). Default to `qwen2.5:14b-instruct` (`--tier heavy`) for `summarize` and `draft-content` (C90 summaries, item/quest/encounter drafts) and `qwen2.5:7b-instruct` (`--tier fast`) for `log-triage` on failing logs `> 50` lines; run `vision-qa` first on batches of `>= 3` screenshots/sprites when vision weights (`mmproj` or Ollama fallback) are available.
- **8 GB RTX 5060 Ti VRAM Discipline:** `llama.cpp` one-shot calls release 100% of VRAM on exit; always run `remaster/dev.ps1 local-ai evict` before ComfyUI, Blender, Hunyuan3D, or Unity GPU captures if Ollama was touched, and still inspect final proof PNGs directly with `read_file`.

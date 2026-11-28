# Realmz HD-2D Remaster - Asset Provenance & Credits

Factual provenance ledger for all audio, scenario data, fonts, and visual assets shipped in `C:\Users\karti\realmz`.

---

## 1. Classic *Realmz* Base Audio & Scenario Data

- **Source Archive:** `Data Files/The Family Jewels.rsrc` (classic *Realmz* Macintosh resource fork; personal remaster project).
- **Extraction Pipeline:** `remaster/realmz-exporter/export_realmz.py` (with `resource_dasm` `v2026-09-03` for classic resource decoding).
- **Extracted Scope:** Base scenario geography/encounters (`land_0`, `dungeon_0`), classic SFX samples, and reference item/monster/spell tables mapped into `RealmzCore` and `RealmzUnity`.

## 2. Music Tracks & Foley (`Assets/Resources/RealmzAudio/`)

### Music (`Assets/Resources/RealmzAudio/music/*.ogg`)

All `11` Ogg Vorbis tracks under `remaster/RealmzUnity/Assets/Resources/RealmzAudio/music/` are sourced from the personal *Realmz* remaster archive and routed through `RealmzMasterMixer.mixer`:

- `battle.ogg`
- `camp.ogg`
- `cave.ogg`
- `create.ogg`
- `dungeon.ogg` (EBU R128 loudness-normalized to `-15.5 LUFS` via `remaster/audio-pipeline/audio_tools.py` `ffmpeg` `loudnorm`)
- `indoor.ogg` (EBU R128 loudness-normalized to `-15.5 LUFS` via `remaster/audio-pipeline/audio_tools.py` `ffmpeg` `loudnorm`)
- `items.ogg`
- `outdoor.ogg` (remastered with `-12` semitone pitch correction)
- `shop.ogg`
- `temple.ogg` (EBU R128 loudness-normalized to `-15.5 LUFS` via `remaster/audio-pipeline/audio_tools.py` `ffmpeg` `loudnorm`)
- `treasure.ogg`

All `11` BGM tracks are verified via `audio_tools.py audit --lufs` to sit within +/-4 LUFS of `-16 LUFS` (`0` BGM loudness outliers).

### Classic SFX De-Clipping (`Assets/Resources/RealmzAudio/sfx/*.wav`)

- All classic *Realmz* `.wav` effects under `remaster/RealmzUnity/Assets/Resources/RealmzAudio/sfx/` were scanned and attenuated via `remaster/audio-pipeline/audio_tools.py declip-sfx` (`--target-peak-db -1.5 --threshold-db -0.1` with 2 ms linear fade-in/out), eliminating all `peak_dbfs >= -0.1` clipping flags (`clipping_count == 0`).

### Deterministic UI & Combat Foley (`Assets/Resources/RealmzAudio/ui/*.wav`)

Generated deterministically in-repo via `remaster/audio-pipeline/audio_tools.py synth-ui` (44.1 kHz, mono, 16-bit PCM, normalized to `-3.0 dBFS`):

- `ui_hover_tick.wav`
- `ui_slate_click.wav`
- `ui_gold_chime.wav`
- `ui_error_thud.wav`
- `ui_equip_clink.wav`
- `sfx_shield_break.wav` (~320 ms crystalline shatter + low-end punch)
- `sfx_weakness_hit.wav` (~180 ms sharp resonant chime + impact transient)

## 3. Typography & Fonts

- **Display Headings:** `BlackChancery.ttf` (`remaster/RealmzUnity/Assets/Art/Cartography/UI/BlackChancery.ttf`), compiled into `RealmzDisplayFont.asset` for classic *Realmz* modal and header styling.
- **Body & Fallback UI Font:** `LiberationSans.ttf` (bundled Unity TextMeshPro default SDF font asset).

## 4. Original In-Repo HD-2D Art, Normals & UI Chrome

- **Cartography `64 px/m` Pipeline (`remaster/art-pipeline/cartography/`):**
  - `hero_redraw_pipeline.py` - `6` Bywater hero sprite sheets (`Idle`, `Walk`, `Attack`) + `+Y` normals (`36` PNGs under `Assets/Art/Cartography/units/`).
  - `monster_redraw_pipeline.py` - `8` M1 monster sprite sheets + `+Y` normals (`44` PNGs under `Assets/Art/Cartography/units/`).
  - `world_redraw_pipeline.py` - Bywater world props, `surface_oil.png`, `6` gold-framed hero portraits, `4` shopkeeper NPC sheets, and `8` Bywater buildings (`64` PNGs).
  - `ui_chrome_pipeline.py` - `14` deterministic `64` PPU `Point` RGBA 9-slice UI chrome sprites under `Assets/Art/Cartography/UI/`.
  - `palette_soc_sunlit_128.json` - `128`-color master palette governing all quantized Cartography assets.

## 5. Third-Party / CC0 / Freesound Additions Ledger

Record every external CC0, Freesound, or third-party asset added to `remaster/RealmzUnity/Assets/` or `remaster/audio-pipeline/` here before committing:

| Asset | Author | License | Source URL | Modifications |
| :--- | :--- | :--- | :--- | :--- |
| *(None added yet)* | - | - | - | - |

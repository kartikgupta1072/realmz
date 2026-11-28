# Realmz HD-2D Remaster - Art Bible (`64 px/m` Cartography Standard)

Concise, checkable visual contract for all sprites, tiles, props, normals, lighting, and UI chrome in `C:\Users\karti\realmz`. Every asset and proof screenshot must satisfy these rules before M1 sign-off.

---

## 1. Core Resolution & Texture Import Rules

- **Texel Density:** `64 px/m` (`128x128` tile and unit frames; `512x128` 4-frame animation strips).
- **Zero Mixels:** All world textures, sprites, and UI chrome share strict pixel-grid alignment with zero mixed texel scales.
- **Unity Importer Settings:**
  - `FilterMode.Point` (no bilinear or trilinear blur).
  - `TextureImporterCompression.Uncompressed` (no DXT/BC block artifacts).
  - `mipmapEnabled = false` on sprites, tiles, normals, and UI chrome.
  - `spritePixelsPerUnit = 64` (`64` PPU).

## 2. Palette, Outlines & Silhouette Hygiene

- **Master Palette:** `remaster/art-pipeline/palette_soc_sunlit_128.json` (`128` colors). Quantized world/unit/building/portrait sprites MUST have `0` off-palette pixels.
- **Ink Contours:** `#11131F` dark cobblestone-contrast ink outlines on units, props, and structures.
- **No Baked Shadows:** Zero baked floor or ground shadows on unit sprites (contact shadows and sun-angled shadows are rendered dynamically in-engine).
- **Trapped Pocket Punching:** Studio-white interior gaps (bow loops, staff/sun-mace gaps, blacksmith porch and temple belfry archways) MUST be punched cleanly to alpha `0` with zero hollow interior holes in solid surfaces.

## 3. Normals & `CartographyBillboard.shader`

- **Tangent-Space Normals:** OpenGL `+Y` up (`*_n.png`), imported as `NormalMap` with `sRGB = false` and `min_z >= 0.616` (55/45 Laigter + volumetric cylindrical/dome blend).
- **Zero Alpha-Edge Sun Rim (`DECISIONS.md` §3):** `_UnitSunRimStrength = 0` on **ALL 8** Bywater buildings (`Cartography_Prop_*.mat`) and **ALL 85** unit materials (`Cartography_Unit_*.mat`).
- **Volumetric Depth Sculpt:**
  - `_UnitDepthSculpt = 0.85` on unit materials.
  - `_BuildingDepthSculpt = 0.90` on building materials (wall-vs-roof macro-normal split and roof eave shadow crease).
- **Horizontal Flip Safety:** `_FlipX > 0.5` negates `normalTS.x` inside `CartographyBillboard.shader` so flipped units and props stay consistent with scene sun/moon direction.

## 4. Species & World Scale Hierarchy

- **Giant Rat:** `62-63 px`
- **Giant Frog:** `68-69 px`
- **Goblin (Raider / Archer):** `71-72 px`
- **Heroes & Town NPCs / Shopkeepers:** `89-93 px` (world scale `1.20f`, matching Sir Aldric)
- **Orc Brute / Warrior:** `99-100 px` (visually bulkier than Goblin and Giant Frog)

## 5. Camera, Time-of-Day & Chiaroscuro Lighting

- **Camera Rig:** FOV `34`, `48 deg` explore pitch / `64 deg` tactical combat pitch (`[T]` toggle).
- **Solar / Lunar Arc:** Continuous `1,440`-minute `7`-stop Smoothstep cycle (`Day` / `Dusk` / `Night`).
- **Night Readability:** Torch/brazier chiaroscuro lighting paired with `_GlobalNightRimStrength`, which multiplies by albedo (`color += albedo * _NightRimColor.rgb * rim`) for silhouette separation on unlit flanks without blowing out outlines.

## 6. UI Chrome ("Chiseled Slate & Forged Gold")

- **Typography:** `BlackChancery.ttf` (`RealmzDisplayFont.asset`) for display headings and modal titles; clean readable body/stat fonts with zero truncation (`...`).
- **9-Slice Chrome:** `64` PPU `Point` RGBA UI chrome sprites (`Assets/Art/Cartography/UI/`), rendered over `ModalBackdropScrim`.
- **Victory Screen Contract:** Option 2 pure selectable loot (`4`-across compact cards, default selected, inline stats, green up-arrow class-valid tags, gold up-arrow and heart-cross symbols beside `Lv`, Gold Coins icon, zero `MVP`, single `Take Selected` CTA).

## 7. Visual QA Exit Gate

- Every shader, terrain, prop, unit, UI, or art-import change MUST pass `realmz-visual-qa` with **zero P0 or P1 defects** against [art-director-rubric.md](file:///C:/Users/karti/realmz/.agents/skills/realmz-visual-qa/references/art-director-rubric.md).

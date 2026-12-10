# AGENTS.md

## Project Overview

Slay the Spire 2 character mod for 希儿 (Seele/Selee). C# / Godot 4.5.1 / .NET 9.0. Uses [BaseLib](https://alchyr.github.io/BaseLib-Wiki/docs/Features.html) modding framework and Harmony patching.

## Build & Run

- **Build**: `dotnet build` — auto-copies .dll, .pdb, and Selee.json to the game's mods folder **and** to the Workshop upload workspace `../upload/SeeleMod/content`
- **Publish**: `dotnet publish` — requires `GodotPath` set in `Directory.Build.props`; exports .pck via Godot headless, then copies the .pck to mods and to the Workshop workspace. **`.pck` is only produced by publish**, never by build
- **Workshop release**: `tools/upload_workshop.ps1` (publish Release → validate → `ModUploader.exe upload -w SeeleMod`). Workflow and failure modes: `.opencode/skills/workshop-upload/SKILL.md`
- The Workshop workspace (`../upload/SeeleMod/`) lives outside this repo and is gitignored by absence; if it's missing, the build copy is skipped with a message. Override with `/p:WorkshopUploadDir=...`
- **Prerequisite**: StS2 must be installed; `Sts2PathDiscovery.props` auto-discovers it from Steam. If not found, set `Sts2Path` manually in `Directory.Build.props`
- The game's `sts2.dll` and `0Harmony.dll` are referenced from `Sts2DataDir` (not packaged)
- `Krafs.Publicizer` makes originally private/protected game members accessible

## Architecture

```
SeleeCode/              # All C# mod code (namespace: Selee.SeleeCode.*)
  MainFile.cs           # Mod entry point — [ModInitializer], creates Harmony instance, PatchAll()
  Character/
    Selee.cs            # Character definition (PlaceholderCharacterModel), starting deck/relics/pools
    SeleeCardPool.cs    # Card pool (CustomCardPoolModel) — color, energy icons
    SeleeRelicPool.cs   # Relic pool
    SeleePotionPool.cs  # Potion pool
  Cards/
    SeleeCard.cs        # Abstract base for all cards — image paths, [Pool] annotation
  Powers/
    SeleePower.cs       # Abstract base for all powers — image paths, Type/StackType abstracts
  Relics/
    SeleeRelic.cs       # Abstract base for all relics — image paths, [Pool] annotation
  Potions/
    SeleePotion.cs      # Abstract base for all potions
  Patch/
    SeleeHook.cs        # Custom hook interface (ISeleeHook) for cross-entity interactions
    SeleeCardKeyword.cs # Custom card keywords via [CustomEnum]
  SolverCompat/
    SolverCompatBootstrap.cs # Loads the optional Selee.SolverCompat.dll satellite once CombatSolver is loaded
  Extensions/
    StringExtensions.cs # Asset path helpers (ImagePath, CardImagePath, PowerImagePath, etc.)

SolverCompat/           # Selee.SolverCompat.dll satellite project (CombatSolver recipes/patches).
                        # References CombatSolver; built and shipped only when the solver DLL is found
                        # at build time, loaded at runtime via reflection. Never referenced by Selee.dll.

Selee/                  # Godot resources (excluded from C# compilation)
  images/               # card_portraits/, powers/, relics/, charui/, scenes/
  localization/
    zhs/                # Chinese localization JSONs (cards, powers, relics, etc.)
    eng/                # English localization JSONs

tools/character_anim/   # Battle-visual asset pipeline (see docs/开发经验.md #28)
                        # source/ (Updream green-screen art) -> Selee/images/scenes/anim/
                        # process_sprites.py, build_scene.py, validate_scene.gd

tools/upload_workshop.ps1  # Workshop release: publish -> validate content/ -> ModUploader upload

docs/
  开发经验.md            # Hard-won implementation notes (read before implementing unknown effects)
  求解器适配记录.md      # CombatSolver adaptation: architecture, patch list, recipes, root causes
  测试报告/              # Automated in-game test reports
```

## Solver Compatibility

Optional adaptation layer for the CombatSolver mod (never required at runtime).

- `SeleeCode/SolverCompat/` — bootstrap in `Selee.dll`; detects the solver and loads the satellite
- `SolverCompat/` — satellite project `Selee.SolverCompat.dll`: gates, Harmony patches, card/power/relic recipes
- `docs/求解器适配记录.md` — authoritative notes: seam list, modeling rules, troubleshooting (read before touching this layer)

## Battle Visual

- `Selee/images/scenes/selee_creature_anim.tscn` — AnimationPlayer-driven `NCreatureVisuals` source scene
  (clips: `idle`, `attack`, `cast`, `hurt`, `die`, `revive`, `powerup`, `relaxed`). BaseLib auto-converts the
  scene and forwards creature animation triggers; non-looping clips call `play("idle")` at their end.
- `SeleeCode/Patch/SeleeCardCastAnimationPatch.cs` — Skill/Power cards trigger `Cast`/`PowerUp`
  (vanilla cards do this per-card; our cards do not).
- Art pipeline: `tools/character_anim/` — Updream green-screen poses → chroma key + alignment →
  `Selee/images/scenes/anim/`. Run `godot --headless --import` after changing images, then
  `dotnet publish -c Debug` to rebuild the PCK.

## Key Conventions

- **Naming**: Chinese names → pinyin (e.g. 量子叠加 → `LiangZiDieJia`). Power classes must have `Power` suffix
- **Localization keys**: Class name → UPPER_SNAKE_CASE with `SELEE-` prefix (e.g. `TongYao` → `SELEE-TONG_YAO`)
- **Base classes**: All mod entities inherit from `SeleeCard`, `SeleePower`, `SeleeRelic`, or `SeleePotion` — these handle image paths and pool registration automatically
- **Pool registration**: `[Pool]` attribute on base classes auto-registers all derived types; no manual pool setup needed
- **Image paths**: Handled by `StringExtensions` methods; fallback images exist for missing assets

## Localization

- Both `zhs/` and `eng/` must be updated for every new entity
- Power localization requires **three** keys: `title`, `description`, `smartDescription` — missing `smartDescription` causes build error `STS001`
- Dynamic var format: `{VarName:diff()}` for values, `{Amount}` for power stack count
- `energyIcons()` **must** have a count argument: `{Energy:energyIcons(1)}` (not `energyIcons()`)

## External References

- Game source (read-only): `%USERPROFILE%\Documents\sts_mods\sts2_src\src\Core\Models\` — reference for how vanilla cards/powers/relics work
- Game localization: `%USERPROFILE%\Documents\sts_mods\sts2_src\localization\zhs\` — find vanilla entity names by description
- BaseLib source: `%USERPROFILE%\Documents\sts_mods\sts2_lib\BaseLib-StS2\` — mod API implementations
- CombatSolver source (read-only): `%USERPROFILE%\Documents\sts_mods\CombatSolver\src\` — key dirs `HotKernel/` (import, sim, rules) and `Runtime/`; solver logs `%APPDATA%\SlayTheSpire2\logs\CombatSolver\`
- When implementing unknown effects: check `docs/开发经验.md` first, then vanilla code

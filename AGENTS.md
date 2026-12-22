# AGENTS.md

## Project Overview

Slay the Spire 2 character mod for 希儿 (Seele/Selee). C# / Godot 4.5.1 / .NET 9.0. Uses [BaseLib](https://alchyr.github.io/BaseLib-Wiki/docs/Features.html) modding framework and Harmony patching.

## Build & Run

- **Build**: `dotnet build` — auto-copies .dll, .pdb, and Selee.json to the game's mods folder **and** to the Workshop upload workspace `../upload/SeeleMod/content`. When CombatSolver.dll is found it also builds the solver-compat package and installs it as its own mod `<mods>/Selee.SolverCompat/` (and into `../upload/SeeleSolverCompat/content`)
- **Publish**: `dotnet publish` — requires `GodotPath` set in `Directory.Build.props`; exports .pck via Godot headless, then copies the .pck to mods and to the Workshop workspace. **`.pck` is only produced by publish**, never by build
- **Workshop release**: `tools/upload_workshop.ps1` (publish Release → validate → `ModUploader.exe upload -w SeeleMod`, then the compat package). Workflow and failure modes: `.opencode/skills/workshop-upload/SKILL.md`
- **Workshop mod rules** (https://www.megacrit.com/sts2-mod-rules/): C#/GDScript code only, no launching other programs, **no loading DLL/PCK by path at runtime** (use the manifest `has_dll`/`has_pck`/`extra_dlls`/`extra_pcks`), no obfuscation/encryption, prefer `ModStorage` for files. `export_presets.cfg`'s `exclude_filter` keeps scripts/tools/`SolverCompat/`/`bin`/`obj` out of the `.pck`, `Directory.Build.targets` strips `.py` from every project's `Content`/`None`/`EmbeddedResource`, and `dotnet publish` runs `tools/verify_release_rules.ps1` on the produced `.pck`/`.dll` (fails the publish on scripts, native binaries or non-.NET DLLs)
- The Workshop workspaces (`../upload/SeeleMod/`, `../upload/SeeleSolverCompat/`) live outside this repo and are gitignored by absence; if missing, the build copy is skipped with a message. Override with `/p:WorkshopUploadDir=...` / `/p:CompatWorkshopUploadDir=...`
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
  Extensions/
    StringExtensions.cs # Asset path helpers (ImagePath, CardImagePath, PowerImagePath, etc.)

SolverCompat/           # SEPARATE mod "Selee.SolverCompat" (CombatSolver recipes/patches).
                        # Own manifest Selee.SolverCompat.json, dependencies Selee + CombatSolver;
                        # the game loads it only when both are enabled. References CombatSolver;
                        # built only when the solver DLL is found at build time. Never referenced
                        # or loaded by Selee.dll (2026-12 Workshop rule 3).

Selee/                  # Godot resources (excluded from C# compilation)
  images/               # card_portraits/, powers/, relics/, charui/, scenes/
  localization/
    zhs/                # Chinese localization JSONs (cards, powers, relics, etc.)
    eng/                # English localization JSONs

tools/character_anim/   # Battle-visual asset pipeline (see docs/开发经验/美术特效音效/自定义角色战斗动态形象-Godot动画场景-AnimationPlayer-绿幕抠图-动画调优.md)
                        # source/ (Updream green-screen art) -> Selee/images/scenes/anim/
                        # process_sprites.py, build_scene.py, validate_scene.gd
tools/solver_offline_test/  # Offline HotKernel verification for the SolverCompat layer: synthetic combat
                            # root + real recipes/patches, no game launch. Run after touching any
                            # turn-start recipe or play-resolution patch (see docs/求解器适配记录.md
                            # §5.6, docs/开发经验/求解器适配/回合开始能力钩子时序-AfterEnergyReset缺位-补丁开槽-离线时序验证.md,
                            # docs/开发经验/求解器适配/Harmony后缀不能沿用牌堆下标-结果牌堆改写-前缀记uid-后缀按uid定位.md)

tools/upload_workshop.ps1      # Workshop release: publish -> validate content/ -> ModUploader upload
                               # (main mod, then the Selee.SolverCompat package)
tools/verify_release_rules.ps1 # Release gate for the Workshop mod rules
tools/check_encoding.py        # UTF-8 / .ps1 BOM / CRLF check (`python tools/check_encoding.py`);
                               # PS 5.1 reads BOM-less .ps1 as ANSI, so Chinese scripts need a BOM

docs/
  开发经验/              # Hard-won implementation notes, indexed by purpose subdirectory + keyword filename
                         # (read 开发经验/README.md first; check relevant subdirectory before implementing unknown effects)
  求解器适配记录.md      # CombatSolver adaptation: architecture, patch list, recipes, root causes
  测试报告/              # Automated in-game test reports
```

## Solver Compatibility

Optional adaptation layer for the CombatSolver mod, shipped as its **own** Workshop item (`Selee.SolverCompat`), never required at runtime.

- `SolverCompat/` — the compat mod: `SolverCompatInit` (`[ModInitializer]`), gates, Harmony patches, card/power/relic recipes; `Selee.SolverCompat.json` declares `dependencies: [Selee, CombatSolver]`, so the game loads it only when both are installed and enabled
- `Selee.dll` has **no** CombatSolver reference and does **not** load the compat assembly (2026-12 Workshop rule 3 forbids runtime DLL loading); do **not** put it in `Selee.json`'s `extra_dlls` either — the game would then add it to `mod.assemblies` and BaseLib's `PostModInitPatch` would resolve its static fields, throwing for every player without the solver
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
- When implementing unknown effects: check `docs/开发经验/` first (enter the matching purpose subdirectory and scan keyword filenames; `docs/开发经验/README.md` explains the layout), then vanilla code

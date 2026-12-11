using MegaCrit.Sts2.Core.Modding;

namespace Selee.SeleeCode.SolverCompat;

/// <summary>
/// Mod entry point of the standalone solver-compat package
/// (manifest <c>SolverCompat/Selee.SolverCompat.json</c>, id <c>Selee.SolverCompat</c>).
///
/// It used to be a satellite assembly that <c>Selee.dll</c> loaded by path from the mod folder
/// (<c>AssemblyLoadContext</c>'s path-loading API) once the solver was detected. The 2026-12
/// Workshop rules forbid loading code by path at runtime, and listing it in Selee's
/// <c>extra_dlls</c> is not an option either: the game would put it into <c>mod.assemblies</c> and
/// BaseLib's <c>PostModInitPatch</c> takes <c>FieldType</c> of every static field of every mod type
/// (no try/catch), which throws for every player without CombatSolver.
///
/// As its own mod with <c>dependencies: [Selee, CombatSolver]</c> the game loads it only when both
/// dependencies are installed and enabled, and refuses it otherwise (<c>MOD_ERROR.MISSING_DEPENDENCY</c>)
/// before any of its types are scanned - no runtime loading, nothing scanned while the solver is
/// absent.
/// </summary>
[ModInitializer(nameof(Initialize))]
public static class SolverCompatInit
{
    public static void Initialize()
    {
        CompatEntry.Install();
    }
}

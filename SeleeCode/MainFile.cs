using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

namespace Selee.SeleeCode;

[ModInitializer(nameof(Initialize))]
public partial class MainFile : Node
{
    public const string ModId = "Selee"; //Used for resource filepath
    public const string ResPath = $"res://{ModId}";

    public static MegaCrit.Sts2.Core.Logging.Logger Logger { get; } =
        new(ModId, MegaCrit.Sts2.Core.Logging.LogType.Generic);

    public static void Initialize()
    {
        //If you want to use scripts defined in your mod for Godot scenes, uncomment the following line.
        //Godot.Bridge.ScriptManagerBridge.LookupScriptsInAssembly(Assembly.GetExecutingAssembly());

        Harmony harmony = new(ModId);

        harmony.PatchAll();

        // CombatSolver compat layer (compiled in only when the solver DLL was
        // present at build time; no-ops when the solver mod is not loaded).
        OnSolverCompatReady();
    }

    // Implemented in SolverCompat/SolverCompatBootstrap.cs when building with
    // the CombatSolver reference; otherwise the call is compiled out.
    static partial void OnSolverCompatReady();
}
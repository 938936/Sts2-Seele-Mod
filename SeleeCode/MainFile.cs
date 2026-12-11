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

        // The CombatSolver compat layer is NOT loaded from here: since the 2026-12 Workshop
        // rules a mod may not load DLLs by path at runtime. It ships as its own mod
        // ("Selee.SolverCompat", see SolverCompat/Selee.SolverCompat.json) whose manifest
        // depends on Selee + CombatSolver, and installs itself from its own initializer.
    }
}

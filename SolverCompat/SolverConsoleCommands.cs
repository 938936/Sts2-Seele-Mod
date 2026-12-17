using CombatSolver;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes;

namespace Selee.SeleeCode.SolverCompat;

/// <summary>
/// Developer-console control surface for CombatSolver, shipped with the compat mod so automated
/// tests can drive the solver without clicking its Godot overlay (window automation / DPI math).
///
/// Usage:
///   solver on|off|toggle                  enable/disable the solver (persisted, same as panel button)
///   solver panel show|hide|toggle         show/hide the solver overlay (same intent as Ctrl+F9)
///   solver auto on|off|toggle             toggle the full-auto execution in the current combat
///   solver speed follow|normal|fast|instant   set auto-play speed for subsequent deployments
///   solver status                         print the current control state
///
/// The game's DevConsole discovers subclasses of <see cref="AbstractConsoleCmd"/> in mod
/// assemblies via <c>ReflectionHelper.GetSubtypesInMods&lt;AbstractConsoleCmd&gt;()</c>, so no
/// manual registration is required.
/// </summary>
public sealed class SolverConsoleCommand : AbstractConsoleCmd
{
    private static readonly string[] Subcommands =
    [
        "on",
        "off",
        "toggle",
        "panel",
        "auto",
        "speed",
        "status",
    ];

    private static readonly string[] ToggleValues = ["on", "off", "toggle"];
    private static readonly string[] PanelValues = ["show", "hide", "toggle"];
    private static readonly string[] SpeedValues = ["follow", "normal", "fast", "instant"];

    private const string Usage =
        "Usage: solver <on|off|toggle | panel show|hide|toggle | auto on|off|toggle | " +
        "speed follow|normal|fast|instant | status>";

    public override string CmdName => "solver";

    public override string Args =>
        "<on|off|toggle | panel show|hide|toggle | auto on|off|toggle | " +
        "speed follow|normal|fast|instant | status>";

    public override string Description =>
        "Controls CombatSolver: solver switch, panel visibility, full-auto button, and auto-play speed.";

    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (!CompatEntry.IsInstalled)
        {
            return Failure(
                "Selee.SolverCompat is not installed (solver API mismatch or initialization failed).");
        }
        if (args.Length == 0)
            return Failure(Usage);

        string subcommand = args[0].Trim().ToLowerInvariant();
        switch (subcommand)
        {
            case "on":
            case "enable":
                return args.Length == 1 ? SetSolverEnabled(true) : Failure(Usage);
            case "off":
            case "disable":
                return args.Length == 1 ? SetSolverEnabled(false) : Failure(Usage);
            case "toggle":
                return args.Length == 1 ? SetSolverEnabled(!SolverController.SolverDisabled) : Failure(Usage);
            case "panel":
                return args.Length == 2 ? HandlePanel(args[1]) : Failure(Usage);
            case "auto":
                return args.Length == 2 ? HandleAuto(args[1]) : Failure(Usage);
            case "speed":
                if (args.Length == 1)
                    return Success($"speed={SpeedName(SolverSettings.Current.DeploymentFastMode)}");
                return args.Length == 2 ? HandleSpeed(args[1]) : Failure(Usage);
            case "status":
                return args.Length == 1 ? Status() : Failure(Usage);
            default:
                return Failure($"Unknown solver subcommand '{args[0]}'.\n{Usage}");
        }
    }

    public override CompletionResult GetArgumentCompletions(Player? player, string[] args)
    {
        if (args.Length <= 1)
        {
            return CompleteArgument(
                Subcommands,
                Array.Empty<string>(),
                args.Length == 0 ? string.Empty : args[0],
                CompletionType.Subcommand);
        }
        if (args.Length == 2)
        {
            string subcommand = args[0].Trim().ToLowerInvariant();
            string[]? values = subcommand switch
            {
                "panel" => PanelValues,
                "auto" => ToggleValues,
                "speed" => SpeedValues,
                _ => null,
            };
            if (values != null)
                return CompleteArgument(values, [args[0]], args[1]);
        }
        return new CompletionResult
        {
            Type = CompletionType.Argument,
            ArgumentContext = CmdName,
        };
    }

    private static CmdResult SetSolverEnabled(bool enabled)
    {
        bool disabled = !enabled;
        bool unchanged = SolverController.SolverDisabled == disabled;
        if (!unchanged)
            SolverController.SetSolverDisabled(disabled);
        MainFile.Logger.Info(
            $"[Selee/SolverCompat] console command: solver {(unchanged ? "(unchanged) " : string.Empty)}" +
            $"enabled={enabled.ToString().ToLowerInvariant()}");
        return Success($"solver={(enabled ? "enabled" : "disabled")}" +
            (unchanged ? " (unchanged)" : string.Empty));
    }

    private static CmdResult HandlePanel(string value)
    {
        if (!TryParseVisibility(value, out bool? show))
            return Failure($"Invalid panel action '{value}'. Expected show|hide|toggle.\n{Usage}");
        if (CombatSolver.Entry.IsLiveAutoPilotMode)
            return Failure("Panel control is unavailable in live auto-pilot mode.");

        bool hidden = show.HasValue ? !show.Value : !SolverOverlay._userHiddenFromShortcut;
        // Mirror Ctrl+F9: keep the user-hidden intent so every later ShowLayer() respects it,
        // and apply it immediately to an already-created overlay layer.
        SolverOverlay._userHiddenFromShortcut = hidden;
        CanvasLayer? layer = SolverOverlay._layer;
        if (layer != null && GodotObject.IsInstanceValid(layer))
            layer.Visible = !hidden;

        MainFile.Logger.Info(
            $"[Selee/SolverCompat] console command: solver panel={(hidden ? "hidden" : "shown")}");
        return Success($"panel={(hidden ? "hidden" : "shown")}");
    }

    private static CmdResult HandleAuto(string value)
    {
        bool current = SolverController.FullAutoEnabled;
        if (!TryParseToggle(value, current, out bool target))
            return Failure($"Invalid auto action '{value}'. Expected on|off|toggle.\n{Usage}");
        if (target == current)
            return Success($"full_auto={(current ? "on" : "off")} (unchanged)");

        NGame? host = NGame.Instance;
        CombatState? state = CombatManager.Instance.DebugOnlyGetState();
        if (host == null || state == null || !CombatManager.Instance.IsInProgress
            || CombatManager.Instance.IsOverOrEnding)
        {
            return Failure("full_auto can only be changed during an active combat.");
        }
        if (target && SolverController.SolverDisabled)
            return Failure("Solver is disabled. Run 'solver on' first.");

        SolverController.SetFullAuto(host, state, target);
        bool actual = SolverController.FullAutoEnabled;
        MainFile.Logger.Info(
            $"[Selee/SolverCompat] console command: solver full_auto={(actual ? "on" : "off")} " +
            $"requested={(target ? "on" : "off")}");
        if (target && !actual)
            return Failure("full_auto was rejected by the solver (not in a playable player turn?).");
        return Success($"full_auto={(actual ? "on" : "off")}");
    }

    private static CmdResult HandleSpeed(string value)
    {
        if (!TryParseSpeed(value, out SolverDeploymentFastMode mode))
        {
            return Failure(
                $"Invalid speed '{value}'. Expected follow|normal|fast|instant.\n{Usage}");
        }

        SolverSettings.Update(SolverSettings.Current with { DeploymentFastMode = mode });
        string name = SpeedName(mode);
        MainFile.Logger.Info($"[Selee/SolverCompat] console command: solver speed={name}");
        return Success($"speed={name}");
    }

    private static CmdResult Status()
    {
        string solver = SolverController.SolverDisabled ? "disabled" : "enabled";
        string panel = SolverOverlay._userHiddenFromShortcut ? "hidden" : "shown";
        string auto = SolverController.FullAutoEnabled ? "on" : "off";
        string speed = SpeedName(SolverSettings.Current.DeploymentFastMode);
        string combat = CombatManager.Instance.IsInProgress ? "active" : "inactive";
        return Success(
            $"solver={solver} panel={panel} full_auto={auto} speed={speed} combat={combat}");
    }

    private static bool TryParseVisibility(string value, out bool? show)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "show":
            case "on":
                show = true;
                return true;
            case "hide":
            case "off":
                show = false;
                return true;
            case "toggle":
                show = null;
                return true;
            default:
                show = null;
                return false;
        }
    }

    private static bool TryParseToggle(string value, bool current, out bool target)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "on":
            case "enable":
            case "enabled":
            case "true":
            case "1":
                target = true;
                return true;
            case "off":
            case "disable":
            case "disabled":
            case "false":
            case "0":
                target = false;
                return true;
            case "toggle":
                target = !current;
                return true;
            default:
                target = current;
                return false;
        }
    }

    private static bool TryParseSpeed(string value, out SolverDeploymentFastMode mode)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "follow":
            case "followgame":
            case "follow_game":
            case "system":
            case "game":
            case "跟随":
            case "跟随系统":
            case "跟随游戏":
                mode = SolverDeploymentFastMode.FollowGame;
                return true;
            case "normal":
            case "正常":
                mode = SolverDeploymentFastMode.Normal;
                return true;
            case "fast":
            case "快速":
                mode = SolverDeploymentFastMode.Fast;
                return true;
            case "instant":
            case "瞬间":
                mode = SolverDeploymentFastMode.Instant;
                return true;
            default:
                mode = SolverDeploymentFastMode.FollowGame;
                return false;
        }
    }

    private static string SpeedName(SolverDeploymentFastMode mode)
        => mode switch
        {
            SolverDeploymentFastMode.FollowGame => "follow",
            SolverDeploymentFastMode.Normal => "normal",
            SolverDeploymentFastMode.Fast => "fast",
            SolverDeploymentFastMode.Instant => "instant",
            _ => mode.ToString(),
        };

    private static CmdResult Success(string message) => new(true, message);

    private static CmdResult Failure(string message) => new(false, message);
}

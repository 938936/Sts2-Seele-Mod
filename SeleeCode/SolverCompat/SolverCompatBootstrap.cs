using System.Reflection;
using System.Runtime.Loader;

namespace Selee.SeleeCode.SolverCompat;

/// <summary>
/// Optional bridge into the "战斗路线求解器" (CombatSolver) mod.
///
/// Selee.dll deliberately has **no compile-time reference** to CombatSolver: the solver-specific
/// code (recipes, Harmony patches, simulation helpers) lives in the separate
/// <c>Selee.SolverCompat.dll</c>, which is only produced when the solver mod was present at build
/// time and only loaded at runtime once the solver assembly itself is loaded (i.e. the mod is
/// installed *and* enabled in-game).
///
/// Why the split: the game's mod loader, BaseLib's PostModInit and RitsuLib all reflect over mod
/// assemblies (GetTypes()/FieldType). Any CombatSolver type appearing in a type-level member of
/// Selee.dll (delegate signature, field type, ...) would make those scans throw
/// FileNotFoundException when the solver is absent — the game would fail to start. Keeping the
/// solver types in a lazily loaded satellite assembly makes Selee.dll unconditionally loadable.
/// </summary>
internal static class SolverCompatBootstrap
{
    private const string SolverAssemblyName = "CombatSolver";
    private const string CompatAssemblyFile = "Selee.SolverCompat.dll";
    private const string CompatEntryType = "Selee.SeleeCode.SolverCompat.CompatEntry";
    private const string CompatEntryMethod = "Install";

    private static bool _attempted;
    private static bool _handled;

    /// <summary>Called from <see cref="MainFile.Initialize"/>.</summary>
    public static void TryInstall()
    {
        if (_attempted)
            return;
        _attempted = true;

        try
        {
            Assembly? solver = FindLoadedSolverAssembly();
            if (solver != null)
            {
                Install(solver);
                return;
            }

            // The solver may load after Selee (load order is not guaranteed).
            AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
        }
        catch (Exception ex)
        {
            LogError("bootstrap", ex);
        }
    }

    private static void OnAssemblyLoad(object? sender, AssemblyLoadEventArgs args)
    {
        try
        {
            if (args.LoadedAssembly.GetName().Name != SolverAssemblyName)
                return;

            AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
            Install(args.LoadedAssembly);
        }
        catch (Exception ex)
        {
            LogError("assemblyLoad", ex);
        }
    }

    private static Assembly? FindLoadedSolverAssembly()
        => AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(static a => string.Equals(a.GetName().Name, SolverAssemblyName, StringComparison.Ordinal));

    /// <summary>True when the CombatSolver mod assembly is loaded in this process.</summary>
    public static bool IsSolverLoaded => FindLoadedSolverAssembly() != null;

    private static void Install(Assembly solverAssembly)
    {
        if (_handled)
            return;
        _handled = true;

        try
        {
            Version version = solverAssembly.GetName().Version ?? new Version(0, 0, 0);
            MainFile.Logger.Info($"[Selee/SolverCompat] 检测到战斗路线求解器 v{version}，正在安装适配层…");

            Assembly selee = typeof(MainFile).Assembly;
            string? modDir = Path.GetDirectoryName(selee.Location);
            string compatPath = Path.Combine(modDir ?? string.Empty, CompatAssemblyFile);
            if (!File.Exists(compatPath))
            {
                MainFile.Logger.Info(
                    $"[Selee/SolverCompat] 未找到适配层程序集 '{CompatAssemblyFile}'" +
                    "（构建时未检测到求解器），跳过适配；希儿mod继续正常运行。");
                return;
            }

            AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(selee) ?? AssemblyLoadContext.Default;
            Assembly compat = context.LoadFromAssemblyPath(compatPath);

            MethodInfo? entry = compat.GetType(CompatEntryType)?.GetMethod(
                CompatEntryMethod, BindingFlags.Public | BindingFlags.Static);
            if (entry == null)
            {
                MainFile.Logger.Warn(
                    $"[Selee/SolverCompat] 适配层程序集缺少入口 {CompatEntryType}.{CompatEntryMethod}，已跳过适配。");
                return;
            }

            entry.Invoke(null, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            LogError("install", ex.InnerException);
            MainFile.Logger.Warn("[Selee/SolverCompat] 适配层安装失败，已自动禁用。");
        }
        catch (Exception ex)
        {
            LogError("install", ex);
            MainFile.Logger.Warn("[Selee/SolverCompat] 适配层安装失败，已自动禁用。");
        }
    }

    private static void LogError(string stage, Exception ex)
        => MainFile.Logger.Error($"[Selee/SolverCompat] stage={stage} exception={ex}");
}

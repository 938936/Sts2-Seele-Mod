using System.Reflection;
using CombatSolver;
using CombatSolver.HotKernel;
using HarmonyLib;

namespace Selee.SeleeCode.SolverCompat;

/// <summary>
/// Entry point of the standalone solver-compat mod (<c>Selee.SolverCompat.dll</c>).
///
/// This assembly references CombatSolver and is shipped as its own mod whose manifest depends on
/// Selee and CombatSolver (see <see cref="SolverCompatInit"/>), so the game only loads it when both
/// are installed and enabled. Selee.dll itself has no compile-time reference to CombatSolver, so the
/// game's mod loader / BaseLib / RitsuLib can always enumerate and reflect over Selee.dll even when
/// the solver is absent (see docs/求解器适配记录.md §4.10).
/// </summary>
public static class CompatEntry
{
    private static bool _installed;

    /// <summary>True once the compat layer installed (and its solver seams passed verification).</summary>
    public static bool IsInstalled => _installed;

    /// <summary>Called from <see cref="SolverCompatInit"/> once the game loaded this mod.</summary>
    public static void Install()
    {
        if (_installed)
            return;
        _installed = true;

        // Everything below depends on CombatSolver's internal API surface, which changes between
        // solver releases. A build compiled against an older solver can fail *before* any of our
        // code runs (the JIT resolves `typeof(...)` of a removed type, so a try/catch inside
        // VerifySeams never gets a chance). Catch here so a version drift only disables the layer
        // with a warning instead of surfacing a mod-initializer exception.
        try
        {
            if (!VerifySeams())
            {
                MainFile.Logger.Warn(
                    "[Selee/SolverCompat] 求解器版本与适配层不匹配（缺少预期的内部接口），已跳过适配。" +
                    "希儿mod将继续正常运行，但求解器不会为希儿的战斗提供路线计算。");
                _installed = false;
                return;
            }

            RegisterContent();
            SolverCompatPatches.Apply(new Harmony($"{MainFile.ModId}.SolverCompat"));
            MainFile.Logger.Info("[Selee/SolverCompat] 战斗路线求解器适配层安装成功：希儿的卡牌、能力与遗物已接入求解器模拟。");
        }
        catch (Exception ex) when (ex is TypeLoadException or FileNotFoundException or FileLoadException
                                       or MissingMemberException or BadImageFormatException)
        {
            // Typical shape: CombatSolver.dll was updated (types/members renamed or removed) but the
            // compat package was built against the previous version.
            _installed = false;
            MainFile.Logger.Warn(
                $"[Selee/SolverCompat] 适配层与当前战斗路线求解器版本不兼容（{ex.GetType().Name}: {ex.Message}），已自动禁用。" +
                "希儿本体与求解器本身不受影响；更新希儿的求解器兼容包或求解器到匹配版本后即可恢复。");
        }
        catch (Exception ex)
        {
            _installed = false;
            MainFile.Logger.Warn($"[Selee/SolverCompat] stage=install exception={ex}");
            MainFile.Logger.Warn("[Selee/SolverCompat] 适配层安装失败，已自动禁用。");
        }
    }

    /// <summary>
    /// Runtime signature self-check: every internal member this layer touches must exist,
    /// otherwise we cleanly refuse to patch (users with a mismatched solver build must never hit
    /// errors from the Selee mod).
    /// </summary>
    private static bool VerifySeams()
    {
        try
        {
            List<string> missing = [];
            const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

            // Name-existence check (overloads are fine: call sites bind at compile time via the
            // publicized reference; AccessTools.Method would throw AmbiguousMatchException).
            void CheckName(Type type, string name)
            {
                try
                {
                    if (!type.GetMethods(All).Any(m => m.Name == name))
                        missing.Add($"{type.Name}.{name}");
                }
                catch (Exception ex)
                {
                    missing.Add($"{type.Name}.{name} ({ex.GetType().Name})");
                }
            }

            CheckName(typeof(VanillaRootGate), "ValidateVanillaOnly");
            CheckName(typeof(HotCombatEngine), "ExecuteCardEffects");
            CheckName(typeof(HotCombatEngine), "DispatchSinglePowerHook");
            CheckName(typeof(HotCombatEngine), "ExecuteSingleTargetAttack");
            CheckName(typeof(HotCombatEngine), "ApplyPower");
            CheckName(typeof(HotCombatEngine), "GainBlockInternal");
            CheckName(typeof(HotCombatEngine), "DealDamageInternal");
            CheckName(typeof(HotCombatEngine), "DrawCards");
            CheckName(typeof(HotCombatEngine), "ApplyPowerToAllLivingEnemies");
            CheckName(typeof(HotCombatEngine), "SetPowerAmount");
            CheckName(typeof(HotCombatEngine), "RemovePowerAt");
            CheckName(typeof(HotCombatEngine), "FindPowerIndex");
            CheckName(typeof(HotCombatEngine), "GetPowerAmount");
            CheckName(typeof(HotCombatEngine), "HealCreature");
            CheckName(typeof(HotCombatEngine), "GainEnergy");
            CheckName(typeof(HotCombatEngine), "DamageRandomEnemy");
            CheckName(typeof(HotCombatEngine), "ExhaustCard");
            CheckName(typeof(HotCombatEngine), "AddGeneratedFixedCard");
            CheckName(typeof(HotCombatEngine), "CostAddThisCombat");
            CheckName(typeof(HotCombatEngine), "CostAddThisTurn");
            CheckName(typeof(HotCombatEngine), "TrySelectMandatorySingleCard");
            CheckName(typeof(HotCombatEngine), "GetNamedVarDecimal");
            CheckName(typeof(HotCombatEngine), "GetNamedVarInt");
            CheckName(typeof(HotCombatEngine), "GetEffectiveCardTargetType");
            CheckName(typeof(HotCombatEngine), "ResolveMovedCardInPlay");
            CheckName(typeof(HotCombatEngine), "UpgradeCard");
            CheckName(typeof(HotCombatEngine), "GetInitialCardFlags");
            CheckName(typeof(HotCombatEngine), "TriggerAfterEnergyResetPowers");
            CheckName(typeof(HotCombatEngine), "IsOverOrEnding");
            CheckName(typeof(HotCombatEngine), "IsValidEnemyTarget");
            CheckName(typeof(HotRootBuilder), "BuildFromLive");
            CheckName(typeof(HotImportSupport), "IsSemanticVar");
            CheckName(typeof(HotRelics), "DispatchRelicHook");
            CheckName(typeof(SolverController), "SetSolverDisabled");
            CheckName(typeof(SolverController), "SetFullAuto");
            CheckName(typeof(SolverSettings), "Update");
            CheckName(typeof(SolverOverlay), "ToggleVisibilityFromShortcut");
            if (AccessTools.Field(typeof(SolverOverlay), "_userHiddenFromShortcut") == null)
                missing.Add("SolverOverlay._userHiddenFromShortcut (field)");
            if (AccessTools.Field(typeof(SolverOverlay), "_layer") == null)
                missing.Add("SolverOverlay._layer (field)");

            if (AccessTools.TypeByName("CombatSolver.HotKernel.HotRootBuilder+BuilderContext") == null)
                missing.Add("HotRootBuilder+BuilderContext (type)");
            if (AccessTools.Field(typeof(HotPowerDef), "<HookMask>k__BackingField") == null)
                missing.Add("HotPowerDef.<HookMask>k__BackingField");
            if (AccessTools.Field(typeof(HotPowerDef), "<CanHealPlayer>k__BackingField") == null)
                missing.Add("HotPowerDef.<CanHealPlayer>k__BackingField");
            if (AccessTools.Field(typeof(HotPowerDef), "<SetupWeight>k__BackingField") == null)
                missing.Add("HotPowerDef.<SetupWeight>k__BackingField");
            if (AccessTools.Field(typeof(HotCardDef), "<CanHealPlayer>k__BackingField") == null)
                missing.Add("HotCardDef.<CanHealPlayer>k__BackingField");
            if (AccessTools.Field(typeof(HotCardDef), "<SetupWeight>k__BackingField") == null)
                missing.Add("HotCardDef.<SetupWeight>k__BackingField");
            if (AccessTools.Field(typeof(HotRelicDef), "<HookMask>k__BackingField") == null)
                missing.Add("HotRelicDef.<HookMask>k__BackingField");

            if (missing.Count > 0)
            {
                MainFile.Logger.Warn($"[Selee/SolverCompat] 自检失败，缺失接口: {string.Join(", ", missing)}");
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"[Selee/SolverCompat] VerifySeams exception: {ex}");
            return false;
        }
    }

    private static void RegisterContent()
    {
        SeleeCardRecipes.RegisterAll();
        SeleePowerRecipes.RegisterAll();
        SeleeRelicRecipes.RegisterAll();
    }
}

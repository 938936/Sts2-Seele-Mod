using System.Reflection;
using CombatSolver;
using CombatSolver.HotKernel;
using HarmonyLib;

namespace Selee.SeleeCode.SolverCompat;

/// <summary>
/// Entry point of the optional <c>Selee.SolverCompat.dll</c> assembly.
///
/// This assembly is compiled only when CombatSolver.dll was present on the build machine and is
/// loaded by <see cref="SolverCompatBootstrap"/> at runtime only after the solver mod is actually
/// loaded (installed + enabled). Selee.dll itself has no compile-time reference to CombatSolver,
/// so the game's mod loader / BaseLib / RitsuLib can always enumerate and reflect over Selee.dll
/// even when the solver is absent (see docs/求解器适配记录.md §4.10).
/// </summary>
public static class CompatEntry
{
    private static bool _installed;

    /// <summary>Called through reflection from <see cref="SolverCompatBootstrap"/>.</summary>
    public static void Install()
    {
        if (_installed)
            return;
        _installed = true;

        if (!VerifySeams())
        {
            MainFile.Logger.Warn(
                "[Selee/SolverCompat] 求解器版本与适配层不匹配（缺少预期的内部接口），已跳过适配。" +
                "希儿mod将继续正常运行，但求解器不会为希儿的战斗提供路线计算。");
            _installed = false;
            return;
        }

        try
        {
            RegisterContent();
            SolverCompatPatches.Apply(new Harmony($"{MainFile.ModId}.SolverCompat"));
            MainFile.Logger.Info("[Selee/SolverCompat] 战斗路线求解器适配层安装成功：希儿的卡牌、能力与遗物已接入求解器模拟。");
        }
        catch (Exception ex)
        {
            _installed = false;
            MainFile.Logger.Error($"[Selee/SolverCompat] stage=install exception={ex}");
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
            CheckName(typeof(HotCombatEngine), "IsOverOrEnding");
            CheckName(typeof(HotCombatEngine), "IsValidEnemyTarget");
            CheckName(typeof(HotRootBuilder), "BuildFromLive");
            CheckName(typeof(HotImportSupport), "IsSemanticVar");
            CheckName(typeof(InCombatRustKernelEligibility), "AssessHostEligibility");
            CheckName(typeof(HotRelics), "DispatchRelicHook");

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

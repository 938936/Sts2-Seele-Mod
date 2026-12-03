using CombatSolver.HotKernel;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using Selee.SeleeCode.Powers;
using Selee.SeleeCode.Relics;

namespace Selee.SeleeCode.SolverCompat;

/// <summary>
/// Simulation recipes for Selee relics.
///
/// TongYao (童谣) needs no simulation: its BeforeCombatStart power application happens in the
/// live game before the solver captures the combat root, so the applied 量子叠加 stacks are
/// already part of the captured state.
///
/// ZhuoHaiZhiRui (濯海之蕊) applies 量子叠加 4/2/1 on player turns 1/2/3 — that runs after the
/// root capture, so it is modelled here via the AfterSideTurnStart relic hook.
/// </summary>
internal static class SeleeRelicRecipes
{
    internal sealed class SeleeRelicRecipe
    {
        public required Type RelicType;

        // See SeleePowerRecipe.HookMask: CombatSolver value types must not appear as fields.
        private ulong _hookMask;
        public HotHookMask HookMask
        {
            get => (HotHookMask)_hookMask;
            set => _hookMask = (ulong)value;
        }

        public SeleeRelicHook<HotHookArgs>? Hook;
    }

    private static readonly Dictionary<Type, SeleeRelicRecipe> ByType = new();
    private static readonly Dictionary<string, SeleeRelicRecipe> ByEntry = new(StringComparer.Ordinal);

    public static SeleeRelicRecipe? Find(Type type) => ByType.GetValueOrDefault(type);

    public static SeleeRelicRecipe? FindByEntry(string entry) => ByEntry.GetValueOrDefault(entry);

    public static void RegisterAll()
    {
        // 濯海之蕊: player turns 1/2/3 apply 量子叠加 4/2/1.
        Register(new SeleeRelicRecipe
        {
            RelicType = typeof(ZhuoHaiZhiRui),
            HookMask = HotHookMask.AfterSideTurnStart,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, byte activeRelicIdx, HotRelicDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.AfterSideTurnStart || args.Side != HotCombatSide.Player)
                    return;
                int turn = s.PlayerTurnNumber;
                // Turn numbers are 1-based; 0 can appear transiently during turn setup.
                if (turn <= 0)
                    turn = 1;
                int amount = turn switch
                {
                    1 => 4,
                    2 => 2,
                    3 => 1,
                    _ => 0,
                };
                if (amount > 0)
                    SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, 0, typeof(LiangZiDieJiaPower), amount, isCardSource: false);
            },
        });
    }

    private static void Register(SeleeRelicRecipe recipe)
    {
        ByType[recipe.RelicType] = recipe;
        ByEntry[SeleeSim.EntryOf(recipe.RelicType)] = recipe;
    }
}

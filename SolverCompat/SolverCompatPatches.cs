using System.Collections;
using System.Reflection;
using System.Text;
using CombatSolver;
using CombatSolver.HotKernel;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;

namespace Selee.SeleeCode.SolverCompat;

/// <summary>
/// Installs the Harmony patches that splice Selee's combat semantics into CombatSolver's
/// HotKernel simulation. Every patch is a no-op for non-Selee content so vanilla behaviour
/// stays bit-for-bit identical when the Selee mod's content is not involved.
///
/// Patch sites (all on non-nested classes — the private nested BuilderContext members are
/// deliberately avoided because Harmony's DMD cannot wrap methods declared on private nested
/// types):
///  1. VanillaRootGate.ValidateVanillaOnly        — prefix: Selee-aware allowlist gate.
///  2. HotRootBuilder.BuildFromLive               — postfix: repair rules for Selee content.
///  3. HotCombatEngine.ExecuteCardEffects          — prefix: run Selee card effect recipes.
///  4. HotCombatEngine.DispatchSinglePowerHook     — prefix: run Selee power hook recipes.
///  5. HotRelics.DispatchRelicHook                 — prefix: run Selee relic hook recipes.
///  6. HotCombatEngine.GetEffectiveCardTargetType  — prefix: dynamic target types.
///  7. HotCombatEngine.ResolveMovedCardInPlay      — prefix captures the played card's identity
///                                                   (the pile layout shifts inside the method),
///                                                   postfix: result-pile adjustments.
///  8. HotKeywords.ToMask                          — prefix: custom keyword → None.
///  9. HotImportSupport.FormatLiveChoiceCardKey    — postfix: drop custom keyword tokens.
/// 10. HotImportSupport.IsSemanticVar              — prefix: runtime-mutable power vars stay
///                                                   presentation-level (carried by HotPower.Aux*).
/// 11. HotCombatEngine.UpgradeCard                  — postfix: Selee OnUpgrade keyword deltas
///                                                   (LuoYing → Retain) on mid-combat upgrades.
/// </summary>
/// <remarks>
/// 12. <c>HotCombatEngine.TriggerAfterEnergyResetPowers</c> postfix — Selee powers whose live hook is
///     <c>AbstractModel.AfterEnergyReset</c> (白花领域 / 初醒新芽) are dispatched here, i.e. after the
///     energy reset but before <c>BeforeHandDraw</c>.
///
/// 13. <c>HotCombatEngine.CheckWinCondition</c> prefix/postfix — Selee powers whose live hook is
///     <c>AbstractModel.AfterCombatEnd</c> (凋零，只为盛开) heal at the victory transition. The engine
///     never dispatches that hook to powers, so without this the post-combat heal is invisible to the
///     route score.
///
/// 14 (适配记录 §3.2 的补丁 14). <c>HotCombatEngine.GetInitialCardFlags</c> postfix — the engine's
///     initial <c>HotCardFlags</c> only knows the vanilla X-cost cards (<c>HotCustomCardId</c> table), so
///     a Selee X-cost card created inside the simulation (ChoicesParadox option, generated/transformed
///     cards) lost <c>CostsX</c> while the live card had it → state-key mismatch at the <c>costsX</c>
///     slot → <c>TURN_SETUP_STATE_MISMATCH</c> + full re-search (and a 0-cost, X = 0 plan).
///
/// CombatSolver 1.1.0 removed the Rust combat kernel, so the old
/// <c>InCombatRustKernelEligibility.AssessHostEligibility</c> patch no longer exists: every combat
/// the solver simulates already runs in the C# HotKernel.
/// </remarks>
internal static class SolverCompatPatches
{
    private static bool _applied;

    public static void Apply(Harmony harmony)
    {
        if (_applied)
            return;
        _applied = true;

        MethodInfo gate = AccessTools.Method(typeof(VanillaRootGate), nameof(VanillaRootGate.ValidateVanillaOnly))!;
        harmony.Patch(gate, prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(GatePrefix)));

        // 1b. VanillaRootGate.CheckModelType — CombatSolver 1.1.1 (commit 65d234d2) extracted the
        //     per-model check into this helper and calls it directly from
        //     HotRootBuilder.PreRegisterPoolsAndTokens (eligible card pools) as well as from
        //     ValidateVanillaOnly. Patching only ValidateVanillaOnly left those direct calls
        //     unguarded, so any Selee card in an unlocked card pool aborted BuildFromLive with
        //     "Unsupported gameplay card_pool extension ... from mod Selee" before the search
        //     could even start. Optional via reflection so older 1.1.0 builds still work.
        MethodInfo? checkModelType = typeof(VanillaRootGate).GetMethod(
            "CheckModelType",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
            binder: null,
            new[] { typeof(Type), typeof(string) },
            modifiers: null);
        if (checkModelType != null)
            harmony.Patch(checkModelType, prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(CheckModelTypePrefix)));
        else
            MainFile.Logger.Info("[Selee/SolverCompat] CombatSolver has no VanillaRootGate.CheckModelType (pre-1.1.1); pool gate patch skipped.");

        MethodInfo build = AccessTools.Method(typeof(HotRootBuilder), nameof(HotRootBuilder.BuildFromLive))!;
        harmony.Patch(build, postfix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(BuildFromLivePostfix)));

        MethodInfo cardEffects = AccessTools.Method(typeof(HotCombatEngine), nameof(HotCombatEngine.ExecuteCardEffects))!;
        harmony.Patch(cardEffects, prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(CardEffectsPrefix)));

        MethodInfo powerHook = AccessTools.Method(typeof(HotCombatEngine), nameof(HotCombatEngine.DispatchSinglePowerHook))!;
        harmony.Patch(powerHook, prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(PowerHookPrefix)));

        MethodInfo relicHook = AccessTools.Method(typeof(HotRelics), nameof(HotRelics.DispatchRelicHook))!;
        harmony.Patch(relicHook, prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(RelicHookPrefix)));

        MethodInfo targetType = AccessTools.Method(typeof(HotCombatEngine), nameof(HotCombatEngine.GetEffectiveCardTargetType))!;
        harmony.Patch(targetType, prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(DynamicTargetTypePrefix)));

        MethodInfo resultLocation = AccessTools.Method(typeof(HotCombatEngine), nameof(HotCombatEngine.ResolveMovedCardInPlay))!;
        harmony.Patch(
            resultLocation,
            prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(ResultLocationPrefix)),
            postfix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(ResultLocationPostfix)));

        // 9. HotKeywords.ToMask — custom (BaseLib [CustomEnum]) keywords have no hot-side
        //    semantics; vanilla throws ArgumentOutOfRangeException on them during card import.
        MethodInfo keywordToMask = AccessTools.Method(typeof(HotKeywords), nameof(HotKeywords.ToMask))!;
        harmony.Patch(keywordToMask, prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(KeywordToMaskPrefix)));

        // 10. FormatLiveChoiceCardKey — BaseLib custom keywords are raw out-of-range enum values
        //     (e.g. DieJia = -586791731) and appear verbatim in the live card state key, while the
        //     simulation side only knows the vanilla keyword mask (custom keywords map to None).
        //     Normalizing them out of the live key keeps plan/live fingerprints comparable.
        MethodInfo liveKey = AccessTools.Method(typeof(HotImportSupport), nameof(HotImportSupport.FormatLiveChoiceCardKey))!;
        harmony.Patch(liveKey, postfix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(LiveCardKeyPostfix)));

        // 11. HotImportSupport.IsSemanticVar — power vars the real mod mutates during combat must stay
        //     out of the def's semantic var table: the solver pre-registers the power def from the
        //     canonical model, so a mutated live value would never match the simulated plan's value
        //     and every turn start would re-search from scratch. Their real value travels through
        //     HotPower.Aux0/Aux1 instead (see SeleePowerRecipes.SeleePowerRuntimeVar).
        MethodInfo semanticVar = AccessTools.Method(typeof(HotImportSupport), nameof(HotImportSupport.IsSemanticVar))!;
        harmony.Patch(semanticVar, prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(SemanticVarPrefix)));

        // 12. HotCombatEngine.UpgradeCard — Selee cards that add/remove keywords in OnUpgrade()
        //     (e.g. LuoYing+ gains Retain) need the same keyword delta on the hot card. Vanilla
        //     ApplyUpgradeKeywords only knows vanilla HotCustomCardIds, so an upgraded mod card
        //     would keep its base mask: plan/live state keys diverge (deployment card_missing)
        //     and end-of-turn retain behaviour differs.
        MethodInfo? upgradeCard = typeof(HotCombatEngine).GetMethod(
            nameof(HotCombatEngine.UpgradeCard),
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
            binder: null,
            new[]
            {
                typeof(CombatHotState).MakeByRefType(),
                typeof(HotRules),
                typeof(int),
                typeof(HotColdSidecar).MakeByRefType(),
            },
            modifiers: null);
        if (upgradeCard != null)
            harmony.Patch(upgradeCard, postfix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(UpgradeCardPostfix)));
        else
            MainFile.Logger.Warn("[Selee/SolverCompat] 未找到 HotCombatEngine.UpgradeCard(ref CombatHotState, HotRules, int, ref HotColdSidecar?)，升级关键词同步未启用。");

        // 13. HotCombatEngine.TriggerAfterEnergyResetPowers — the engine only dispatches a fixed
        //     vanilla whitelist there, so Selee powers whose live hook is AfterEnergyReset
        //     (白花领域 / 初醒新芽) are run from this postfix. Timing matters: it must stay before
        //     BeforeHandDraw, otherwise 愈合 stacks gained by 仁术/盛开 in the same turn setup heal
        //     this self-damage (live: hp -Amount, 愈合 unchanged).
        MethodInfo? energyReset = typeof(HotCombatEngine).GetMethod(
            "TriggerAfterEnergyResetPowers",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
            binder: null,
            new[]
            {
                typeof(CombatHotState).MakeByRefType(),
                typeof(HotColdSidecar).MakeByRefType(),
                typeof(HotRules),
                typeof(HotExecScratch),
            },
            modifiers: null);
        if (energyReset != null)
            harmony.Patch(energyReset, postfix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(EnergyResetPostfix)));
        else
            MainFile.Logger.Warn("[Selee/SolverCompat] 未找到 HotCombatEngine.TriggerAfterEnergyResetPowers(ref CombatHotState, ref HotColdSidecar?, HotRules, HotExecScratch)，白花领域/初醒新芽 的回合开始自伤将失去精确时序。");

        // 14 (适配记录 §3.2 的补丁 13). HotCombatEngine.CheckWinCondition — the victory transition is the
        //     only point where a power's `AbstractModel.AfterCombatEnd` can be settled: the engine
        //     dispatches that hook to relics only, and the relic post-combat heal lives in the static
        //     PostCombatRelicHealProfile
        //     (see HotCombatEngine.ComputePostCombatRelicHeal). 凋零，只为盛开's heal therefore never
        //     reached the route score, so the solver only saw its cost (-6 HP, partial 愈合 shield) and
        //     never played it. Prefix records whether the combat was still running (the once-only
        //     latch), postfix heals Amount for every Selee power registered with OnCombatVictory.
        MethodInfo? checkWin = AccessTools.Method(
            typeof(HotCombatEngine),
            nameof(HotCombatEngine.CheckWinCondition),
            [typeof(CombatHotState).MakeByRefType(), typeof(HotRules)]);
        if (checkWin != null)
        {
            harmony.Patch(
                checkWin,
                prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(CheckWinConditionPrefix)),
                postfix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(CheckWinConditionPostfix)));
        }
        else
        {
            MainFile.Logger.Warn("[Selee/SolverCompat] 未找到 HotCombatEngine.CheckWinCondition(ref CombatHotState, HotRules)，凋零，只为盛开 的战斗结束回血不会计入路线评分。");
        }

        // 15 (适配记录 §3.2 的补丁 14). HotCombatEngine.GetInitialCardFlags — the engine derives the
        //     initial HotCardFlags from the vanilla HotCustomCardId tables (IsEnergyCostXCard /
        //     IsStarCostXCard). Selee cards import as HotCustomCardId.None, so a Selee X-cost card
        //     *created inside the simulation* (ChoicesParadox option, generated/transformed cards,
        //     potions) lost CostsX while the live card had it: the ContinuationStamp key differed at
        //     the costsX slot (TURN_SETUP_STATE_MISMATCH → full re-search) and the plan also treated
        //     it as a 0-cost card (X = 0 → no effect). Live-imported cards are unaffected.
        MethodInfo? initialFlags = typeof(HotCombatEngine).GetMethod(
            "GetInitialCardFlags",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
            binder: null,
            new[] { typeof(HotCardDef) },
            modifiers: null);
        if (initialFlags != null)
            harmony.Patch(initialFlags, postfix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(InitialCardFlagsPostfix)));
        else
            MainFile.Logger.Warn("[Selee/SolverCompat] 未找到 HotCombatEngine.GetInitialCardFlags(HotCardDef)，模拟内生成的希儿 X 费卡会丢掉 CostsX 标记（状态键不一致 + 按 0 费结算）。");

        // 16 (CombatSolver 1.1.1+, commit 9df8983c). SolverDisplayNames.CaptureCanonicalTitle skips
        //     every card whose assembly is not sts2.dll, so Selee cards never enter the canonical
        //     title dictionary. SolverDisplayNames.Card(...) then falls back to the raw entry id
        //     (e.g. SELEE-KAI_QI_MEN_FEI) and the overlay route shows English ids instead of the
        //     localized Chinese titles. Optional via reflection so older 1.1.0 builds still work.
        MethodInfo? captureCanonicalTitle = typeof(SolverDisplayNames).GetMethod(
            "CaptureCanonicalTitle",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
            binder: null,
            new[] { typeof(Dictionary<string, SolverDisplayNames.CardTitle>), typeof(CardModel) },
            modifiers: null);
        if (captureCanonicalTitle != null)
            harmony.Patch(captureCanonicalTitle, prefix: new HarmonyMethod(typeof(SolverCompatPatches), nameof(CaptureCanonicalTitlePrefix)));
        else
            MainFile.Logger.Info("[Selee/SolverCompat] CombatSolver has no SolverDisplayNames.CaptureCanonicalTitle; card title patch skipped.");
    }

    /// <summary>
    /// Latch for <see cref="CheckWinConditionPostfix"/>: tells whether the combat was still running
    /// before this call, i.e. whether this call is the victory transition. <c>CheckWinCondition</c>
    /// returns early (without touching the state) once <c>IsInProgress</c> is cleared, so any later
    /// evaluation of the same won state cannot heal a second time.
    /// </summary>
    private static void CheckWinConditionPrefix(ref CombatHotState s, out bool __state)
        => __state = HotCombatEngine.IsInProgress(in s);

    /// <summary>
    /// Settles Selee powers' post-combat heals (凋零，只为盛开) the moment the simulated combat is won:
    /// <c>HealCreature</c> caps at max HP, so this is exactly the monotone post-combat heal the solver
    /// already applies for Burning Blood / Black Blood — but branch-local, so a route that never played
    /// the card is not credited. Kept in-state (unlike the relic profile) because the amount only exists
    /// on the simulated branch; every consumer reads victory HP from the state/summary.
    /// </summary>
    private static void CheckWinConditionPostfix(ref CombatHotState s, HotRules rules, bool __state)
    {
        if (!__state || s.TerminalOutcome != HotCombatOutcome.Victory)
            return;
        SeleeSim.DispatchCombatVictoryPowers(ref s, rules);
    }

    /// <summary>
    /// Runs Selee <c>AfterEnergyReset</c> power hooks immediately after the engine's energy-reset
    /// phase: energy is already reset and <c>BeforeHandDraw</c> has not run yet, matching
    /// <c>CombatManager.SetupPlayerTurn</c> (AfterEnergyReset → BeforeHandDraw → draw).
    /// </summary>
    private static void EnergyResetPostfix(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch)
    {
        if (HotCombatEngine.IsOverOrEnding(in s) || scratch.NeedsChoice)
            return;
        SeleeSim.DispatchEnergyResetPowers(ref s, ref cold, rules, scratch);
    }

    /// <summary>
    /// After the solver upgrades a card, mirror the mod card's <c>OnUpgrade()</c> keyword changes.
    /// Only the first upgrade step runs OnUpgrade, so other levels are ignored.
    /// </summary>
    private static void UpgradeCardPostfix(ref CombatHotState s, HotRules rules, int cardIdx)
    {
        if ((uint)cardIdx >= (uint)s.TotalCardCount)
            return;

        ref HotCard card = ref s.Cards[cardIdx];
        if (card.UpgradeLevel != 1)
            return;

        ushort defId = card.CardDefId;
        if (defId == 0 || defId >= rules.Cards.Length)
            return;

        SeleeSim.ApplyEntryUpgradeKeywords(ref card, rules.Cards[defId].Entry);
    }

    /// <summary>
    /// Re-applies the X-cost bits (<c>CostsX</c> / <c>HasStarCostX</c>) for Selee cards the engine is
    /// about to instantiate inside the simulation. See <see cref="SeleeSim.ApplyEntryCardFlags"/>.
    /// </summary>
    private static void InitialCardFlagsPostfix(HotCardDef def, ref HotCardFlags __result)
        => SeleeSim.ApplyEntryCardFlags(def, ref __result);

    /// <summary>
    /// Adds Selee cards to the solver's canonical display-name table before the original method
    /// rejects them for coming from a non-vanilla assembly. The solver calls this both from the
    /// idle warmup and from <c>CanonicalCardNames</c> / <c>LocalizedCardTitle</c>, so every route
    /// and overlay label resolves the localized title + upgrade suffix through the normal
    /// <c>CardTitle</c> formatter.
    /// </summary>
    private static bool CaptureCanonicalTitlePrefix(
        Dictionary<string, SolverDisplayNames.CardTitle> names,
        CardModel card)
    {
        if (card.GetType().Assembly != typeof(MainFile).Assembly)
            return true; // vanilla / other mods: keep the solver's original filtering

        names.TryAdd(card.Id.Entry, new SolverDisplayNames.CardTitle(card.Title, card.MaxUpgradeLevel));
        return false;
    }

    private static readonly string[] VanillaKeywordTokens =
    [
        nameof(CardKeyword.None),
        nameof(CardKeyword.Exhaust),
        nameof(CardKeyword.Ethereal),
        nameof(CardKeyword.Innate),
        nameof(CardKeyword.Unplayable),
        nameof(CardKeyword.Retain),
        nameof(CardKeyword.Sly),
        nameof(CardKeyword.Eternal),
    ];

    /// <summary>Drops custom (non-vanilla) keyword tokens from the live card state key's keywords list.</summary>
    private static void LiveCardKeyPostfix(ref string __result)
    {
        const string marker = "|keywords=";
        int start = __result.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
            return;
        int valueStart = start + marker.Length;
        int end = __result.IndexOf('|', valueStart);
        if (end < valueStart)
            return;
        string segment = __result[valueStart..end];
        if (segment.Length == 0)
            return;

        string[] tokens = segment.Split(',');
        bool anyCustom = false;
        StringBuilder kept = new(segment.Length);
        for (int i = 0; i < tokens.Length; i++)
        {
            if (VanillaKeywordTokens.Contains(tokens[i]))
            {
                if (kept.Length > 0)
                    kept.Append(',');
                kept.Append(tokens[i]);
            }
            else
            {
                anyCustom = true;
            }
        }
        if (!anyCustom)
            return;

        __result = string.Concat(__result.AsSpan(0, valueStart), kept.ToString(), __result.AsSpan(end));
    }

    /// <summary>
    /// Vanilla keywords keep their exact mask mapping; custom keywords (DieJia / GongMing /
    /// XingHuanBaoFa / DieJiaX via BaseLib's [CustomEnum]) map to None — their semantics are
    /// implemented by the Selee recipes, keyed on card entry instead of keyword mask.
    /// </summary>
    private static bool KeywordToMaskPrefix(CardKeyword kw, ref HotCardKeywordMask __result)
    {
        switch (kw)
        {
            case CardKeyword.None:
            case CardKeyword.Exhaust:
            case CardKeyword.Ethereal:
            case CardKeyword.Innate:
            case CardKeyword.Unplayable:
            case CardKeyword.Retain:
            case CardKeyword.Sly:
            case CardKeyword.Eternal:
                return true; // known vanilla keyword: run the original switch
            default:
                __result = HotCardKeywordMask.None;
                return false; // custom keyword: swallow instead of throwing
        }
    }

    /// <summary>
    /// Declares the runtime-mutable Selee power vars (see
    /// <see cref="SeleePowerRecipes.SeleePowerRuntimeVar"/>) as presentation-level so they never
    /// enter a <c>HotPowerDef</c>'s semantic var table. The solver pre-registers the def from the
    /// canonical model, so a mutated live value would never equal the simulated plan's value and
    /// every turn start would force a full re-search. The real value is carried by
    /// <c>HotPower.Aux0/Aux1</c> and seeded from the live model by
    /// <see cref="HotRulesRepair.BridgeRuntimePowerVars"/>.
    /// </summary>
    private static bool SemanticVarPrefix(AbstractModel model, string fieldName, ref bool __result)
    {
        if (!HotRulesRepair.IsRuntimePowerVar(model, fieldName))
            return true;

        __result = false;
        return false;
    }

    // =====================================================================
    // 1. Root gate
    // =====================================================================

    /// <summary>Replaces VanillaRootGate.ValidateVanillaOnly with the Selee-aware walk.</summary>
    private static bool GatePrefix(CombatState state)
    {
        SolverCompatGate.Validate(state);
        return false; // skip original
    }

    /// <summary>
    /// Per-type variant of the Selee-aware gate used directly by
    /// <c>HotRootBuilder.PreRegisterPoolsAndTokens</c> (CombatSolver 1.1.1+): allowed model
    /// assemblies pass, foreign content mods still fall through to the original throw.
    /// </summary>
    private static bool CheckModelTypePrefix(Type type, string scope)
    {
        return !SolverCompatGate.IsAllowedModelType(type);
    }

    // =====================================================================
    // 2. Root repair after BuildFromLive
    // =====================================================================

    /// <summary>
    /// BuildFromLive postfix: unknown (Selee) defs import with empty hook masks and default
    /// search metadata; referenced-but-absent power/card defs are missing entirely. This repair
    /// step fixes all of that on the freshly built bundle before the stamp is captured and the
    /// search starts.
    /// </summary>
    private static void BuildFromLivePostfix(CombatState state, ref HotRootBundle __result)
    {
        try
        {
            // Worker-thread-safe: compute per-entry OnUpgrade keyword deltas here, on the main
            // thread, before the search starts (see SeleeSim.ApplyEntryUpgradeKeywords).
            SeleeSim.PrepareUpgradeKeywordDeltas();
            // Same reason: the per-entry X-cost table read by GetInitialCardFlags' postfix.
            SeleeSim.PrepareCardFlagEntries();
            HotRulesRepair.RepairRoot(state, ref __result);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"[Selee/SolverCompat] stage=rootRepair exception={ex}");
        }
    }

    // =====================================================================
    // 4. Card effect execution
    // =====================================================================

    /// <summary>
    /// HotCombatEngine.ExecuteCardEffects prefix: when the played card is a Selee card with a
    /// recipe, run the recipe's effect sequence instead of the (empty) vanilla bytecode.
    /// </summary>
    private static bool CardEffectsPrefix(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        int playOffsetInPlay,
        int targetEnemySlot,
        int energySpent)
    {
        int playIdx = s.PlayStart + playOffsetInPlay;
        if ((uint)playIdx >= (uint)s.TotalCardCount)
            return true;

        ushort defId = s.Cards[playIdx].CardDefId;
        if (defId == 0 || defId >= rules.Cards.Length)
            return true;

        HotCardDef def = rules.Cards[defId];
        SeleeCardRecipes.SeleeCardRecipe? recipe = SeleeCardRecipes.FindByEntry(def.Entry);
        if (recipe?.Effect == null)
            return true;

        recipe.Effect.Invoke(ref s, ref cold, rules, scratch, def, playIdx, targetEnemySlot, energySpent);
        return false; // skip vanilla bytecode/custom handler execution
    }

    // =====================================================================
    // 5. Power hook dispatch
    // =====================================================================

    /// <summary>DispatchSinglePowerHook prefix: route Selee powers to their recipe handlers.</summary>
    private static bool PowerHookPrefix(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        HotHookMask hook,
        int powerIdx,
        HotPowerDef def,
        ref HotHookArgs args)
    {
        SeleePowerRecipes.SeleePowerRecipe? recipe = SeleePowerRecipes.FindByEntry(def.Entry);
        if (recipe?.Hook == null)
            return true;

        recipe.Hook.Invoke(ref s, ref cold, rules, scratch, hook, powerIdx, def, ref args);
        return false;
    }

    // =====================================================================
    // 6. Relic hook dispatch
    // =====================================================================

    /// <summary>HotRelics.DispatchRelicHook prefix: route Selee relics to their recipe handlers.</summary>
    private static bool RelicHookPrefix(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        HotHookMask hook,
        byte activeRelicIdx,
        ref HotHookArgs args)
    {
        if (activeRelicIdx >= rules.ActiveRelics.Length)
            return true;

        ushort defId = rules.ActiveRelics[activeRelicIdx].RelicDefId;
        if (defId == 0 || defId >= rules.Relics.Length)
            return true;

        HotRelicDef def = rules.Relics[defId];
        SeleeRelicRecipes.SeleeRelicRecipe? recipe = SeleeRelicRecipes.FindByEntry(def.Entry);
        if (recipe?.Hook == null)
            return true;

        recipe.Hook.Invoke(ref s, ref cold, rules, scratch, hook, activeRelicIdx, def, ref args);
        return false;
    }

    // =====================================================================
    // 7. Dynamic card behaviour
    // =====================================================================

    /// <summary>Dynamic TargetType (XingRuDaoGe: AllEnemies while GongMing is active).</summary>
    private static bool DynamicTargetTypePrefix(
        in CombatHotState s,
        in HotCard card,
        HotCardDef def,
        HotRules rules,
        ref TargetType __result)
    {
        if (def.CardId != HotCustomCardId.None)
            return true;

        SeleeCardRecipes.SeleeCardRecipe? recipe = SeleeCardRecipes.FindByEntry(def.Entry);
        if (recipe?.DynamicTargetType == null)
            return true;

        __result = recipe.DynamicTargetType.Invoke(in s, rules);
        return false;
    }

    /// <summary>
    /// GanLinHuiXiang: while GongMing is active the played card returns to hand instead of
    /// discard. Vanilla already moved it to its result pile when this postfix runs, so the
    /// recipe decides whether to move it back.
    ///
    /// The played card is identified by the identity captured in <see cref="ResultLocationPrefix"/>:
    /// vanilla's step 4 moves the card out of the play zone and compacts
    /// [Hand|Draw|Discard|Exhaust|Play] leftwards, which also shifts <c>PlayStart</c>, so
    /// re-reading <c>PlayStart + playOffsetInPlay</c> here addresses an unrelated card
    /// (or falls out of the array entirely). That made every result-pile adjustment a silent
    /// no-op — e.g. 甘霖回响 stayed in the discard pile while the live game returned it to hand,
    /// which shifted the end-of-turn shuffle pool by one card and produced 17 STATE_DIFFs on the
    /// next SEARCH_REUSE (SLIMED_BERSERKER_NORMAL-0bdf71f1abda).
    /// </summary>
    private static void ResultLocationPrefix(
        ref CombatHotState s,
        int playOffsetInPlay,
        out ResultLocationCapture __state)
    {
        __state = default;
        int playIdx = s.PlayStart + playOffsetInPlay;
        if ((uint)playIdx >= (uint)s.TotalCardCount)
            return;

        ushort defId = s.Cards[playIdx].CardDefId;
        if (defId == 0)
            return;

        // EnsureCardUid is exactly what ResolveMovedCardInPlay itself does first, so assigning the
        // uid here cannot change the simulated state.
        __state = new ResultLocationCapture(defId, HotCombatEngine.EnsureCardUid(ref s, playIdx));
    }

    private static void ResultLocationPostfix(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        ResultLocationCapture __state)
    {
        if (__state.CardDefId == 0 || __state.CardDefId >= rules.Cards.Length)
            return;

        SeleeCardRecipes.SeleeCardRecipe? recipe = SeleeCardRecipes.FindByEntry(rules.Cards[__state.CardDefId].Entry);
        if (recipe?.AfterMoveToResultPile == null)
            return;

        // Only rewrite the location when the played card actually landed in the discard pile:
        // vanilla's result-location hooks (Corruption / Rebound / Feral / Nostalgia ...) may have
        // sent it to hand / exhaust / out of combat, and then there is nothing to adjust.
        int playedIdx = HotCombatEngine.FindCardIndexByUid(in s, HotPileKind.Discard, __state.CardUid);
        if (playedIdx < 0)
            return;

        recipe.AfterMoveToResultPile.Invoke(ref s, ref cold, rules, scratch, playedIdx);
    }

    /// <summary>Played card identity captured before the engine moves it out of the play pile.</summary>
    private readonly record struct ResultLocationCapture(ushort CardDefId, ushort CardUid);
}

/// <summary>
/// Reflection helpers over HotRules' init-only members. The def classes themselves are internal
/// (publicizer-accessible); the init-only properties are bypassed via their backing fields.
/// </summary>
internal static class HotRulesAccess
{
    private static readonly FieldInfo PowerHookMaskField = AccessTools.Field(typeof(HotPowerDef), "<HookMask>k__BackingField")!;
    private static readonly FieldInfo PowerCanHealField = AccessTools.Field(typeof(HotPowerDef), "<CanHealPlayer>k__BackingField")!;
    private static readonly FieldInfo PowerSetupWeightField = AccessTools.Field(typeof(HotPowerDef), "<SetupWeight>k__BackingField")!;

    private static readonly FieldInfo CardCanHealField = AccessTools.Field(typeof(HotCardDef), "<CanHealPlayer>k__BackingField")!;
    private static readonly FieldInfo CardSetupWeightField = AccessTools.Field(typeof(HotCardDef), "<SetupWeight>k__BackingField")!;

    private static readonly FieldInfo RelicHookMaskField = AccessTools.Field(typeof(HotRelicDef), "<HookMask>k__BackingField")!;

    private static readonly FieldInfo PowersArrayField = AccessTools.Field(typeof(HotRules), "<Powers>k__BackingField")!;
    private static readonly FieldInfo CardsArrayField = AccessTools.Field(typeof(HotRules), "<Cards>k__BackingField")!;
    private static readonly FieldInfo RelicHooksByBitField = AccessTools.Field(typeof(HotRules), "<RelicHooksByBit>k__BackingField")!;
    private static readonly FieldInfo StaticRelicHookMaskField = AccessTools.Field(typeof(HotRules), "<StaticRelicHookMask>k__BackingField")!;

    public static void SetPowerDefMetadata(HotPowerDef def, HotHookMask hookMask, bool canHealPlayer, short setupWeight)
    {
        PowerHookMaskField.SetValue(def, hookMask);
        PowerCanHealField.SetValue(def, canHealPlayer);
        PowerSetupWeightField.SetValue(def, setupWeight);
    }

    public static void SetCardDefMetadata(HotCardDef def, bool canHealPlayer, short setupWeight)
    {
        CardCanHealField.SetValue(def, canHealPlayer);
        CardSetupWeightField.SetValue(def, setupWeight);
    }

    public static void SetRelicDefHookMask(HotRelicDef def, HotHookMask hookMask)
        => RelicHookMaskField.SetValue(def, hookMask);

    public static HotPowerDef[] GetPowersArray(HotRules rules)
        => (HotPowerDef[])PowersArrayField.GetValue(rules)!;

    public static void SetPowersArray(HotRules rules, HotPowerDef[] powers)
        => PowersArrayField.SetValue(rules, powers);

    public static HotCardDef[] GetCardsArray(HotRules rules)
        => (HotCardDef[])CardsArrayField.GetValue(rules)!;

    public static void SetCardsArray(HotRules rules, HotCardDef[] cards)
        => CardsArrayField.SetValue(rules, cards);

    public static void SetRelicHookBuckets(HotRules rules, byte[][] buckets, ulong staticMask)
    {
        RelicHooksByBitField.SetValue(rules, buckets);
        StaticRelicHookMaskField.SetValue(rules, staticMask);
    }

    public static Dictionary<string, ushort>? AsMutablePowerDict(HotRules rules)
        => rules.PowerDefIdByEntry as Dictionary<string, ushort>;

    public static Dictionary<string, ushort>? AsMutableCardDict(HotRules rules)
        => rules.CardDefIdByEntry as Dictionary<string, ushort>;
}

/// <summary>
/// One repair pass over a freshly built HotRootBundle: applies Selee recipes to def metadata,
/// pre-registers referenced-but-absent power/card defs, rebuilds the relic hook buckets and the
/// root active-hook mask. Runs on the main thread inside the BuildFromLive postfix.
/// </summary>
internal static class HotRulesRepair
{
    public static void RepairRoot(CombatState state, ref HotRootBundle bundle)
    {
        HotRules rules = bundle.Rules;

        bool relicFixed = FixExistingDefs(rules);
        PreRegisterReferencedPowers(rules);
        PreRegisterReferencedCards(rules);
        if (relicFixed)
            RebuildRelicHookBuckets(rules);

        BridgeRuntimePowerVars(state, ref bundle);
        RefreshActiveHookMask(ref bundle);
    }

    /// <summary>
    /// Copies the live value of every registered runtime-mutable power var
    /// (<see cref="SeleePowerRecipes.SeleePowerRuntimeVar"/>) into its hot Aux slot.
    /// Root import only carries <c>Amount</c> and the semantic var table, and these vars are
    /// deliberately excluded from the latter, so without this bridge a fresh root (any turn that
    /// had to re-search) would simulate the power as if the counter were still at its initial value.
    /// </summary>
    private static void BridgeRuntimePowerVars(CombatState state, ref HotRootBundle bundle)
    {
        if (SeleePowerRecipes.RuntimeVarBridges.Count == 0)
            return;

        Player? player = state.Players.Count == 1 ? state.Players[0] : null;
        if (player?.Creature == null)
            return;

        HotRules rules = bundle.Rules;
        CombatHotState hot = bundle.RootState;
        bool changed = false;

        foreach (SeleePowerRecipes.SeleePowerRuntimeVar bridge in SeleePowerRecipes.RuntimeVarBridges)
        {
            if (bridge.AuxSlot < 0)
                continue; // value is a pure function of Amount; nothing to seed

            List<int> liveValues = CollectLivePowerVars(player.Creature, bridge);
            if (liveValues.Count == 0)
                continue;

            string entry = SeleeSim.EntryOf(bridge.PowerType);
            List<int> hotIndices = [];
            for (int i = 0; i < hot.PowerCount; i++)
            {
                ushort defId = hot.Powers[i].PowerDefId;
                if (defId == 0 || defId >= rules.Powers.Length)
                    continue;
                if (hot.Powers[i].OwnerSlot != 0
                    || !string.Equals(rules.Powers[defId].Entry, entry, StringComparison.Ordinal))
                    continue;
                hotIndices.Add(i);
            }

            // Instanced powers keep one entry per live instance. HotRootBuilder imports
            // creature.Powers in order (skipping Amount == 0), so ordinal pairing is exact.
            int count = Math.Min(liveValues.Count, hotIndices.Count);
            for (int k = 0; k < count; k++)
            {
                int index = hotIndices[k];
                if (bridge.AuxSlot == 0)
                    hot.Powers[index].Aux0 = liveValues[k];
                else
                    hot.Powers[index].Aux1 = liveValues[k];
                changed = true;
            }
        }

        if (changed)
            bundle = bundle with { RootState = hot };
    }

    /// <summary>
    /// Live values of a bridged power var, in <c>creature.Powers</c> order (the same order, and the
    /// same <c>Amount == 0</c> skip, that HotRootBuilder applies when importing powers).
    /// </summary>
    private static List<int> CollectLivePowerVars(Creature creature, SeleePowerRecipes.SeleePowerRuntimeVar bridge)
    {
        List<int> values = [];
        foreach (PowerModel power in creature.Powers)
        {
            if (power.Amount == 0)
                continue;
            if (!bridge.PowerType.IsInstanceOfType(power))
                continue;
            if (power.DynamicVars.TryGetValue(bridge.VarName, out DynamicVar? live))
                values.Add(live.IntValue);
        }
        return values;
    }

    /// <summary>Sets hook masks / search metadata on existing Selee defs; true when a relic mask changed.</summary>
    private static bool FixExistingDefs(HotRules rules)
    {
        bool anyRelic = false;

        foreach (HotPowerDef def in rules.Powers)
        {
            if (def.DefId == 0)
                continue;
            SeleePowerRecipes.SeleePowerRecipe? recipe = SeleePowerRecipes.FindByEntry(def.Entry);
            if (recipe != null)
                HotRulesAccess.SetPowerDefMetadata(def, recipe.HookMask, recipe.CanHealPlayer, recipe.SetupWeight);
        }

        foreach (HotCardDef def in rules.Cards)
        {
            if (def.DefId == 0)
                continue;
            SeleeCardRecipes.SeleeCardRecipe? recipe = SeleeCardRecipes.FindByEntry(def.Entry);
            if (recipe != null)
                HotRulesAccess.SetCardDefMetadata(def, recipe.CanHealPlayer, recipe.SetupWeight);
        }

        foreach (HotRelicDef def in rules.Relics)
        {
            if (def.DefId == 0)
                continue;
            SeleeRelicRecipes.SeleeRelicRecipe? recipe = SeleeRelicRecipes.FindByEntry(def.Entry);
            if (recipe == null)
                continue;
            HotRulesAccess.SetRelicDefHookMask(def, recipe.HookMask);
            anyRelic = true;
        }

        return anyRelic;
    }

    /// <summary>
    /// Registers defs for Selee powers referenced by card recipes but absent from the root so
    /// their application is simulated correctly from the very first play (self-corrects via
    /// recapture otherwise, but early registration keeps the first-turn valuation honest).
    /// </summary>
    private static void PreRegisterReferencedPowers(HotRules rules)
    {
        Dictionary<string, ushort>? byEntry = HotRulesAccess.AsMutablePowerDict(rules);
        if (byEntry == null)
            return;

        HotPowerDef[] powers = HotRulesAccess.GetPowersArray(rules);
        List<HotPowerDef>? extra = null;

        foreach (Type powerType in SeleeCardRecipes.ReferencedPowerTypes())
        {
            string entry = SeleeSim.EntryOf(powerType);
            if (byEntry.ContainsKey(entry))
                continue;

            PowerModel? canonical = TryGetCanonical<PowerModel>(powerType);
            if (canonical == null)
                continue;

            SeleePowerRecipes.SeleePowerRecipe? recipe = SeleePowerRecipes.Find(powerType);
            ExtractVars(canonical, out string[] names, out decimal[] values);

            ushort defId = (ushort)(powers.Length + (extra?.Count ?? 0));
            HotPowerDef def = new()
            {
                DefId = defId,
                PowerId = HotPowerId.None,
                Domain = HotPowerDomain.Core,
                Entry = entry,
                Type = canonical.Type,
                StackType = canonical.StackType,
                HookMask = recipe?.HookMask ?? HotHookMask.None,
                CanHealPlayer = recipe?.CanHealPlayer ?? false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = recipe?.SetupWeight ?? 0,
                OrderedVarNames = names,
                DefaultVarValues = values,
                OrderedVarStrings = null,
                SpecialKind = HotPowerSpecialKind.None,
                InstanceType = canonical.InstanceType,
            };

            (extra ??= []).Add(def);
            byEntry[entry] = defId;
        }

        if (extra != null)
        {
            HotPowerDef[] merged = new HotPowerDef[powers.Length + extra.Count];
            Array.Copy(powers, merged, powers.Length);
            for (int i = 0; i < extra.Count; i++)
                merged[powers.Length + i] = extra[i];
            HotRulesAccess.SetPowersArray(rules, merged);
            MainFile.Logger.Info(
                $"[Selee/SolverCompat] 预注册能力定义: {string.Join(", ", extra.Select(d => $"{d.Entry}={d.DefId}"))} (共 {extra.Count} 个)");
        }
    }

    /// <summary>Registers defs for Selee cards that can be generated in combat (LuoYing tokens).</summary>
    private static void PreRegisterReferencedCards(HotRules rules)
    {
        Dictionary<string, ushort>? byEntry = HotRulesAccess.AsMutableCardDict(rules);
        if (byEntry == null)
            return;

        HotCardDef[] cards = HotRulesAccess.GetCardsArray(rules);
        List<HotCardDef>? extra = null;

        foreach (Type cardType in SeleeCardRecipes.ReferencedCardTypes())
        {
            string entry = SeleeSim.EntryOf(cardType);
            if (byEntry.ContainsKey(entry))
                continue;

            CardModel? canonical = TryGetCanonical<CardModel>(cardType);
            if (canonical == null)
                continue;

            SeleeCardRecipes.SeleeCardRecipe? recipe = SeleeCardRecipes.Find(cardType);
            ExtractVars(canonical, out string[] names, out decimal[] values);

            short baseDamage = 0, baseBlock = 0, baseMagic = 0;
            byte hits = 1;
            ExtractCardScalars(names, values, ref baseDamage, ref baseBlock, ref baseMagic, ref hits);

            ushort defId = (ushort)(cards.Length + (extra?.Count ?? 0));
            HotCardDef def = new()
            {
                DefId = defId,
                CanonicalDefId = defId,
                CardId = HotCustomCardId.None,
                CustomCardId = HotCustomCardId.None,
                Domain = HotCardDomain.Token,
                CalcVar = HotCalcVarKind.None,
                Entry = entry,
                Type = canonical.Type,
                Rarity = canonical.Rarity,
                Target = canonical.TargetType,
                BaseCost = (sbyte)Math.Clamp(canonical.EnergyCost.CostsX ? 0 : canonical.EnergyCost.Canonical, sbyte.MinValue, sbyte.MaxValue),
                UpgradedCost = (sbyte)Math.Clamp(canonical.EnergyCost.CostsX ? 0 : canonical.EnergyCost.Canonical, sbyte.MinValue, sbyte.MaxValue),
                BaseStarCost = -1,
                BaseKeywords = (byte)HotKeywords.FromEnumerable(canonical.GetKeywordsWithSources(MegaCrit.Sts2.Core.Entities.Cards.KeywordSources.Local)),
                BaseDamage = baseDamage,
                UpgradedDamage = baseDamage,
                BaseBlock = baseBlock,
                UpgradedBlock = baseBlock,
                BaseMagic = baseMagic,
                UpgradedMagic = baseMagic,
                BaseHits = hits,
                UpgradedHits = hits,
                HookMask = HotHookMask.None,
                CanHealPlayer = recipe?.CanHealPlayer ?? false,
                CanGenerateUnknown = false,
                SetupWeight = recipe?.SetupWeight ?? 14,
                OpStart = 0,
                OpCount = 0,
                CalcVarKind = 0,
                CustomHandlerId = 0,
                OrderedVarNames = names,
                BaseVarValues = values,
                UpgradedVarValues = values,
                OrderedVarStrings = null,
                Var0Index = 0xFF,
                Var1Index = 0xFF,
                IsAllowedInBlitz = canonical.IsAllowedInBlitz,
                GainsBlock = canonical.GainsBlock,
                CanBeGeneratedInCombat = canonical.CanBeGeneratedInCombat,
                MaxUpgradeLevel = Math.Max(1, canonical.MaxUpgradeLevel),
                PrivateKind = HotCardPrivateKind.None,
                IsStrikeTag = canonical.Tags.Contains(MegaCrit.Sts2.Core.Entities.Cards.CardTag.Strike),
                IsDefendTag = canonical.Tags.Contains(MegaCrit.Sts2.Core.Entities.Cards.CardTag.Defend),
                IsShootTag = false,
                IsOstyAttackTag = false,
                IsShivTag = false,
                IsMinionTag = false,
                MelodyTagMask = 0,
                IsVisualColorless = false,
                RootDupeSourceKey = null,
            };

            (extra ??= []).Add(def);
            byEntry[entry] = defId;
        }

        if (extra != null)
        {
            HotCardDef[] merged = new HotCardDef[cards.Length + extra.Count];
            Array.Copy(cards, merged, cards.Length);
            for (int i = 0; i < extra.Count; i++)
                merged[cards.Length + i] = extra[i];
            HotRulesAccess.SetCardsArray(rules, merged);
        }
    }

    /// <summary>Mirrors HotRootBuilder.BuildRelicHooksByBit over the repaired relic masks.</summary>
    private static void RebuildRelicHookBuckets(HotRules rules)
    {
        List<byte>[] buckets = new List<byte>[64];
        ulong staticMask = 0;

        HotActiveRelic[] activeRelics = rules.ActiveRelics;
        for (int i = 0; i < activeRelics.Length; i++)
        {
            ushort defId = activeRelics[i].RelicDefId;
            if (defId == 0 || defId >= rules.Relics.Length)
                continue;
            ulong mask = (ulong)rules.Relics[defId].HookMask;
            staticMask |= mask;
            while (mask != 0)
            {
                int bit = System.Numerics.BitOperations.TrailingZeroCount(mask);
                (buckets[bit] ??= []).Add((byte)i);
                mask &= mask - 1;
            }
        }

        byte[][] table = new byte[64][];
        for (int b = 0; b < 64; b++)
            table[b] = buckets[b]?.ToArray() ?? [];

        HotRulesAccess.SetRelicHookBuckets(rules, table, staticMask);
    }

    /// <summary>Recomputes the root ActiveHookMask (mirror of FinalizeRules) over the repaired defs.</summary>
    private static void RefreshActiveHookMask(ref HotRootBundle bundle)
    {
        HotRules rules = bundle.Rules;
        CombatHotState hot = bundle.RootState;

        ulong mask = rules.StaticRelicHookMask;
        for (int i = 0; i < hot.PowerCount; i++)
        {
            ushort defId = hot.Powers[i].PowerDefId;
            if (defId < rules.Powers.Length)
                mask |= (ulong)rules.Powers[defId].HookMask;
        }
        for (int i = 0; i < hot.TotalCardCount; i++)
        {
            ushort defId = hot.Cards[i].CardDefId;
            if (defId < rules.Cards.Length)
                mask |= (ulong)rules.Cards[defId].HookMask;
        }

        if (hot.ActiveHookMask != mask)
        {
            hot.ActiveHookMask = mask;
            bundle = bundle with { RootState = hot };
        }
    }

    private static T? TryGetCanonical<T>(Type type) where T : AbstractModel
    {
        try
        {
            return ModelDb.GetByIdOrNull<T>(ModelDb.GetId(type));
        }
        catch
        {
            return null;
        }
    }

    private static void ExtractVars(AbstractModel model, out string[] names, out decimal[] values)
    {
        // Mirrors HotImportSupport.IsSemanticVar: calculated vars and string vars are
        // presentation-level and excluded from the def's semantic var table. Runtime-mutable power
        // vars registered in SeleePowerRecipes.SeleePowerRuntimeVar are excluded the same way (the
        // solver-side prefix does this for live roots; this mirror must match it or the
        // pre-registered def would carry a var the live import does not).
        DynamicVarSet? vars = model switch
        {
            CardModel c => c.DynamicVars,
            PowerModel p => p.DynamicVars,
            _ => null,
        };
        if (vars == null || vars.Count == 0)
        {
            names = [];
            values = [];
            return;
        }

        List<(string Key, decimal Value)> list = new(vars.Count);
        foreach (KeyValuePair<string, DynamicVar> kv in vars)
        {
            if (kv.Value is CalculatedVar or StringVar)
                continue;
            if (IsRuntimePowerVar(model, kv.Key))
                continue;
            list.Add((kv.Key, kv.Value.BaseValue));
        }
        list.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
        names = new string[list.Count];
        values = new decimal[list.Count];
        for (int i = 0; i < list.Count; i++)
        {
            names[i] = list[i].Key;
            values[i] = list[i].Value;
        }
    }

    /// <summary>True when (model, varName) is a registered runtime-mutable power var (see 4.6 文档).</summary>
    public static bool IsRuntimePowerVar(AbstractModel model, string varName)
    {
        foreach (SeleePowerRecipes.SeleePowerRuntimeVar bridge in SeleePowerRecipes.RuntimeVarBridges)
        {
            if (string.Equals(varName, bridge.VarName, StringComparison.Ordinal)
                && bridge.PowerType.IsInstanceOfType(model))
                return true;
        }
        return false;
    }

    private static void ExtractCardScalars(string[] names, decimal[] values, ref short damage, ref short block, ref short magic, ref byte hits)
    {
        bool magicFound = false;
        for (int i = 0; i < names.Length; i++)
        {
            switch (names[i])
            {
                case "Damage":
                case "OstyDamage":
                    damage = (short)Math.Clamp(values[i], short.MinValue, short.MaxValue);
                    break;
                case "Block":
                    block = (short)Math.Clamp(values[i], short.MinValue, short.MaxValue);
                    break;
                case "HitCount":
                case "Repeat":
                    hits = (byte)Math.Clamp((int)values[i], 1, byte.MaxValue);
                    break;
                default:
                    if (!magicFound)
                    {
                        magic = (short)Math.Clamp(values[i], short.MinValue, short.MaxValue);
                        magicFound = true;
                    }
                    break;
            }
        }
    }
}

/// <summary>Tiny string helper wrapper (game StringHelper is public and used directly elsewhere).</summary>
internal static class StringHelper2
{
    public static string Slugify(string text) => MegaCrit.Sts2.Core.Helpers.StringHelper.Slugify(text);
}

using CombatSolver.HotKernel;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace Selee.SeleeCode.SolverCompat;

// ============================================================================
// Delegate shapes used by the recipe registries.
// ============================================================================

/// <summary>Runs instead of vanilla bytecode for a Selee card's OnPlay sequence.</summary>
internal delegate void SeleeCardEffect(
    ref CombatHotState s,
    ref HotColdSidecar? cold,
    HotRules rules,
    HotExecScratch scratch,
    HotCardDef def,
    int playIdx,
    int targetEnemySlot,
    int energySpent);

// NOTE: the two hook delegates below are generic on purpose.
//
// HotHookArgs is a `ref struct` declared in CombatSolver.dll. A delegate type resolves the types
// in its Invoke signature *while the delegate type itself is being loaded* (the runtime has to
// validate the ref-struct usage), unlike ordinary methods whose signatures are resolved lazily.
// Selee.dll is loaded even when CombatSolver is not installed or is disabled in-game, and the
// game's mod loader calls Assembly.GetTypes() on it — an eagerly resolved HotHookArgs would throw
// ReflectionTypeLoadException there and the whole mod would fail to load.
//
// Making the delegate generic defers the instantiation to the point where a recipe is registered
// (which only happens after the compat layer confirmed that the solver is loaded), so the type
// metadata of Selee.dll stays loadable without CombatSolver.dll. Constructed generic delegates
// used as field types are resolved lazily, unlike direct delegate types.
//
// Consequence for future edits: do NOT put CombatSolver ref-struct types (HotHookArgs and any
// other `allows ref struct` type) directly into a delegate declaration.

/// <summary>Runs instead of the vanilla power hook switch for a Selee power.</summary>
internal delegate void SeleePowerHook<TArgs>(
    ref CombatHotState s,
    ref HotColdSidecar? cold,
    HotRules rules,
    HotExecScratch scratch,
    HotHookMask hook,
    int powerIdx,
    HotPowerDef def,
    ref TArgs args)
    where TArgs : allows ref struct;

/// <summary>Runs instead of the vanilla relic hook switch for a Selee relic.</summary>
internal delegate void SeleeRelicHook<TArgs>(
    ref CombatHotState s,
    ref HotColdSidecar? cold,
    HotRules rules,
    HotExecScratch scratch,
    HotHookMask hook,
    byte activeRelicIdx,
    HotRelicDef def,
    ref TArgs args)
    where TArgs : allows ref struct;

/// <summary>Dynamic TargetType resolution (e.g. XingRuDaoGe while GongMing).</summary>
internal delegate TargetType SeleeTargetTypeResolver(in CombatHotState s, HotRules rules);

/// <summary>
/// Called after the played card reached its result pile (e.g. GanLinHuiXiang).
/// <c>resultIdx</c> is the played card's current index inside the discard pile — the engine has
/// already moved it there and the pile layout shifted, so the old play-zone offset is useless.
/// The callback only runs when the card really landed in the discard pile.
/// </summary>
internal delegate void SeleeResultPileAdjuster(
    ref CombatHotState s,
    ref HotColdSidecar? cold,
    HotRules rules,
    HotExecScratch scratch,
    int resultIdx);

/// <summary>
/// Combat-victory settlement for Selee powers whose live hook is <c>AbstractModel.AfterCombatEnd</c>
/// (凋零，只为盛开). Runs exactly once at the victory transition, see
/// <see cref="SeleeSim.DispatchCombatVictoryPowers"/> and <c>SolverCompatPatches.CheckWinConditionPostfix</c>.
/// </summary>
internal delegate void SeleeCombatVictoryPower(
    ref CombatHotState s,
    HotRules rules,
    int powerIdx);

// ============================================================================
// Shared simulation helpers for Selee's keyword mechanics (叠加 / 共鸣 / 星环).
// ============================================================================

/// <summary>
/// Hot-state side of Selee's combat rules. Mirrors SeleeHook.cs + the keyword interactions of
/// the real mod inside CombatSolver's pure-value CombatHotState.
/// </summary>
internal static class SeleeSim
{
    // Slot layout: 0 = player, 1 = Osty pet, 2 = Wuppy pet, 3+ = enemies.

    /// <summary>Def id of a Selee (or vanilla) power entry in the current root, 0 when absent.</summary>
    public static ushort PowerDefId(HotRules rules, Type powerType)
    {
        if (rules.PowerDefIdByEntry.TryGetValue(EntryOf(powerType), out ushort id))
            return id;
        return 0;
    }

    public static ushort VanillaPowerDefId(HotRules rules, CombatSolver.HotKernel.HotPowerId powerId)
        => rules.GetPowerDefId(powerId);

    /// <summary>
    /// Entry string of a model type as BaseLib registers it: the root-namespace prefix
    /// ("SELEE-") + Slugify(type.Name) — see BaseLib's PrefixIdPatch (ModelDb.GetEntry postfix).
    /// All Selee models are ICustomModel, so the prefix always applies.
    /// </summary>
    public static string EntryOf(Type type)
    {
        string ns = type.Namespace ?? string.Empty;
        int dot = ns.IndexOf('.');
        string prefix = (dot < 0 ? ns : ns[..dot]).ToUpperInvariant() + "-";
        return prefix + StringHelper.Slugify(type.Name);
    }

    /// <summary>Amount of a power (stacks) on a creature; 0 when the power is absent.</summary>
    public static int PowerAmount(in CombatHotState s, HotRules rules, byte ownerSlot, Type powerType)
    {
        ushort defId = PowerDefId(rules, powerType);
        return defId != 0 ? HotCombatEngine.GetPowerAmount(in s, ownerSlot, defId) : 0;
    }

    public static bool HasPower(in CombatHotState s, HotRules rules, byte ownerSlot, Type powerType)
        => PowerAmount(in s, rules, ownerSlot, powerType) > 0;

    public static int DieJiaStacks(in CombatHotState s, HotRules rules)
        => PowerAmount(in s, rules, 0, typeof(Selee.SeleeCode.Powers.LiangZiDieJiaPower));

    public static int DongNengStacks(in CombatHotState s, HotRules rules)
        => PowerAmount(in s, rules, 0, typeof(Selee.SeleeCode.Powers.JianBingDongNengPower));

    /// <summary>GongMing is active while 简并动能 (JianBingDongNeng) stacks are above zero.</summary>
    public static bool GongMingActive(in CombatHotState s, HotRules rules)
        => DongNengStacks(in s, rules) > 0;

    /// <summary>XingHuanBaoFa burst is active while the power is present.</summary>
    public static bool BaoFaActive(in CombatHotState s, HotRules rules)
        => PowerAmount(in s, rules, 0, typeof(Selee.SeleeCode.Powers.XingHuanBaoFaPower)) > 0;

    // ========================================================================
    // Power application / modification
    // ========================================================================

    /// <summary>
    /// Applier slot credited for a power application. Live semantics: <c>PowerCmd.Apply</c> records
    /// the <b>giver</b>, and every Selee card/power applies with <c>base.Owner.Creature</c> (the
    /// acting player, slot 0) even when the target is an enemy. Passing the target slot instead
    /// breaks every hook that reads the giver — most visibly vanilla 不安之灯 (UnsettlingLamp),
    /// which doubles a card-applied enemy debuff only when <c>applier == player</c> and otherwise
    /// leaves <c>_isFinishedTriggering = false</c> (see the 2026-12 TEST_SUBJECT_BOSS report:
    /// 量子探索 2 vs 4 + relicCounters 0 vs 1).
    /// </summary>
    private static byte ResolveApplierSlot(byte ownerSlot, int applierSlot)
        => applierSlot >= 0 ? (byte)applierSlot : ownerSlot < 3 ? ownerSlot : (byte)0;

    /// <summary>
    /// Apply a Selee power by type. Returns the applied delta (vanilla stacking semantics).
    /// Logs a warning when the power def is absent from the root (registration failure).
    /// </summary>
    public static int ApplySeleePower(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        byte ownerSlot,
        Type powerType,
        int amount,
        bool isCardSource = true,
        int applierSlot = -1)
    {
        ushort defId = PowerDefId(rules, powerType);
        if (defId == 0 || amount == 0)
        {
            if (amount != 0)
                MainFile.Logger.Warn(
                    $"[Selee/SolverCompat] ApplySeleePower 失败: {powerType.Name} 不在当前根的 PowerDefIdByEntry 中 " +
                    $"(预注册缺失?) amount={amount} owner={ownerSlot}");
            return 0;
        }
        byte applier = ResolveApplierSlot(ownerSlot, applierSlot);
        int applied = HotCombatEngine.ApplyPower(ref s, ref cold, rules, scratch, ownerSlot, applier, defId, amount, isCardSource);
        if (MegaCrit.Sts2.Core.Nodes.NGame.IsMainThread())
            MainFile.Logger.Info(
                $"[Selee/SolverCompat] ApplySeleePower {powerType.Name} def={defId} amount={amount} owner={ownerSlot} applier={applier} -> applied={applied} powerCount={s.PowerCount}");
        return applied;
    }

    /// <summary>Apply a vanilla power (Weak / Vulnerable / Vigor / Strength / EnergyNextTurn ...).</summary>
    public static int ApplyVanillaPower(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        byte ownerSlot,
        CombatSolver.HotKernel.HotPowerId powerId,
        int amount,
        bool isCardSource = true,
        int applierSlot = -1)
    {
        ushort defId = rules.GetPowerDefId(powerId);
        if (defId == 0 || amount == 0)
            return 0;
        return HotCombatEngine.ApplyPower(ref s, ref cold, rules, scratch, ownerSlot, ResolveApplierSlot(ownerSlot, applierSlot), defId, amount, isCardSource);
    }

    public static void ApplyVanillaPowerToAllEnemies(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        CombatSolver.HotKernel.HotPowerId powerId,
        int amount,
        bool isCardSource = true)
    {
        if (amount == 0)
            return;
        HotCombatEngine.ApplyPowerToAllLivingEnemies(ref s, ref cold, rules, scratch, powerId, amount, isCardSource);
    }

    /// <summary>Change a power's stacks by delta (stacking/removal semantics like PowerCmd.ModifyAmount).</summary>
    public static int ModifyPowerAmount(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        byte ownerSlot,
        Type powerType,
        int delta)
    {
        if (delta == 0)
            return 0;
        return ApplySeleePower(ref s, ref cold, rules, scratch, ownerSlot, powerType, delta, isCardSource: false);
    }

    /// <summary>Remove all stacks of a power from a creature.</summary>
    public static void RemovePower(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        byte ownerSlot,
        Type powerType)
    {
        ushort defId = PowerDefId(rules, powerType);
        if (defId == 0)
            return;
        if (HotCombatEngine.FindPowerIndex(in s, ownerSlot, defId) < 0)
            return;
        HotCombatEngine.SetPowerAmount(ref s, rules, ownerSlot, defId, 0);
    }

    // ========================================================================
    // ISeleeHook events: 叠加触发 (DieJia) and 共鸣触发 (GongMing)
    // ========================================================================

    /// <summary>
    /// SeleeHook.AfterDieJiaTrigger: notify every listener (powers and cards implementing
    /// ISeleeHook) in hook-listener order, then remove one LiangZiDieJia stack from the player.
    /// </summary>
    public static void DieJiaTrigger(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        int triggerCardIdx)
    {
        if (HotCombatEngine.IsOverOrEnding(in s) || scratch.NeedsChoice)
            return;

        bool fromAttack = triggerCardIdx >= 0 && triggerCardIdx < s.TotalCardCount;

        // Listener order mirrors CombatState.IterateHookListeners: pets, enemies, player powers,
        // then card listeners (DieWu) across all combat piles.
        DispatchDieJiaListeners(ref s, ref cold, rules, scratch, triggerCardIdx, fromAttack);

        // The triggering card itself removes one 叠加 stack afterwards.
        int dieJiaIdx = PowerDefId(rules, typeof(Selee.SeleeCode.Powers.LiangZiDieJiaPower));
        if (dieJiaIdx != 0)
            HotCombatEngine.SetPowerAmount(ref s, rules, 0, (ushort)dieJiaIdx, Math.Max(0, DieJiaStacks(in s, rules) - 1));
    }

    private static void DispatchDieJiaListeners(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        int triggerCardIdx,
        bool fromAttackCard)
    {
        for (int i = 0; i < s.PowerCount; i++)
        {
            if (scratch.NeedsChoice || HotCombatEngine.IsOverOrEnding(in s))
                return;
            if (s.Powers[i].Amount == 0)
                continue;

            ushort defId = s.Powers[i].PowerDefId;
            if (defId == 0 || defId >= rules.Powers.Length)
                continue;

            SeleePowerRecipes.SeleePowerRecipe? recipe = SeleePowerRecipes.FindByEntry(rules.Powers[defId].Entry);
            recipe?.OnDieJiaTrigger?.Invoke(ref s, ref cold, rules, scratch, i, defId, triggerCardIdx, fromAttackCard);
        }

        SeleeCardRecipes.OnDieJiaTriggerCards(ref s, ref cold, rules, scratch, triggerCardIdx);
    }

    /// <summary>
    /// STS2 <c>Hook.AfterEnergyReset</c> slot (CombatManager.SetupPlayerTurn: energy reset →
    /// <c>AfterEnergyReset</c> → <c>BeforeHandDraw</c> → draw → <c>AfterSideTurnStart</c>).
    /// CombatSolver only dispatches a hard-coded vanilla power/relic whitelist in
    /// <c>HotCombatEngine.TriggerAfterEnergyResetPowers</c>, so the compat patch runs this right
    /// after it — still before <c>BeforeHandDraw</c>, which matters whenever a turn-start effect
    /// gains 愈合/格挡 that must not react to this self-damage.
    /// </summary>
    public static void DispatchEnergyResetPowers(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch)
    {
        if (HotCombatEngine.IsOverOrEnding(in s) || scratch.NeedsChoice)
            return;

        int powerCount = s.PowerCount;
        for (int i = 0; i < powerCount; i++)
        {
            if (scratch.NeedsChoice || HotCombatEngine.IsOverOrEnding(in s))
                return;
            if (i >= s.PowerCount || s.Powers[i].Amount == 0)
                continue;

            ushort defId = s.Powers[i].PowerDefId;
            if (defId == 0 || defId >= rules.Powers.Length)
                continue;

            SeleePowerRecipes.SeleePowerRecipe? recipe = SeleePowerRecipes.FindByEntry(rules.Powers[defId].Entry);
            recipe?.OnEnergyReset?.Invoke(ref s, ref cold, rules, scratch, i, defId, -1, false);
        }
    }

    /// <summary>
    /// Selee powers whose live hook is <c>AbstractModel.AfterCombatEnd</c> (凋零，只为盛开).
    /// </summary>
    /// <remarks>
    /// The engine never dispatches <c>HotHookMask.AfterCombatEnd</c> to powers: the only consumer of
    /// that hook is <c>HotRelics.HandleAfterCombatEnd</c>, which merely clears per-combat relic state.
    /// Vanilla post-combat healing (Burning Blood / Black Blood / Meat on the Bone) is modelled
    /// separately by <c>PostCombatRelicHealProfile</c> because it is relic-driven and static per root,
    /// but a power's heal amount only exists in the simulated branch that actually played the card.
    /// So the compat layer settles it at the victory transition itself
    /// (<c>SolverCompatPatches.CheckWinConditionPostfix</c>): <c>HealCreature</c> clamps to max HP,
    /// which makes the credit identical to the solver's own monotone post-combat heal model, while
    /// branches that never played the card are not credited at all.
    /// </remarks>
    public static void DispatchCombatVictoryPowers(ref CombatHotState s, HotRules rules)
    {
        if ((s.Player.Flags & HotCreatureFlags.Alive) == 0)
            return;

        for (int i = 0; i < s.PowerCount; i++)
        {
            if (s.Powers[i].Amount == 0)
                continue;

            ushort defId = s.Powers[i].PowerDefId;
            if (defId == 0 || defId >= rules.Powers.Length || rules.Powers[defId] is not { } def)
                continue;

            SeleePowerRecipes.SeleePowerRecipe? recipe = SeleePowerRecipes.FindByEntry(def.Entry);
            recipe?.OnCombatVictory?.Invoke(ref s, rules, i);
        }
    }

    /// <summary>
    /// SeleeHook.AfterGongMingTrigger: notify listeners only (no stack cost). Fired by
    /// JianBingDongNeng after a resonance attack, and directly by GongMing cards.
    /// </summary>
    public static void GongMingTrigger(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        int triggerCardIdx,
        bool fromAttackCard)
    {
        if (HotCombatEngine.IsOverOrEnding(in s) || scratch.NeedsChoice)
            return;

        for (int i = 0; i < s.PowerCount; i++)
        {
            if (scratch.NeedsChoice || HotCombatEngine.IsOverOrEnding(in s))
                return;
            if (s.Powers[i].Amount == 0)
                continue;

            ushort defId = s.Powers[i].PowerDefId;
            if (defId == 0 || defId >= rules.Powers.Length)
                continue;

            SeleePowerRecipes.SeleePowerRecipe? recipe = SeleePowerRecipes.FindByEntry(rules.Powers[defId].Entry);
            recipe?.OnGongMingTrigger?.Invoke(ref s, ref cold, rules, scratch, i, defId, triggerCardIdx, fromAttackCard);
        }

        SeleeCardRecipes.OnGongMingTriggerCards(ref s, ref cold, rules, scratch, triggerCardIdx);
    }

    // ========================================================================
    // Card value helpers
    // ========================================================================

    /// <summary>Canonical var of a power def by name (defaults, not per-instance state).</summary>
    public static decimal PowerDefVar(HotPowerDef def, string name, decimal fallback)
    {
        string[] names = def.OrderedVarNames;
        int lo = 0, hi = names.Length - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int cmp = string.CompareOrdinal(names[mid], name);
            if (cmp == 0)
                return def.DefaultVarValues[mid];
            if (cmp < 0)
                lo = mid + 1;
            else
                hi = mid - 1;
        }
        return fallback;
    }

    /// <summary>Last live index of a power on a creature (-1 when absent); used for instanced setup.</summary>
    public static int FindLastPowerIndex(in CombatHotState s, byte ownerSlot, ushort defId)
    {
        int found = -1;
        for (int i = 0; i < s.PowerCount; i++)
        {
            if (s.Powers[i].OwnerSlot == ownerSlot && s.Powers[i].PowerDefId == defId)
                found = i;
        }
        return found;
    }

    /// <summary>
    /// Decrements exactly the power instance at <paramref name="powerIdx"/> (removing it at 0).
    ///
    /// Instanced powers (PowerInstanceType.Instanced, e.g. 七拳碎海/灵羽沐心) may have several
    /// instances with the same def id on one creature; the live game's PowerCmd.Decrement(this)
    /// only touches the instance that received the hook. Going through FindPowerIndex /
    /// SetPowerAmount instead always decrements the *first* instance and collapses the stacks
    /// (2 + 6 -> 6 instead of 1 + 5), which produced the turn-7 SEARCH_REUSE_MISS on
    /// TEST_SUBJECT_BOSS.
    /// </summary>
    public static void DecrementPowerAt(ref CombatHotState s, HotRules rules, int powerIdx)
    {
        if ((uint)powerIdx >= (uint)s.PowerCount)
            return;
        int newAmount = s.Powers[powerIdx].Amount - 1;
        if (newAmount > 0)
        {
            s.Powers[powerIdx].Amount = newAmount;
            return;
        }

        HotCombatEngine.RemovePowerAt(ref s, powerIdx);
        s.ActiveHookMask = HotCombatEngine.RecomputeActiveHookMask(in s, rules);
    }

    /// <summary>Occurrence ordinal (same owner + def id) of the power at <paramref name="powerIdx"/>.</summary>
    public static int PowerOccurrenceAt(in CombatHotState s, int powerIdx)
    {
        if ((uint)powerIdx >= (uint)s.PowerCount)
            return -1;
        byte owner = s.Powers[powerIdx].OwnerSlot;
        ushort defId = s.Powers[powerIdx].PowerDefId;
        int occurrence = 0;
        for (int i = 0; i < powerIdx; i++)
        {
            if (s.Powers[i].OwnerSlot == owner && s.Powers[i].PowerDefId == defId)
                occurrence++;
        }
        return occurrence;
    }

    /// <summary>
    /// Decrements the instance identified by (owner, def, occurrence). Use this when the hook
    /// mutates <see cref="CombatHotState.Powers"/> before the decrement (e.g. 灵羽沐心 applies
    /// 星环能级 first, which may remove itself at 100 and shift the live index).
    /// </summary>
    public static void DecrementPowerOccurrence(ref CombatHotState s, HotRules rules, byte ownerSlot, ushort defId, int occurrence)
    {
        int seen = 0;
        for (int i = 0; i < s.PowerCount; i++)
        {
            if (s.Powers[i].OwnerSlot != ownerSlot || s.Powers[i].PowerDefId != defId)
                continue;
            if (seen == occurrence)
            {
                DecrementPowerAt(ref s, rules, i);
                return;
            }
            seen++;
        }
    }

    public static bool IsPlayerSide(in CombatHotState s)
        => s.CurrentSide == HotCombatSide.Player;

    /// <summary>Damage of a card, honouring upgrade level (same source as vanilla ops).</summary>
    public static int CardDamage(in HotCard card, HotCardDef def)
        => def.GetDamage(card.UpgradeLevel, card.Var0Delta);

    public static int CardBlock(in HotCard card, HotCardDef def)
        => def.GetBlock(card.UpgradeLevel, card.Var1Delta);

    public static int CardMagic(in HotCard card, HotCardDef def)
        => def.GetMagic(card.UpgradeLevel);

    /// <summary>CalculateDamageVar-style value: CalculationBase + Extra × multiplier (0/1 here).</summary>
    public static int CalcDamage(in HotCard card, HotCardDef def, bool bonusActive)
    {
        decimal @base = HotCombatEngine.GetNamedVarDecimal(in card, def, "CalculationBase", CardDamage(in card, def));
        decimal extra = HotCombatEngine.GetNamedVarDecimal(in card, def, "ExtraDamage", 0m);
        return (int)Math.Clamp(Math.Floor(@base + (bonusActive ? extra : 0m)), int.MinValue, int.MaxValue);
    }

    /// <summary>Free-form base + extra lookup for cards mixing multiple conditional values.</summary>
    public static int BasePlusExtra(in HotCard card, HotCardDef def, string baseName, string extraName, bool bonusActive, int fallback)
    {
        int @base = HotCombatEngine.GetNamedVarInt(in card, def, baseName, fallback);
        int extra = HotCombatEngine.GetNamedVarInt(in card, def, extraName, 0);
        return bonusActive ? @base + extra : @base;
    }

    public static int VarInt(in HotCard card, HotCardDef def, string name, int fallback)
        => HotCombatEngine.GetNamedVarInt(in card, def, name, fallback);

    // ========================================================================
    // X-cost card entries (CostsX / HasStarCostX initial flags)
    // ========================================================================

    /// <summary>
    /// Selee cards whose live model is X-cost (<c>HasEnergyCostX =&gt; true</c>):
    /// 微光萌新 (WeiGuangMengXin) / 绽放 (ZhanFang) / 盛开不凋零 (ShengKaiBuJuDiaoLing).
    ///
    /// This list is the offline-safe floor (no <see cref="ModelDb"/> needed); when the model database
    /// is available <see cref="PrepareCardFlagEntries"/> widens the sets by scanning every registered
    /// Selee card, so a newly added X-cost card keeps working without editing this list. Keep it in
    /// sync for the offline test to cover the new card immediately.
    /// </summary>
    private static readonly Type[] EnergyXCostCardTypes =
    [
        typeof(Selee.SeleeCode.Cards.WeiGuangMengXin),
        typeof(Selee.SeleeCode.Cards.ZhanFang),
        typeof(Selee.SeleeCode.Cards.ShengKaiBuJuDiaoLing),
    ];

    private static readonly HashSet<string> EnergyXCostEntries = new(StringComparer.Ordinal);
    private static readonly HashSet<string> StarXCostEntries = new(StringComparer.Ordinal);
    private static bool _cardFlagEntriesPrepared;

    /// <summary>
    /// Main-thread preparation of the per-entry "X cost" table (called from the
    /// <c>BuildFromLive</c> postfix, next to <see cref="PrepareUpgradeKeywordDeltas"/>).
    /// Search worker threads only read the resulting sets.
    /// </summary>
    public static void PrepareCardFlagEntries()
    {
        if (_cardFlagEntriesPrepared)
            return;
        _cardFlagEntriesPrepared = true;

        foreach (Type cardType in EnergyXCostCardTypes)
            EnergyXCostEntries.Add(EntryOf(cardType));

        foreach (Type cardType in SeleeCardRecipes.AllCardTypes())
        {
            try
            {
                CardModel? canonical = ModelDb.GetByIdOrNull<CardModel>(ModelDb.GetId(cardType));
                if (canonical == null)
                    continue;
                string entry = EntryOf(cardType);
                if (canonical.EnergyCost.CostsX)
                    EnergyXCostEntries.Add(entry);
                if (canonical.HasStarCostX)
                    StarXCostEntries.Add(entry);
            }
            catch
            {
                // Model database unavailable (offline harness) or the type is not registered:
                // the explicit list above still covers the known X-cost cards.
            }
        }
    }

    /// <summary>
    /// Re-applies the "<c>EnergyCost.CostsX</c> / <c>HasStarCostX</c>" bits to the initial card flags
    /// of a def that the simulation is about to instantiate.
    ///
    /// <c>HotCombatEngine.GetInitialCardFlags</c> derives them from <c>HotCustomCardId</c>
    /// (<c>IsEnergyCostXCard</c> / <c>IsStarCostXCard</c>) — a table of vanilla cards only. Selee cards
    /// import as <c>HotCustomCardId.None</c>, so without this every Selee X-cost card <em>created
    /// inside the simulation</em> (ChoicesParadox option, generated/transformed cards, potions)
    /// would lose <c>CostsX</c> while the live card has it:
    /// <list type="bullet">
    /// <item>its <c>ContinuationStamp</c> key differs at the <c>costsX</c> slot →
    /// <c>TURN_SETUP_STATE_MISMATCH</c> / <c>SEARCH_REUSE_MISS</c> and a full re-search;</item>
    /// <item>the plan would also treat it as a 0-cost card (X = 0 → no effect), undervaluing it.</item>
    /// </list>
    /// Live-imported cards are unaffected (the importer sets the bit from <c>card.EnergyCost.CostsX</c>).
    /// </summary>
    public static void ApplyEntryCardFlags(HotCardDef def, ref HotCardFlags flags)
    {
        // The sets are keyed by EntryOf(), i.e. exactly the live entry strings, so membership alone
        // decides (no prefix gate that could drift if BaseLib ever changes the id scheme).
        string entry = def.Entry;
        if (entry.Length == 0)
            return;

        if (EnergyXCostEntries.Contains(entry))
            flags |= HotCardFlags.CostsX;
        if (StarXCostEntries.Contains(entry))
            flags |= HotCardFlags.HasStarCostX;
    }

    // ========================================================================
    // Upgrade keyword deltas
    // ========================================================================

    private static readonly Dictionary<string, (HotCardKeywordMask Added, HotCardKeywordMask Removed)> UpgradeKeywordDeltaByEntry =
        new(StringComparer.Ordinal);

    private static bool _upgradeKeywordDeltasPrepared;

    /// <summary>
    /// Precomputes the OnUpgrade keyword delta for every registered Selee card on the main thread
    /// (root capture). The search runs on worker threads, so <see cref="ModelDb"/> / mutable model
    /// access must never happen lazily inside <see cref="ApplyEntryUpgradeKeywords"/>.
    /// </summary>
    public static void PrepareUpgradeKeywordDeltas()
    {
        if (_upgradeKeywordDeltasPrepared)
            return;
        _upgradeKeywordDeltasPrepared = true;

        foreach (Type cardType in SeleeCardRecipes.AllCardTypes())
        {
            string entry = EntryOf(cardType);
            if (!UpgradeKeywordDeltaByEntry.ContainsKey(entry))
                UpgradeKeywordDeltaByEntry[entry] = ComputeUpgradeKeywordDelta(cardType, entry);
        }
    }

    /// <summary>
    /// Applies the keyword changes a Selee card's <c>OnUpgrade()</c> performs (e.g. LuoYing gains
    /// Retain) to a card the solver upgrades mid-combat. The solver's generic
    /// <c>HotCombatEngine.ApplyUpgradeKeywords</c> only knows vanilla <c>HotCustomCardId</c>s, so
    /// without this an upgraded mod card keeps its base keyword mask: its hot state key never matches
    /// the live card (deployment cannot find it) and end-of-turn retain handling diverges.
    /// </summary>
    public static void ApplyEntryUpgradeKeywords(ref HotCard card, string entry)
    {
        if (entry.Length == 0 || !entry.StartsWith("SELEE-", StringComparison.Ordinal))
            return;

        if (!UpgradeKeywordDeltaByEntry.TryGetValue(entry, out (HotCardKeywordMask Added, HotCardKeywordMask Removed) delta))
            return;

        if (delta.Added == HotCardKeywordMask.None && delta.Removed == HotCardKeywordMask.None)
            return;

        card.LocalKeywordsMask = (card.LocalKeywordsMask | delta.Added) & ~delta.Removed;
    }

    private static (HotCardKeywordMask Added, HotCardKeywordMask Removed) ComputeUpgradeKeywordDelta(Type cardType, string entry)
    {
        try
        {
            CardModel? canonical = ModelDb.GetByIdOrNull<CardModel>(ModelDb.GetId(cardType));
            if (canonical == null || !canonical.IsCanonical || canonical.MaxUpgradeLevel <= 0)
                return (HotCardKeywordMask.None, HotCardKeywordMask.None);

            HotCardKeywordMask baseMask = HotKeywords.FromEnumerable(
                canonical.GetKeywordsWithSources(KeywordSources.Local));

            CardModel upgraded = canonical.ToMutable();
            upgraded.UpgradeInternal();
            HotCardKeywordMask upgradedMask = HotKeywords.FromEnumerable(
                upgraded.GetKeywordsWithSources(KeywordSources.Local));

            return (upgradedMask & ~baseMask, baseMask & ~upgradedMask);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[Selee/SolverCompat] 升级关键词计算失败 entry={entry}: {ex.Message}");
            return (HotCardKeywordMask.None, HotCardKeywordMask.None);
        }
    }
}

/// <summary>Delegate for power recipes reacting to SeleeHook events.</summary>
internal delegate void SeleePowerEvent(
    ref CombatHotState s,
    ref HotColdSidecar? cold,
    HotRules rules,
    HotExecScratch scratch,
    int powerIdx,
    ushort powerDefId,
    int triggerCardIdx,
    bool fromAttackCard);

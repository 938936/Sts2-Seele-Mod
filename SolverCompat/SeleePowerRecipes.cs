using CombatSolver.HotKernel;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using Selee.SeleeCode.Powers;

namespace Selee.SeleeCode.SolverCompat;

/// <summary>
/// Simulation recipes for every Selee power, mirrored 1:1 from the real mod's implementations
/// (see SeleeCode/Powers/*.cs). Registered once when the compat layer installs; looked up by
/// power type (def import) or by entry string (hook dispatch).
/// </summary>
internal static class SeleePowerRecipes
{
    internal sealed class SeleePowerRecipe
    {
        public required Type PowerType;

        // HotHookMask is a CombatSolver value type. A *field* of that type is resolved eagerly
        // whenever this class is loaded (value-type fields are needed for layout), which also
        // happens when the solver is absent (the game's mod loader calls Assembly.GetTypes()).
        // Property signatures are resolved lazily, so the mask is stored as its underlying type
        // and the public surface still speaks HotHookMask.
        private ulong _hookMask;
        public HotHookMask HookMask
        {
            get => (HotHookMask)_hookMask;
            set => _hookMask = (ulong)value;
        }

        public bool CanHealPlayer;
        public short SetupWeight;
        public SeleePowerHook<HotHookArgs>? Hook;
        public SeleePowerEvent? OnDieJiaTrigger;
        public SeleePowerEvent? OnGongMingTrigger;

        /// <summary>
        /// Live <c>AbstractModel.AfterEnergyReset</c> slot. The engine has no hook bit for it, so the
        /// compat layer runs these right after <c>HotCombatEngine.TriggerAfterEnergyResetPowers</c>
        /// (energy already reset, <c>BeforeHandDraw</c> not yet dispatched) — see
        /// SolverCompatPatches.EnergyResetPostfix. <c>powerDefId</c>/<c>triggerCardIdx</c> are passed
        /// for symmetry with the other Selee events; <c>triggerCardIdx</c> is always -1 here.
        /// </summary>
        public SeleePowerEvent? OnEnergyReset;

        /// <summary>
        /// Live <c>AbstractModel.AfterCombatEnd</c> slot, settled once at the simulated victory
        /// transition (see <see cref="SeleeSim.DispatchCombatVictoryPowers"/>). The engine only ever
        /// dispatches that hook to relics, so a power that heals the player when the combat ends must
        /// be credited here — otherwise the solver's route score never sees the post-combat heal and
        /// simply refuses to play the card.
        /// </summary>
        public SeleeCombatVictoryPower? OnCombatVictory;
    }

    private static readonly Dictionary<Type, SeleePowerRecipe> ByType = new();
    private static readonly Dictionary<string, SeleePowerRecipe> ByEntry = new(StringComparer.Ordinal);

    public static SeleePowerRecipe? Find(Type type) => ByType.GetValueOrDefault(type);

    public static SeleePowerRecipe? FindByEntry(string entry) => ByEntry.GetValueOrDefault(entry);

    /// <summary>
    /// A power DynamicVar the real mod mutates during combat, carried by a hot Aux slot instead of
    /// the semantic var table.
    /// </summary>
    /// <remarks>
    /// CombatSolver has no per-instance semantic var channel for non-vanilla powers: at root import
    /// every power's DynamicVars are folded into the shared <c>HotPowerDef</c>
    /// (<c>HotRootBuilder.EnsurePowerDef</c> → <c>ExtractSemanticVars</c>) and re-printed verbatim in
    /// the turn-boundary continuation fingerprint (<c>HotContinuationStamp.AppendPowersForOwner</c> →
    /// <c>ResolvePowerVarValue</c> → <c>def.DefaultVarValues</c>). The simulated plan always carries
    /// the <b>canonical</b> value (the def is pre-registered from the model prototype), so any
    /// mid-combat mutation makes the live root's value differ at every later turn start →
    /// <c>SEARCH_REUSE_MISS reason=state_mismatch</c> → a full re-search every turn (which is also
    /// what produced the "重算后战损上升 · 全自动暂停" report for 盛开，不惧凋零).
    ///
    /// Registering the var here makes it presentation-level on both sides (so the fingerprint stays
    /// canonical and identical), while the real value travels through <c>HotPower.Aux0/Aux1</c>:
    /// the recipes write it, and the root-import repair pass seeds it from the live model.
    /// </remarks>
    internal sealed class SeleePowerRuntimeVar
    {
        public required Type PowerType;
        public required string VarName;

        /// <summary>
        /// 0 = <c>HotPower.Aux0</c>, 1 = <c>HotPower.Aux1</c>, -1 = not bridged.
        /// </summary>
        /// <remarks>
        /// Use -1 when the live value is a pure function of the power's stacks (<c>Amount</c>),
        /// which the continuation fingerprint already carries: excluding the var then makes the
        /// recipes' <c>PowerVar</c> fallback resolve to <c>Amount</c>, which is exactly the live
        /// value. Every other case needs an Aux slot (Aux0/Aux1 are also used as per-turn latches
        /// by some recipes — never bridge onto a slot another recipe owns).
        /// </remarks>
        public int AuxSlot = -1;
    }

    private static readonly List<SeleePowerRuntimeVar> RuntimeVarList = [];
    private static readonly Dictionary<string, SeleePowerRuntimeVar> RuntimeVarByKey = new(StringComparer.Ordinal);

    /// <summary>Registered per-instance mutable power vars (see <see cref="SeleePowerRuntimeVar"/>).</summary>
    public static IReadOnlyList<SeleePowerRuntimeVar> RuntimeVarBridges => RuntimeVarList;

    /// <summary>Registered bridge for (power entry, var name); null when the var is a plain semantic var.</summary>
    public static SeleePowerRuntimeVar? FindRuntimeVar(string entry, string varName)
        => RuntimeVarByKey.GetValueOrDefault(entry + "|" + varName);

    public static void RegisterAll()
    {
        void Add(SeleePowerRecipe recipe)
        {
            ByType[recipe.PowerType] = recipe;
            ByEntry[SeleeSim.EntryOf(recipe.PowerType)] = recipe;
        }

        void AddRuntimeVar(SeleePowerRuntimeVar bridge)
        {
            RuntimeVarList.Add(bridge);
            RuntimeVarByKey[SeleeSim.EntryOf(bridge.PowerType) + "|" + bridge.VarName] = bridge;
        }

        // ====================================================================
        // 叠加 (DieJia) core
        // ====================================================================

        // 量子叠加: +block_add (1, amplified by 量子不确定性) on the owner's card blocks;
        // loses one stack per DieJia trigger and at the player's turn end.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(LiangZiDieJiaPower),
            HookMask = HotHookMask.ModifyBlockAdditive | HotHookMask.AfterTurnEnd,
            SetupWeight = 18,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                switch (hook)
                {
                    case HotHookMask.ModifyBlockAdditive:
                        if (!args.IsCardBlock || args.TargetSlot != s.Powers[powerIdx].OwnerSlot)
                            return;
                        // ModifyDieJiaBlockAdd chain: base bonus + 量子不确定性 per-stack bonus.
                        int bonus = (int)PowerVar(def, s.Powers[powerIdx], "block_add", 1m)
                            + SeleeSim.PowerAmount(in s, rules, s.Powers[powerIdx].OwnerSlot, typeof(LiangZiBuQueDingXingPower));
                        args.DecimalValue += bonus;
                        break;

                    case HotHookMask.AfterTurnEnd:
                        if (args.Side != HotCombatSide.Player)
                            return;
                        int idx = HotCombatEngine.FindPowerIndex(in s, s.Powers[powerIdx].OwnerSlot, def.DefId);
                        if (idx >= 0 && s.Powers[idx].Amount > 0)
                            HotCombatEngine.SetPowerAmount(ref s, rules, s.Powers[idx].OwnerSlot, def.DefId, s.Powers[idx].Amount - 1);
                        break;
                }
            },
        });

        // 量子叠加(下回合): converts into 量子叠加(Amount) at the player's next turn start.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(LiangZiDieJiaNextTurnPower),
            HookMask = HotHookMask.AfterSideTurnStart,
            SetupWeight = 14,
            Hook = NextTurnConvert<LiangZiDieJiaPower>,
        });

        // ====================================================================
        // 共鸣 (GongMing) core
        // ====================================================================

        // 简并动能: the owner's card-sourced powered attacks deal x2 damage; each played Attack
        // card consumes one stack and fires the GongMing event; hitting 0 inside a burst removes
        // 星环爆发.
        //
        // 消耗必须复刻实机的"先登记后结算"语义 (JianBingDongNengPower.cs:43-65): BeforeCardPlayed
        // 只在 `Amount > 0` 时把这张牌记进 HashSet，AfterCardPlayed 只对登记过的牌扣层并触发共鸣。
        // 也就是说——**在同一张牌的结算过程中才获得简并动能时（例如 斩放 → 星环能级≥100 → 星环爆发
        // → +6 简并动能），这张牌自己不吃掉新获得的那层，也不触发共鸣**。实机第 7 回合正是这样：
        // 斩放后简并动能 6，斩放自身不扣、不共鸣；求解器却把它扣成 5 并触发共鸣，星环爆发多抽 1 张，
        // 于是回合末手牌/弃牌/抽牌堆全部偏移（第 8 回合 SEARCH_REUSE_MISS H/D/C + P[3] 共 14 条
        // STATE_DIFF），重算后预计战损 18 → 24、全自动以 worse_recalculation 暂停。
        // Aux0 作为"已登记未结算的攻击次数"计数器（嵌套 AutoPlay 也能正确配对）。
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(JianBingDongNengPower),
            HookMask = HotHookMask.BeforeCardPlayed | HotHookMask.ModifyDamageMultiplicative | HotHookMask.AfterCardPlayed,
            SetupWeight = 20,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                switch (hook)
                {
                    case HotHookMask.ModifyDamageMultiplicative:
                        if (args.ActorSlot != s.Powers[powerIdx].OwnerSlot || !args.IsPoweredAttack || args.CardDefId == 0)
                            return;
                        args.DecimalMultiplier *= PowerVar(def, s.Powers[powerIdx], "DamageMultiplier", 2m);
                        break;

                    case HotHookMask.BeforeCardPlayed:
                        // 实机登记条件：本方攻击牌 + 登记时 Amount > 0。
                        if (s.Powers[powerIdx].OwnerSlot != 0)
                            return;
                        if (args.CardDefId == 0 || args.CardDefId >= rules.Cards.Length)
                            return;
                        if (rules.Cards[args.CardDefId].Type != CardType.Attack)
                            return;
                        if (s.Powers[powerIdx].Amount <= 0)
                            return;
                        s.Powers[powerIdx].Aux0++;
                        break;

                    case HotHookMask.AfterCardPlayed:
                    {
                        if (s.Powers[powerIdx].OwnerSlot != 0)
                            return;
                        if (args.CardDefId == 0 || args.CardDefId >= rules.Cards.Length)
                            return;
                        if (rules.Cards[args.CardDefId].Type != CardType.Attack)
                            return;

                        int idx = HotCombatEngine.FindPowerIndex(in s, 0, def.DefId);
                        if (idx < 0)
                            return;
                        // 未登记 = 打出这张牌时还没有简并动能（典型：这张牌自己创造了层数）→ 不扣层、不共鸣。
                        if (s.Powers[idx].Aux0 <= 0)
                            return;
                        s.Powers[idx].Aux0--;

                        int before = s.Powers[idx].Amount;
                        if (before > 0)
                            HotCombatEngine.SetPowerAmount(ref s, rules, 0, def.DefId, before - 1);
                        SeleeSim.GongMingTrigger(ref s, ref cold, rules, scratch, args.CardIdx, fromAttackCard: true);
                        if (before - 1 <= 0 && SeleeSim.HasPower(in s, rules, 0, typeof(XingHuanBaoFaPower)))
                            SeleeSim.RemovePower(ref s, ref cold, rules, scratch, 0, typeof(XingHuanBaoFaPower));
                        break;
                    }
                }
            },
        });

        // ====================================================================
        // 星环 (XingHuan) burst family
        // ====================================================================

        // 星环爆发: grants 简并动能 (+6 fresh / +4 re-entry) whenever it gains stacks, draws 1 per
        // GongMing, decays one stack per player turn end (3 turns) and clears 简并动能 on removal.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(XingHuanBaoFaPower),
            HookMask = HotHookMask.AfterPowerAmountChanged | HotHookMask.AfterTurnEnd,
            SetupWeight = 30,
            OnGongMingTrigger = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int powerIdx, ushort powerDefId, int triggerCardIdx, bool fromAttackCard) =>
            {
                if (s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                int cards = (int)PowerVar(rules.Powers[powerDefId], s.Powers[powerIdx], "Cards", 1m);
                HotCombatEngine.DrawCards(ref s, ref cold, rules, scratch, cards, fromHandDraw: false);
            },
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                switch (hook)
                {
                    case HotHookMask.AfterPowerAmountChanged:
                        if (args.PowerDefId != def.DefId || args.Amount <= 0)
                            return;
                        if (args.TargetSlot != s.Powers[powerIdx].OwnerSlot)
                            return; // only this instance's own stack gains
                        bool alreadyActive = s.Powers[powerIdx].Amount - args.Amount > 0;
                        decimal dongNeng = PowerVar(def, s.Powers[powerIdx], alreadyActive ? "StackDongNeng" : "InitialDongNeng", alreadyActive ? 4m : 6m);
                        SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, 0, typeof(JianBingDongNengPower), (int)dongNeng, isCardSource: false);
                        break;

                    case HotHookMask.AfterTurnEnd:
                        if (args.Side != HotCombatSide.Player)
                            return;
                        int idx = HotCombatEngine.FindPowerIndex(in s, 0, def.DefId);
                        if (idx < 0 || s.Powers[idx].Amount <= 0)
                            return;
                        int before = s.Powers[idx].Amount;
                        HotCombatEngine.SetPowerAmount(ref s, rules, 0, def.DefId, before - 1);
                        if (before - 1 <= 0)
                            SeleeSim.RemovePower(ref s, ref cold, rules, scratch, 0, typeof(JianBingDongNengPower));
                        break;
                }
            },
        });

        // 星环能级: at >= 100 stacks clears itself and applies 星环爆发(3).
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(XingHuanNengJiPower),
            HookMask = HotHookMask.AfterPowerAmountChanged,
            SetupWeight = 18,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.AfterPowerAmountChanged || args.PowerDefId != def.DefId)
                    return;
                if (args.TargetSlot != s.Powers[powerIdx].OwnerSlot)
                    return; // only this instance's own stack changes
                int threshold = (int)PowerVar(def, s.Powers[powerIdx], "Threshold", 100m);
                if (s.Powers[powerIdx].Amount < threshold)
                    return;
                HotCombatEngine.SetPowerAmount(ref s, rules, 0, def.DefId, 0);
                SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, 0, typeof(XingHuanBaoFaPower), XingHuanBaoFaPower.BaseDurationTurn, isCardSource: false);
            },
        });

        // 星环能级(下回合): converts into 星环能级(Amount) at the player's next turn start.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(XingHuanNengJiNextTurnPower),
            HookMask = HotHookMask.AfterSideTurnStart,
            SetupWeight = 14,
            Hook = NextTurnConvert<XingHuanNengJiPower>,
        });

        // 星环盈余: on a FRESH 星环爆发 entry, converts its own stacks into 星环能级.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(XingHuanYingYuPower),
            HookMask = HotHookMask.AfterPowerAmountChanged,
            SetupWeight = 16,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.AfterPowerAmountChanged)
                    return;
                ushort baoFaDef = SeleeSim.PowerDefId(rules, typeof(XingHuanBaoFaPower));
                if (args.PowerDefId != baoFaDef || args.Amount <= 0)
                    return;
                if (args.TargetSlot != s.Powers[powerIdx].OwnerSlot)
                    return; // only BaoFa entries on the same owner
                int baoFaIdx = HotCombatEngine.FindPowerIndex(in s, 0, baoFaDef);
                if (baoFaIdx < 0 || s.Powers[baoFaIdx].Amount != args.Amount)
                    return; // only fresh entries (new total == delta)
                SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, 0, typeof(XingHuanNengJiPower), s.Powers[powerIdx].Amount, isCardSource: false);
            },
        });

        // 风翎邀约: any 星环爆发 stack gain gives +Energy energy and draws Cards cards, then removes itself.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(FenYangFengLingDeYaoYuePower),
            HookMask = HotHookMask.AfterPowerAmountChanged,
            SetupWeight = 14,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.AfterPowerAmountChanged)
                    return;
                ushort baoFaDef = SeleeSim.PowerDefId(rules, typeof(XingHuanBaoFaPower));
                if (args.PowerDefId != baoFaDef || args.Amount <= 0)
                    return;
                if (args.TargetSlot != s.Powers[powerIdx].OwnerSlot)
                    return; // only BaoFa stack gains on the same owner
                int energy = InstanceVar(rules, in s.Powers[powerIdx], def, "Energy", 2);
                int cards = InstanceVar(rules, in s.Powers[powerIdx], def, "Cards", 2);
                HotCombatEngine.GainEnergy(ref s, rules, energy);
                HotCombatEngine.DrawCards(ref s, ref cold, rules, scratch, cards, fromHandDraw: false);
                HotCombatEngine.SetPowerAmount(ref s, rules, 0, def.DefId, 0);
            },
        });

        // 卡片在施加时把自身 Energy/Cards 写进能力变量（可被升级改变），同样不能留在语义表里。
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(FenYangFengLingDeYaoYuePower),
            VarName = "Energy",
            AuxSlot = 0,
        });
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(FenYangFengLingDeYaoYuePower),
            VarName = "Cards",
            AuxSlot = 1,
        });

        // 恒常誓愿: per GongMing from an Attack card inside a burst, GongMingLeft-1; at <=0 gains
        // 1 energy and resets by Threshold. Aux0 = Threshold, Aux1 = GongMingLeft.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(HengChangShiYuanPower),
            HookMask = HotHookMask.None, // Instanced power driven purely by the GongMing event.
            SetupWeight = 16,
            OnGongMingTrigger = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int powerIdx, ushort powerDefId, int triggerCardIdx, bool fromAttackCard) =>
            {
                if (s.Powers[powerIdx].OwnerSlot != 0 || !fromAttackCard)
                    return;
                if (!SeleeSim.HasPower(in s, rules, 0, typeof(XingHuanBaoFaPower)))
                    return;

                InitPairState(ref s, powerIdx, powerDefId, rules, "Threshold", "GongMingLeft", 3, 3);
                int threshold = s.Powers[powerIdx].Aux0;
                int left = s.Powers[powerIdx].Aux1 - 1;
                if (left <= 0)
                {
                    HotCombatEngine.GainEnergy(ref s, rules, 1);
                    left += threshold;
                }
                s.Powers[powerIdx].Aux1 = left;
            },
        });

        // Threshold/GongMingLeft 都在战斗内被改写（AfterApplied / 共鸣触发递减，
        // GongMingLeft 同时是 DisplayAmount），留在语义变量表里会让指纹在共鸣触发后永远对不上。
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(HengChangShiYuanPower),
            VarName = "Threshold",
            AuxSlot = 0,
        });
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(HengChangShiYuanPower),
            VarName = "GongMingLeft",
            AuxSlot = 1,
        });

        // ====================================================================
        // Attack modifiers
        // ====================================================================

        // 七拳碎海: owner's powered attacks +DamageAdd (final charge +LastDamageAdd), loses one
        // stack per Attack played. Aux0 = DamageAdd, Aux1 = LastDamageAdd.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(QiQuanSuiHaiPower),
            HookMask = HotHookMask.ModifyDamageAdditive | HotHookMask.AfterCardPlayed,
            SetupWeight = 18,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                switch (hook)
                {
                    case HotHookMask.ModifyDamageAdditive:
                        if (args.ActorSlot != s.Powers[powerIdx].OwnerSlot || !args.IsPoweredAttack)
                            return;
                        InitPairState(ref s, powerIdx, def.DefId, rules, "DamageAdd", "LastDamageAdd", 2, 10);
                        args.DecimalValue += s.Powers[powerIdx].Amount == 1
                            ? s.Powers[powerIdx].Aux1
                            : s.Powers[powerIdx].Aux0;
                        break;

                    case HotHookMask.AfterCardPlayed:
                        if (args.CardDefId == 0 || args.CardDefId >= rules.Cards.Length || rules.Cards[args.CardDefId].Type != CardType.Attack)
                            return;
                        // 七拳碎海 is Instanced: decrement this instance, not the first matching one
                        // (the engine dispatches the hook once per instance, so FindPowerIndex would
                        // collapse two 2/6 stacks into a single 6).
                        SeleeSim.DecrementPowerAt(ref s, rules, powerIdx);
                        break;
                }
            },
        });

        // 卡面伤害加成写入能力变量，且可被升级改变；Aux0/Aux1 由卡片配方在施加时写入。
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(QiQuanSuiHaiPower),
            VarName = "DamageAdd",
            AuxSlot = 0,
        });
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(QiQuanSuiHaiPower),
            VarName = "LastDamageAdd",
            AuxSlot = 1,
        });

        // 始终如一: +Amount on the owner's powered attacks while 共鸣 is active.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(ShiZhongRuYiPower),
            HookMask = HotHookMask.ModifyDamageAdditive,
            SetupWeight = 16,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.ModifyDamageAdditive || !args.IsPoweredAttack)
                    return;
                if (args.ActorSlot != s.Powers[powerIdx].OwnerSlot)
                    return;
                if (!SeleeSim.HasPower(in s, rules, s.Powers[powerIdx].OwnerSlot, typeof(JianBingDongNengPower)))
                    return;
                args.DecimalValue += s.Powers[powerIdx].Amount;
            },
        });

        // 量子坍缩 (enemy debuff): powered attacks against the owner deal x1.25, the owner's own
        // powered attacks deal x0.75; one stack decays per enemy side turn end.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(LiangZiTanSuoPower),
            HookMask = HotHookMask.ModifyDamageMultiplicative | HotHookMask.AfterTurnEnd,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                byte owner = s.Powers[powerIdx].OwnerSlot;
                switch (hook)
                {
                    case HotHookMask.ModifyDamageMultiplicative:
                        if (!args.IsPoweredAttack)
                            return;
                        if (args.TargetSlot == owner)
                            args.DecimalMultiplier *= PowerVar(def, s.Powers[powerIdx], "DamageTakenMultiplier", 1.25m);
                        else if (args.ActorSlot == owner)
                            args.DecimalMultiplier *= PowerVar(def, s.Powers[powerIdx], "DamageDealtMultiplier", 0.75m);
                        break;

                    case HotHookMask.AfterTurnEnd:
                        if (args.Side != HotCombatSide.Enemy)
                            return;
                        int idx = HotCombatEngine.FindPowerIndex(in s, owner, def.DefId);
                        if (idx >= 0 && s.Powers[idx].Amount > 0)
                            HotCombatEngine.SetPowerAmount(ref s, rules, owner, def.DefId, s.Powers[idx].Amount - 1);
                        break;
                }
            },
        });

        // ====================================================================
        // DieJia-trigger listeners (ISeleeHook)
        // ====================================================================

        // 量子躯壳: every DieJia trigger gains Amount block (unpowered).
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(LiangZiQuTiPower),
            SetupWeight = 14,
            OnDieJiaTrigger = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int powerIdx, ushort powerDefId, int triggerCardIdx, bool fromAttackCard) =>
            {
                if (s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                HotCombatEngine.GainBlockInternal(ref s, ref cold, rules, scratch, 0, s.Powers[powerIdx].Amount, isCardBlock: false, cardIdx: -1, cardDefId: 0);
            },
        });

        // 量子形态: player turn start applies 量子叠加(Amount); the first DieJia trigger each turn
        // draws Cards cards. Aux0 latches "triggered this turn" (1 = triggered).
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(LiangZiXingTaiPower),
            HookMask = HotHookMask.AfterSideTurnStart,
            SetupWeight = 20,
            OnDieJiaTrigger = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int powerIdx, ushort powerDefId, int triggerCardIdx, bool fromAttackCard) =>
            {
                if (s.Powers[powerIdx].OwnerSlot != 0 || s.Powers[powerIdx].Aux0 != 0)
                    return;
                s.Powers[powerIdx].Aux0 = 1;
                int cards = InstanceVar(rules, in s.Powers[powerIdx], rules.Powers[powerDefId], "Cards", 2);
                HotCombatEngine.DrawCards(ref s, ref cold, rules, scratch, cards, fromHandDraw: false);
            },
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.AfterSideTurnStart || args.Side != HotCombatSide.Player)
                    return;
                s.Powers[powerIdx].Aux0 = 0;
                SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, 0, typeof(LiangZiDieJiaPower), s.Powers[powerIdx].Amount, isCardSource: false);
            },
        });

        // Cards 恒等于 Amount（AfterPowerAmountChanged 里同步），指纹里的 =Amount 已完整表达；
        // 排除后配方 PowerVar 回退到 Amount，与实机完全一致。Aux0 被"本回合已触发"占用，不能桥接。
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(LiangZiXingTaiPower),
            VarName = "Cards",
            AuxSlot = -1,
        });

        // 白昼=黑夜: every DieJia trigger draws Amount cards.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(BaiZhouDengYuHeiYePower),
            SetupWeight = 14,
            OnDieJiaTrigger = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int powerIdx, ushort powerDefId, int triggerCardIdx, bool fromAttackCard) =>
            {
                if (s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                HotCombatEngine.DrawCards(ref s, ref cold, rules, scratch, s.Powers[powerIdx].Amount, fromHandDraw: false);
            },
        });

        // 存在泡影: every DieJia trigger deals Amount damage to one random living enemy (unpowered).
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(CunZaiPaoYingPower),
            SetupWeight = 14,
            OnDieJiaTrigger = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int powerIdx, ushort powerDefId, int triggerCardIdx, bool fromAttackCard) =>
            {
                if (s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                HotCombatEngine.DamageRandomEnemy(ref s, ref cold, rules, scratch, dealerSlot: 0, baseDamage: s.Powers[powerIdx].Amount, isPoweredAttack: false, isUnblockable: false);
            },
        });

        // ====================================================================
        // GongMing-trigger listeners (ISeleeHook)
        // ====================================================================

        // 连理星: every GongMing gains Amount block (+BaoFaBlock inside a burst, unpowered).
        // Aux0 = BaoFaBlock bonus.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(LianLiXingPower),
            SetupWeight = 14,
            OnGongMingTrigger = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int powerIdx, ushort powerDefId, int triggerCardIdx, bool fromAttackCard) =>
            {
                if (s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                int block = s.Powers[powerIdx].Amount
                    + (SeleeSim.HasPower(in s, rules, 0, typeof(XingHuanBaoFaPower)) ? s.Powers[powerIdx].Aux0 : 0);
                HotCombatEngine.GainBlockInternal(ref s, ref cold, rules, scratch, 0, block, isCardBlock: false, cardIdx: -1, cardDefId: 0);
            },
        });

        // 卡片每次打出把自身 BaoFaBlock 累加进能力变量（可被升级改变），不能留在语义表里。
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(LianLiXingPower),
            VarName = "BaoFaBlock",
            AuxSlot = 0,
        });

        // 深海的幻梦: every GongMing deals Amount damage to all living enemies (unpowered).
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(ShenHaiDeHuanMengPower),
            SetupWeight = 16,
            OnGongMingTrigger = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int powerIdx, ushort powerDefId, int triggerCardIdx, bool fromAttackCard) =>
            {
                if (s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                int dmg = s.Powers[powerIdx].Amount;
                for (int r = 0; r < s.RosterCount; r++)
                {
                    byte slot = s.ActiveEnemyRoster[r];
                    if ((s.Enemies[slot].Vital.Flags & HotCreatureFlags.Alive) == 0)
                        continue;
                    HotCombatEngine.DealDamageInternal(ref s, ref cold, rules, scratch, dealerSlot: 0, targetSlot: (byte)(3 + slot), baseDamage: dmg, isPoweredAttack: false, isUnblockable: false, cardIdx: -1, cardDefId: 0);
                }
            },
        });

        // ====================================================================
        // Turn-start / sustain powers
        // ====================================================================

        // 白花领域: +Amount max energy (ModifyMaxEnergy) and, at the exact STS2 AfterEnergyReset slot,
        // loses Amount HP. The max-energy half is exact: the live power overrides ModifyMaxEnergy, and
        // PlayerCombatState.MaxEnergy is a dynamic query over it, so at every energy reset
        // Energy = base + Amount. The engine dispatches ModifyMaxEnergy in exactly that slot
        // (Turn.SetupPlayerTurn: ModifyMaxEnergy -> Energy reset -> AfterEnergyReset), so the
        // same "+Amount starting energy" falls out of the search.
        //
        // The HP loss MUST stay in the AfterEnergyReset slot (OnEnergyReset), not AfterSideTurnStart:
        // 愈合 (YuHePower) heals unblocked damage the player receives *on their own turn*, and the
        // live order is AfterEnergyReset -> BeforeHandDraw (仁术 gains 愈合) -> draw -> AfterSideTurnStart.
        // Dispatching this damage post-draw made the freshly gained 愈合 stacks eat it (hp +1,
        // 愈合 -1) → SEARCH_REUSE_MISS turn=4 hp expected={39} actual={38},
        // P expected={SELEE-YU_HE_POWER=2} actual={3}.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(BaiHuaLingYuPower),
            HookMask = HotHookMask.ModifyMaxEnergy,
            SetupWeight = 18,
            CanHealPlayer = false,
            OnEnergyReset = LoseHpAtEnergyReset,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                // Live override: only the power's owner gains the bonus.
                if (hook != HotHookMask.ModifyMaxEnergy || s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                args.MaxEnergy += s.Powers[powerIdx].Amount;
            },
        });

        // 初醒新芽: at the STS2 AfterEnergyReset slot (before BeforeHandDraw / the hand draw), takes
        // Amount unblockable unpowered damage — same slot discipline as 白花领域 above, so that a
        // 愈合 stack gained later in the turn setup cannot retroactively heal this hit.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(ChuXingXinYaPower),
            HookMask = HotHookMask.None,
            OnEnergyReset = LoseHpAtEnergyReset,
        });

        // 盛开，不惧凋零: draw +DrawCount (Aux0) on every hand draw; turn start gains 愈合(Amount).
        // DrawCount 是战斗内累加的（每次打出按 X 增加 0/1/2），不能留在语义变量表里，
        // 否则求解器每个回合开始时都会判定"预测状态与实机不一致"而全量重算。
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(ShengKaiBuJuDiaoLingPower),
            HookMask = HotHookMask.ModifyHandDraw | HotHookMask.AfterSideTurnStart,
            SetupWeight = 18,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                switch (hook)
                {
                    case HotHookMask.ModifyHandDraw:
                        if (s.Powers[powerIdx].OwnerSlot != 0)
                            return;
                        args.HandDrawCount += s.Powers[powerIdx].Aux0;
                        break;

                    case HotHookMask.AfterSideTurnStart:
                        if (args.Side != HotCombatSide.Player || s.Powers[powerIdx].OwnerSlot != 0)
                            return;
                        SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, 0, typeof(YuHePower), s.Powers[powerIdx].Amount, isCardSource: false);
                        break;
                }
            },
        });

        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(ShengKaiBuJuDiaoLingPower),
            VarName = "DrawCount",
            AuxSlot = 0,
        });

        // X-10实验: each turn consumes Amount 量子叠加 stacks to cancel its draw penalty,
        // otherwise reduces the hand draw by Amount. Aux0 = penalty cancelled this turn.
        //
        // ⚠ powerIdx 在 BeforeHandDraw 里会失效：把量子叠加扣到 0 时 SetPowerAmount 会把那条能力
        // 从 s.Powers 中移除（RemovePowerAt 左移压实），而量子叠加是战斗开始由遗物施加的、索引比
        // X-10 更靠前，于是 `s.Powers[powerIdx].Aux0 = 1` 会写到别的能力上，X-10 自己的 Aux0 仍是 0
        // → 同一回合的 ModifyHandDraw 仍然扣掉抽牌数（实机已用叠加抵消）。
        // 问题包 CombatSolver-1.1.0-QUEEN_BOSS-ae463f4e：第 4 回合开始时叠加恰好剩 1 层（扣到 0），
        // 模拟少抽 1 张 → SEARCH_REUSE_MISS turn=4 reason=state_mismatch field=H[4]/D[*]。
        // 修法：先记下自己的 (OwnerSlot, DefId)，改完叠加后重新定位再写 Aux0。
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(X10ShiYanPower),
            HookMask = HotHookMask.BeforeHandDraw | HotHookMask.ModifyHandDraw,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                switch (hook)
                {
                    case HotHookMask.BeforeHandDraw:
                    {
                        byte ownerSlot = s.Powers[powerIdx].OwnerSlot;
                        s.Powers[powerIdx].Aux0 = 0;
                        if (ownerSlot != 0)
                            return;
                        int amount = s.Powers[powerIdx].Amount;
                        int dieJia = SeleeSim.DieJiaStacks(in s, rules);
                        if (dieJia < amount)
                            break;
                        ushort dieJiaDef = SeleeSim.PowerDefId(rules, typeof(LiangZiDieJiaPower));
                        if (dieJiaDef == 0)
                            break;
                        HotCombatEngine.SetPowerAmount(ref s, rules, 0, dieJiaDef, dieJia - amount);
                        int liveIdx = HotCombatEngine.FindPowerIndex(in s, ownerSlot, def.DefId);
                        if (liveIdx >= 0)
                            s.Powers[liveIdx].Aux0 = 1; // penalty cancelled
                        break;
                    }

                    case HotHookMask.ModifyHandDraw:
                    {
                        int liveIdx = HotCombatEngine.FindPowerIndex(in s, 0, def.DefId);
                        if (liveIdx < 0 || s.Powers[liveIdx].Aux0 != 0)
                            return;
                        args.HandDrawCount = Math.Max(0, args.HandDrawCount - s.Powers[liveIdx].Amount);
                        break;
                    }
                }
            },
        });

        // 愈合: heals unblocked damage the OWNER receives on their own turn; loses one stack per
        // HP healed.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(YuHePower),
            HookMask = HotHookMask.AfterDamageReceived,
            CanHealPlayer = true,
            SetupWeight = 18,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.AfterDamageReceived || s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                if (args.TargetSlot != s.Powers[powerIdx].OwnerSlot)
                    return; // only the owner's own damage received
                if (!SeleeSim.IsPlayerSide(in s) || args.UnblockedDamage <= 0)
                    return;
                int stacks = s.Powers[powerIdx].Amount;
                int healed = Math.Min(args.UnblockedDamage, stacks);
                if (healed <= 0)
                    return;
                HotCombatEngine.HealCreature(ref s, 0, healed);
                HotCombatEngine.SetPowerAmount(ref s, rules, 0, def.DefId, stacks - healed);
            },
        });

        // 白花郁血: on the player's own turn, unblocked damage the OWNER receives grants Amount
        // block (unpowered).
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(BaiHuaYuXuePower),
            HookMask = HotHookMask.AfterDamageReceived,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.AfterDamageReceived || s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                if (args.TargetSlot != s.Powers[powerIdx].OwnerSlot)
                    return; // only the owner's own damage received
                if (!SeleeSim.IsPlayerSide(in s) || args.UnblockedDamage <= 0)
                    return;
                HotCombatEngine.GainBlockInternal(ref s, ref cold, rules, scratch, 0, s.Powers[powerIdx].Amount, isCardBlock: false, cardIdx: -1, cardDefId: 0);
            },
        });

        // 薛定谔的希儿: tracks unblocked damage the OWNER receives in CardsLeft (Aux1); every full
        // Threshold (Aux0) grants one 量子叠加 stack.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(XueDingEDeXiErPower),
            HookMask = HotHookMask.AfterDamageReceived,
            SetupWeight = 16,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.AfterDamageReceived || s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                if (args.TargetSlot != s.Powers[powerIdx].OwnerSlot)
                    return; // only the owner's own damage received
                if (args.UnblockedDamage <= 0)
                    return;

                ref HotPower p = ref s.Powers[powerIdx];
                if (p.Aux0 == 0 && p.Aux1 == 0)
                {
                    p.Aux0 = p.Amount;
                    p.Aux1 = p.Amount;
                }

                p.Aux1 -= args.UnblockedDamage;
                while (p.Aux1 <= 0)
                {
                    SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, 0, typeof(LiangZiDieJiaPower), 1, isCardSource: false);
                    p.Aux1 += Math.Max(1, p.Aux0);
                }
            },
        });

        // Threshold/CardsLeft 在战斗内被改写（AfterApplied 设为 Amount；未格挡受击递减 CardsLeft，
        // CardsLeft 同时是 DisplayAmount）。配方完全走 Aux0/Aux1，排除语义变量不影响模拟。
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(XueDingEDeXiErPower),
            VarName = "Threshold",
            AuxSlot = 0,
        });
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(XueDingEDeXiErPower),
            VarName = "CardsLeft",
            AuxSlot = 1,
        });

        // ====================================================================
        // Enemy-side powers
        // ====================================================================

        // 晓歌露影 (debuff on the enemy): when the owner receives a powered attack, the applier
        // gains 愈合(Amount); removed at the player's side turn end.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(XiaoGeLuYingPower),
            HookMask = HotHookMask.AfterDamageReceived | HotHookMask.AfterTurnEnd,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                byte owner = s.Powers[powerIdx].OwnerSlot;
                switch (hook)
                {
                    case HotHookMask.AfterDamageReceived:
                        if (args.TargetSlot != owner || !args.IsPoweredAttack)
                            return;
                        byte applier = args.ActorSlot == 0xFF ? owner : args.ActorSlot;
                        if (applier > 2)
                            return; // enemy-dealt damage: no 愈合 grant
                        SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, applier, typeof(YuHePower), s.Powers[powerIdx].Amount, isCardSource: false);
                        break;

                    case HotHookMask.AfterTurnEnd:
                        if (args.Side != HotCombatSide.Player)
                            return;
                        HotCombatEngine.SetPowerAmount(ref s, rules, owner, def.DefId, 0);
                        break;
                }
            },
        });

        // 天秤崩落之刻 (debuff): when the owner dies, deals MaxHp*Amount damage to every other
        // living enemy (attributed to the original applier).
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(TianChengBengLuoZhiKePower),
            HookMask = HotHookMask.AfterDeath,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                byte owner = s.Powers[powerIdx].OwnerSlot;
                if (owner < 3)
                    return;
                int maxHp = s.Enemies[owner - 3].Vital.MaxHp;
                byte applier = s.Powers[powerIdx].ApplierSlot;
                if (applier >= 3)
                    applier = 0xFF;
                int dmg = maxHp * s.Powers[powerIdx].Amount;
                for (int r = 0; r < s.RosterCount; r++)
                {
                    byte slot = s.ActiveEnemyRoster[r];
                    if (slot + 3 == owner || (s.Enemies[slot].Vital.Flags & HotCreatureFlags.Alive) == 0)
                        continue;
                    HotCombatEngine.DealDamageInternal(ref s, ref cold, rules, scratch, dealerSlot: applier, targetSlot: (byte)(3 + slot), baseDamage: dmg, isPoweredAttack: false, isUnblockable: false, cardIdx: -1, cardDefId: 0);
                }
                HotCombatEngine.SetPowerAmount(ref s, rules, owner, def.DefId, 0);
            },
        });

        // 力量削减 (temporary strength on the enemy): restores the strength when the target's
        // own side turn ends. The strength reduction itself is applied by the card recipe.
        // Aux0 = the strength amount to restore.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(ZhuaBuYaYaPower),
            HookMask = HotHookMask.BeforeTurnEnd,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.BeforeTurnEnd)
                    return;
                byte owner = s.Powers[powerIdx].OwnerSlot;
                if (owner < 3 || args.Side != HotCombatSide.Enemy)
                    return;
                int restore = s.Powers[powerIdx].Aux0;
                if (restore != 0)
                    // CustomTemporaryPowerModel.AfterSideTurnEnd 的 ApplyPowerFunc 传的 applier 是 Owner 本身
                    SeleeSim.ApplyVanillaPower(ref s, ref cold, rules, scratch, owner, HotPowerId.StrengthPower, restore, isCardSource: false, applierSlot: owner);
                HotCombatEngine.SetPowerAmount(ref s, rules, owner, def.DefId, 0);
            },
        });

        // ====================================================================
        // Misc powers
        // ====================================================================

        // 仁术: turn start exhausts one chosen draw-pile card and gains 愈合(Amount) (doubled for
        // Status/Curse). Simulation lets the search pick the card via the native choice system.
        //
        // 空抽牌堆 = 整段效果连愈合一起不发生：实机 RenShuPower.BeforeHandDraw 第二行就是
        // `if (PileType.Draw.GetPile(Owner.Player).Cards.Count == 0) return;`（在 Flash / 选牌 /
        // 施加愈合之前）。而 STS2 的回合开始抽牌才会在抽牌堆为空时把弃牌堆洗进来
        // （CombatManager.SetupPlayerTurn: Hook.BeforeHandDraw → CardPileCmd.Draw），所以"弃牌堆刚
        // 攒满、抽牌堆已抽空"的那一回合仁术必然空过。这里必须同样空过；此前无条件给愈合会让
        // 模拟多出一份 SELEE-YU_HE_POWER（问题包 CombatSolver-1.0.9-QUEEN_BOSS-bcd83c6882f5：
        // SEARCH_REUSE_MISS turn=4 P[10] expected={0:SELEE-YU_HE_POWER=3} actual 无该能力的连带位移）。
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(RenShuPower),
            HookMask = HotHookMask.BeforeHandDraw,
            SetupWeight = 14,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.BeforeHandDraw || s.Powers[powerIdx].OwnerSlot != 0)
                    return;

                // 抽牌堆为空 → 不消耗、不给愈合（洗牌发生在随后的 DrawCards 里，不是现在）。
                if (s.DrawCount == 0)
                    return;

                int amount = s.Powers[powerIdx].Amount;
                int yuhe = amount;
                if (!HotCombatEngine.TrySelectMandatorySingleCard(ref s, rules, scratch, HotPileKind.Draw, HotChoiceKind.DrawPile, def.DefId, HotCustomCardId.None, out int idx, cold))
                    return; // choice branch pending
                if (idx >= 0)
                {
                    ushort exhaustedDef = s.Cards[idx].CardDefId;
                    HotCombatEngine.ExhaustCard(ref s, ref cold, rules, scratch, idx, causedByEthereal: false);
                    if (exhaustedDef > 0 && exhaustedDef < rules.Cards.Length
                        && rules.Cards[exhaustedDef].Type is CardType.Status or CardType.Curse)
                    {
                        yuhe *= 2;
                    }
                }
                SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, 0, typeof(YuHePower), yuhe, isCardSource: false);
            },
        });

        // 灵羽沐心: every Attack the owner plays grants +Aux0 (XingHuanNengJi var) 星环能级 and
        // consumes one of its own stacks.
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(LingYuMuXinPower),
            HookMask = HotHookMask.AfterCardPlayed,
            SetupWeight = 16,
            Hook = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args) =>
            {
                if (hook != HotHookMask.AfterCardPlayed || s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                if (args.CardDefId == 0 || args.CardDefId >= rules.Cards.Length || rules.Cards[args.CardDefId].Type != CardType.Attack)
                    return;

                int gain = s.Powers[powerIdx].Aux0 != 0
                    ? s.Powers[powerIdx].Aux0
                    : InstanceVar(rules, in s.Powers[powerIdx], def, "XingHuanNengJi", 10);
                byte ownerSlot = s.Powers[powerIdx].OwnerSlot;
                ushort thisDefId = def.DefId;
                int occurrence = SeleeSim.PowerOccurrenceAt(in s, powerIdx);
                SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, 0, typeof(XingHuanNengJiPower), gain, isCardSource: false);

                // 灵羽沐心 is Instanced: consume this instance's own stack. ApplySeleePower above can
                // remove a lower-indexed 星环能级 (threshold 100), so re-resolve by occurrence instead
                // of trusting the stale powerIdx.
                SeleeSim.DecrementPowerOccurrence(ref s, rules, ownerSlot, thisDefId, occurrence);
            },
        });

        // 卡片把自身 XingHuanNengJi 写入能力变量（可被升级改变）。
        AddRuntimeVar(new SeleePowerRuntimeVar
        {
            PowerType = typeof(LingYuMuXinPower),
            VarName = "XingHuanNengJi",
            AuxSlot = 0,
        });

        // 凋零，只为盛开: heals Amount HP when the combat ends (if the player survived).
        //
        // The engine has no dispatch path for a power's AfterCombatEnd hook — HotHookMask.AfterCombatEnd
        // is only consumed by HotRelics.HandleAfterCombatEnd (per-combat state reset), and vanilla's
        // post-combat healing is modelled by the relic-only PostCombatRelicHealProfile — so the hook
        // handler below would never run. Without it the search only saw "-6 HP + 6 愈合" for the card
        // and never valued the 8/12 HP the power pays back on victory, which is why it was never
        // played. The heal is therefore settled by SolverCompatPatches.CheckWinConditionPostfix, i.e.
        // exactly once at the victory transition of the branch that actually played the card
        // (HealCreature clamps to max HP, matching the solver's monotone post-combat heal model).
        Add(new SeleePowerRecipe
        {
            PowerType = typeof(DiaoLingZhiWeiShengKaiPower),
            HookMask = HotHookMask.AfterCombatEnd,
            CanHealPlayer = true,
            OnCombatVictory = (ref CombatHotState s, HotRules rules, int powerIdx) =>
            {
                if (s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                if ((s.Player.Flags & HotCreatureFlags.Alive) == 0)
                    return;
                HotCombatEngine.HealCreature(ref s, 0, s.Powers[powerIdx].Amount);
            },
        });

        // 身份互换: multiplayer-only power (希儿 single player never sees it); left inert.
        // 量子不确定性: folded into the 量子叠加 block bonus — no independent hooks.
        // 白昼=黑夜 next-turn variants are covered above.
    }

    // ========================================================================
    // Shared handler pieces
    // ========================================================================

    /// <summary>
    /// <c>AbstractModel.AfterEnergyReset</c> damage for player powers (白花领域 / 初醒新芽):
    /// unblockable, unpowered self-damage equal to the power's stacks, fired right after the energy
    /// reset and before <c>BeforeHandDraw</c> — exactly <c>CreatureCmd.Damage(owner, Amount,
    /// Unblockable | Unpowered)</c> in <c>BaiHuaLingYuPower.cs:29-35</c> /
    /// <c>ChuXingXinYaPower.cs:15-22</c>.
    /// </summary>
    private static void LoseHpAtEnergyReset(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int powerIdx, ushort powerDefId, int triggerCardIdx, bool fromAttackCard)
    {
        if (s.Powers[powerIdx].OwnerSlot != 0 || s.Powers[powerIdx].Amount <= 0)
            return;
        HotCombatEngine.DealDamageInternal(
            ref s, ref cold, rules, scratch,
            dealerSlot: 0,
            targetSlot: 0,
            baseDamage: s.Powers[powerIdx].Amount,
            isPoweredAttack: false,
            isUnblockable: true,
            cardIdx: -1,
            cardDefId: 0);
    }

    /// <summary>"下回合" powers: convert into the target power and remove self at the player's turn start.</summary>
    private static void NextTurnConvert<TTarget>(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotHookMask hook, int powerIdx, HotPowerDef def, ref HotHookArgs args)
        where TTarget : MegaCrit.Sts2.Core.Models.PowerModel
    {
        if (hook != HotHookMask.AfterSideTurnStart || args.Side != HotCombatSide.Player)
            return;
        byte owner = s.Powers[powerIdx].OwnerSlot;
        int amount = s.Powers[powerIdx].Amount;
        HotCombatEngine.SetPowerAmount(ref s, rules, owner, def.DefId, 0);
        if (amount > 0)
            SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, owner, typeof(TTarget), amount, isCardSource: false);
    }

    /// <summary>
    /// Per-instance Aux pair init for (Threshold, GongMingLeft)-style powers. Fallbacks are the
    /// canonical values the live power would have on application — the semantic var table no longer
    /// carries them (see <see cref="SeleePowerRuntimeVar"/>), so they must be passed explicitly.
    /// </summary>
    private static void InitPairState(ref CombatHotState s, int powerIdx, ushort defId, HotRules rules, string var0, string var1, int fallback0, int fallback1)
    {
        ref HotPower p = ref s.Powers[powerIdx];
        if (p.Aux0 == 0 && p.Aux1 == 0)
        {
            p.Aux0 = InstanceVar(rules, in p, rules.Powers[defId], var0, fallback0);
            p.Aux1 = InstanceVar(rules, in p, rules.Powers[defId], var1, fallback1);
        }
    }

    /// <summary>
    /// Reads a per-instance power value. Registered runtime vars live in an Aux slot (written by the
    /// card recipe on application and re-seeded from the live model by the root-import bridge);
    /// Amount-derived vars fall through to <see cref="PowerVar"/>, which resolves to <c>Amount</c>
    /// because the var is no longer part of the def's semantic table.
    /// </summary>
    private static int InstanceVar(HotRules rules, in HotPower instance, HotPowerDef def, string name, int fallback)
    {
        SeleePowerRuntimeVar? bridge = FindRuntimeVar(def.Entry, name);
        if (bridge is { AuxSlot: >= 0 })
            return bridge.AuxSlot == 0 ? instance.Aux0 : instance.Aux1;
        return (int)PowerVar(def, in instance, name, fallback);
    }

    /// <summary>Reads a canonical power var, falling back to the live instance amount.</summary>
    private static decimal PowerVar(HotPowerDef def, in HotPower instance, string name, decimal fallback)
        => SeleeSim.PowerDefVar(def, name, instance.Amount != 0 ? instance.Amount : fallback);
}

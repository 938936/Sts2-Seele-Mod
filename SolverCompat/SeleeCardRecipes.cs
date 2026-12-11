using CombatSolver.HotKernel;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using Selee.SeleeCode.Cards;
using Selee.SeleeCode.Powers;

namespace Selee.SeleeCode.SolverCompat;

/// <summary>
/// Simulation recipes for every Selee card, mirrored from each card's OnPlay in
/// SeleeCode/Cards/*.cs. Executed by SolverCompatPatches.CardEffectsPrefix instead of the
/// vanilla (empty) bytecode for unknown cards.
///
/// Documented approximations (kept honest &amp; conservative so the solver never overvalues):
///  - XiaHuaYaoYe / FuYuGuiChao / X10ShiYan: player selections use the solver's native choice
///    machinery (Guards/Begone/Hologram/Wish patterns) so the search branches over picks; the
///    multi-pick flows allow the empty selection branch the real game excludes when picks are
///    optional (conservative).
///  - GuangYingXiangXie: DieJiaX spend modeled as a combined stack adjustment (single atomic
///    write instead of the real two-step modify, same end state).
///  - JiJiuXunLian: "first play this turn" tracked via the vanilla FetchPlayedThisTurn flag
///    (Fetch pattern) — exact.
///  - HunLingYueDong: unblocked-damage-taken count via s.HistoryUnblockedHitsReceived
///    (TearAsunder's counter) — exact for single-hit events; multi-hit events counted per hit.
///  - TianZhuiDeXingHui: per-instance growth via Var0Delta/Var1Delta (Rampage pattern) — exact.
///  - RuZhaoLuXiaoSanYuChenXi: kill detection (Sunder pattern) + AutoPlayCard self-replay
///    (BeatDown pattern) — exact, except the replay runs inline instead of at AfterCardPlayed.
/// </summary>
internal static class SeleeCardRecipes
{
    internal sealed class SeleeCardRecipe
    {
        public required Type CardType;
        public SeleeCardEffect? Effect;
        public Type[] ReferencedPowers = [];
        public Type[] ReferencedCards = [];
        public bool CanHealPlayer;
        public short SetupWeight = 14; // neutral search setup weight (vanilla range 0..46)
        public SeleeTargetTypeResolver? DynamicTargetType;
        public SeleeResultPileAdjuster? AfterMoveToResultPile;
    }

    private static readonly Dictionary<Type, SeleeCardRecipe> ByType = new();
    private static readonly Dictionary<string, SeleeCardRecipe> ByEntry = new(StringComparer.Ordinal);

    private static string dieWuEntry = string.Empty;
    private static string feiYangDiHenEntry = string.Empty;
    private static string ganLinHuiXiangEntry = string.Empty;
    private static string xingRuDaoGeEntry = string.Empty;

    public static SeleeCardRecipe? Find(Type type) => ByType.GetValueOrDefault(type);

    public static SeleeCardRecipe? FindByEntry(string entry) => ByEntry.GetValueOrDefault(entry);

    public static void RegisterAll()
    {
        void Add(SeleeCardRecipe recipe) => Register(recipe);

        // ================= basic strikes & defends =================

        Add(new SeleeCardRecipe
        {
            CardType = typeof(SeleeDaJi),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, CardDamage(in s.Cards[playIdx], def), 1);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(SeleeFangYu),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                GainBlock(ref s, ref cold, rules, scratch, playIdx, CardBlock(in s.Cards[playIdx], def));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(LiangZiHua),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                GainBlock(ref s, ref cold, rules, scratch, playIdx, CardBlock(in s.Cards[playIdx], def));
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaPower), CardMagic(in s.Cards[playIdx], def));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(TanSuoGongJi),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool dieJia = SeleeSim.DieJiaStacks(in s, rules) > 0;
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, SeleeSim.CalcDamage(in s.Cards[playIdx], def, dieJia), 1);
                if (dieJia)
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
            },
        });

        // ================= DieJia attack cards =================

        // DieWu (蝶舞): plain single-target attack. The DieJia keyword is only a *listener* —
        // DieWu.cs has no DieJia trigger in OnPlay, it just returns itself to hand when some other
        // card fires the event (see OnDieJiaTriggerCards). Leaving this recipe out made the solver
        // value the card at 0 damage while live it deals its full (powered) damage: the 1.1.0
        // SLIMED_BERSERKER report showed SEARCH_REUSE_MISS turn=2 field=E0.hp expected={264}
        // actual={260} (live 12 = 4 x 简并动能 x 易伤 vs. the simulated 0 + 深海 8).
        Add(new SeleeCardRecipe
        {
            CardType = typeof(DieWu),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, CardDamage(in s.Cards[playIdx], def), 1);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(DieJiaDaJi),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, CardDamage(in s.Cards[playIdx], def), 1);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaPower), CardMagic(in s.Cards[playIdx], def));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(HuanDieLianYi),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool dieJia = SeleeSim.DieJiaStacks(in s, rules) > 0;
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, CardDamage(in s.Cards[playIdx], def), 1);
                if (dieJia)
                {
                    Draw(ref s, ref cold, rules, scratch, SeleeSim.VarInt(in s.Cards[playIdx], def, "DieJiaCards", 2));
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(MingGuangAnYing),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool dieJia = SeleeSim.DieJiaStacks(in s, rules) > 0;
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, CardDamage(in s.Cards[playIdx], def), 1);
                int vigor = SeleeSim.VarInt(in s.Cards[playIdx], def, "VigorPower", 3)
                    + (dieJia ? SeleeSim.VarInt(in s.Cards[playIdx], def, "DieJiaVigorPower", 6) : 0);
                ApplyVanillaSelf(ref s, ref cold, rules, scratch, HotPowerId.VigorPower, vigor);
                if (dieJia)
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(XiLian),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool dieJia = SeleeSim.DieJiaStacks(in s, rules) > 0;
                AttackAll(ref s, ref cold, rules, scratch, playIdx, CardDamage(in s.Cards[playIdx], def), 1);
                if (dieJia)
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(HuanYingZhiLian),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool dieJia = SeleeSim.DieJiaStacks(in s, rules) > 0;
                int dmg = SeleeSim.BasePlusExtra(in s.Cards[playIdx], def, "DamageBase", "DamageExtra", dieJia, 3);
                int blk = SeleeSim.BasePlusExtra(in s.Cards[playIdx], def, "BlockBase", "BlockExtra", dieJia, 3);
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, dmg, 1);
                GainBlock(ref s, ref cold, rules, scratch, playIdx, blk);
                if (dieJia)
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(JiuChanHuDun),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool dieJia = SeleeSim.DieJiaStacks(in s, rules) > 0;
                int blk = SeleeSim.BasePlusExtra(in s.Cards[playIdx], def, "CalculationBase", "CalculationExtra", dieJia, 6);
                GainBlock(ref s, ref cold, rules, scratch, playIdx, blk);
                if (dieJia)
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ShiTiTanSuo),
            ReferencedPowers = [typeof(LiangZiDieJiaPower), typeof(LiangZiTanSuoPower)],
            Effect = DieJiaAttackWithTanSuo(10, 6, 2),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(HuaXuWeiShi),
            ReferencedPowers = [typeof(LiangZiDieJiaPower), typeof(LiangZiTanSuoPower)],
            Effect = DieJiaAttackWithTanSuo(12, 20, 2),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(KaiQiMenFei),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool dieJia = SeleeSim.DieJiaStacks(in s, rules) > 0;
                if (dieJia)
                {
                    ApplyVanillaToAllEnemies(ref s, ref cold, rules, scratch, HotPowerId.VulnerablePower, SeleeSim.VarInt(in s.Cards[playIdx], def, "DieJiaVulnerablePower", 2));
                    ApplyVanillaToAllEnemies(ref s, ref cold, rules, scratch, HotPowerId.WeakPower, SeleeSim.VarInt(in s.Cards[playIdx], def, "DieJiaWeakPower", 2));
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
                }
                else
                {
                    ApplyVanillaToAllEnemies(ref s, ref cold, rules, scratch, HotPowerId.WeakPower, SeleeSim.VarInt(in s.Cards[playIdx], def, "WeakPower", 1));
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ChunFengHuaYu),
            ReferencedPowers = [typeof(LiangZiDieJiaPower), typeof(XingHuanNengJiPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool dieJia = SeleeSim.DieJiaStacks(in s, rules) > 0;
                int blk = SeleeSim.BasePlusExtra(in s.Cards[playIdx], def, "CalculationBase", "CalculationExtra", dieJia, 6);
                GainBlock(ref s, ref cold, rules, scratch, playIdx, blk);
                int nengJi = SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanNengJi", 15)
                    + (dieJia ? SeleeSim.VarInt(in s.Cards[playIdx], def, "DieJiaXingHuanNengJi", 20) : 0);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanNengJiPower), nengJi);
                if (dieJia)
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(GuangYingXiangXie),
            ReferencedCards = [typeof(LuoYing)],
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int threshold = SeleeSim.VarInt(in s.Cards[playIdx], def, "DieJiaCount", 2);
                int dieJia = SeleeSim.DieJiaStacks(in s, rules);
                if (dieJia >= threshold)
                {
                    HotCombatEngine.GainEnergy(ref s, rules, SeleeSim.VarInt(in s.Cards[playIdx], def, "Energy", 2));
                    AddCard(ref s, ref cold, rules, scratch, typeof(LuoYing), HotPileKind.Draw, random: true);
                    // The card spends one stack itself and the DieJia trigger consumes one more.
                    ushort dieJiaDef = SeleeSim.PowerDefId(rules, typeof(LiangZiDieJiaPower));
                    if (dieJiaDef != 0)
                        HotCombatEngine.SetPowerAmount(ref s, rules, 0, dieJiaDef, Math.Max(0, dieJia - 1));
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(KuaGuoHeiYeDeChenXi),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, CardDamage(in s.Cards[playIdx], def), 1);
                int threshold = SeleeSim.VarInt(in s.Cards[playIdx], def, "DieJiaCount", 3);
                int dieJia = SeleeSim.DieJiaStacks(in s, rules);
                if (dieJia >= threshold)
                {
                    ushort dieJiaDef = SeleeSim.PowerDefId(rules, typeof(LiangZiDieJiaPower));
                    if (dieJiaDef != 0)
                        HotCombatEngine.SetPowerAmount(ref s, rules, 0, dieJiaDef, Math.Max(0, dieJia - (threshold - 1)));
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(JingMiLiRen),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackRandom(ref s, ref cold, rules, scratch, playIdx, CardDamage(in s.Cards[playIdx], def), 3);
                int dieJia = SeleeSim.DieJiaStacks(in s, rules);
                if (dieJia > 0)
                {
                    int dieJiaDamage = SeleeSim.VarInt(in s.Cards[playIdx], def, "DieJiaDamage", 8);
                    AttackAll(ref s, ref cold, rules, scratch, playIdx, dieJiaDamage, dieJia);
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
                    SeleeSim.RemovePower(ref s, ref cold, rules, scratch, 0, typeof(LiangZiDieJiaPower));
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(XiaHuaYaoYe),
            ReferencedCards = [typeof(LuoYing)],
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                // XiaHuaYaoYe.cs:33-54: Draw(1) → transform 1..N hand cards into 落英 → DieJia trigger.
                // Selection modeled after vanilla Guards (multi-pick transform) / Begone (single transform).
                Draw(ref s, ref cold, rules, scratch, SeleeSim.VarInt(in s.Cards[playIdx], def, "Cards", 1));
                bool dieJia = SeleeSim.DieJiaStacks(in s, rules) > 0;
                int count = dieJia ? SeleeSim.VarInt(in s.Cards[playIdx], def, "DieJiaTransformCount", 3) : 1;

                if (!scratch.NeedsChoice && s.HandCount > 0)
                {
                    if (!rules.CardDefIdByEntry.TryGetValue(SeleeSim.EntryOf(typeof(LuoYing)), out ushort luoYingDefId))
                        return;

                    int maxPicks = Math.Min(Math.Min(count, s.HandCount), HotLimits.MaxChoicesPerAction);
                    Span<ushort> selectedUids = stackalloc ushort[HotLimits.MaxChoicesPerAction];
                    int selectedCount = 0;
                    scratch.BeginChoiceGroup(HotChoiceGroupFlags.Unordered | HotChoiceGroupFlags.MultiPick);
                    for (int i = 0; i < maxPicks; i++)
                    {
                        // First pick is mandatory (real CardSelectorPrefs min = 1); the rest are optional.
                        byte min = i == 0 ? (byte)1 : (byte)0;
                        if (!HotCombatEngine.RequestChoiceExcluding(ref s, scratch, HotChoiceKind.HandCard, def.DefId, min, (byte)count, selectedUids[..selectedCount], out HotChoiceSelection sel, cold))
                            return; // choice branch pending
                        if (sel.Kind == HotChoiceKind.None || sel.CardUidOrIndex == 0)
                            break;
                        selectedUids[selectedCount++] = sel.CardUidOrIndex;
                    }
                    scratch.EndChoiceGroup();

                    // TransformCardAt equivalent (HotRegentNecro.cs:3032): remove + regenerate at the same pile/offset.
                    for (int i = 0; i < selectedCount && !scratch.NeedsChoice; i++)
                    {
                        int idx = HotCombatEngine.FindCardIndexByUid(in s, HotPileKind.Hand, selectedUids[i]);
                        if (idx < 0)
                            continue;
                        HotPileKind pile = HotPiles.PileOfIndex(in s, idx);
                        int offset = idx - HotPiles.ZoneStart(in s, pile);
                        HotPiles.RemoveCard(ref s, idx);
                        HotCombatEngine.AddGeneratedFixedCard(ref s, ref cold, rules, scratch, luoYingDefId, pile, offset, upgraded: false, createdByPlayer: true);
                    }
                }

                if (dieJia && !scratch.NeedsChoice)
                    SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
            },
        });

        // ================= GongMing attack cards =================

        Add(new SeleeCardRecipe
        {
            CardType = typeof(AnYingHongLiu),
            ReferencedPowers = [typeof(JianBingDongNengPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackAll(ref s, ref cold, rules, scratch, playIdx, CardDamage(in s.Cards[playIdx], def), 2);
                if (SeleeSim.GongMingActive(in s, rules))
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(JianBingDongNengPower), CardMagic(in s.Cards[playIdx], def));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(PianLuoLiuYing),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool gongMing = SeleeSim.GongMingActive(in s, rules);
                int dmg = gongMing
                    ? SeleeSim.VarInt(in s.Cards[playIdx], def, "GongMingDamage", 6)
                    : SeleeSim.VarInt(in s.Cards[playIdx], def, "Damage", 5);
                int hits = gongMing ? 3 : 2;
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, dmg, hits);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(XingRuDaoGe),
            DynamicTargetType = (in CombatHotState s, HotRules rules) =>
                SeleeSim.GongMingActive(in s, rules) ? TargetType.AllEnemies : TargetType.AnyEnemy,
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int dmg = CardDamage(in s.Cards[playIdx], def);
                if (SeleeSim.GongMingActive(in s, rules))
                    AttackAll(ref s, ref cold, rules, scratch, playIdx, dmg, 1);
                else
                    AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, dmg, 1);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(FeiYangDiHen),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, CardDamage(in s.Cards[playIdx], def), 3);
                // ISeleeHook.AfterGongMingTrigger (cost -1 this combat) is handled by the
                // GongMing card listener below.
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(GanLinHuiXiang),
            AfterMoveToResultPile = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int resultIdx) =>
            {
                if (!SeleeSim.GongMingActive(in s, rules))
                    return;
                // Live CardModel.GetResultLocationForCardPlay sends the played card to Hand instead
                // of Discard while 简并动能 is up. The engine already moved it to the discard pile at
                // its back; resultIdx is that instance (identified by UID before the move).
                if ((uint)resultIdx >= (uint)s.TotalCardCount)
                    return;
                ushort defId = s.Cards[resultIdx].CardDefId;
                if (defId == 0 || defId >= rules.Cards.Length)
                    return;
                if (!string.Equals(rules.Cards[defId].Entry, ganLinHuiXiangEntry, StringComparison.Ordinal))
                    return;
                if (s.MaxHandSize != 0 && s.HandCount >= s.MaxHandSize)
                    return; // hand full: live keeps it in the discard pile
                HotPiles.MoveCard(ref s, resultIdx, HotPileKind.Hand, s.HandCount);
            },
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, CardDamage(in s.Cards[playIdx], def), 1);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(YuLuoYingHua),
            ReferencedPowers = [typeof(JianBingDongNengPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackAll(ref s, ref cold, rules, scratch, playIdx, CardDamage(in s.Cards[playIdx], def), 1);
                if (!SeleeSim.HasPower(in s, rules, 0, typeof(XingHuanBaoFaPower)))
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(JianBingDongNengPower), CardMagic(in s.Cards[playIdx], def));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ZuiFaLiangDuanZhiRen),
            ReferencedPowers = [typeof(LiangZiDieJiaPower), typeof(LiangZiTanSuoPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool hadTanSuo = targetEnemySlot >= 0 && targetEnemySlot < s.EnemyCount
                    && SeleeSim.HasPower(in s, rules, (byte)(3 + targetEnemySlot), typeof(LiangZiTanSuoPower));
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, CardDamage(in s.Cards[playIdx], def), 1);
                if (hadTanSuo)
                {
                    HotCombatEngine.GainEnergy(ref s, rules, SeleeSim.VarInt(in s.Cards[playIdx], def, "Energy", 2));
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaPower), CardMagic(in s.Cards[playIdx], def));
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(YongHengDengYuYiShun),
            ReferencedPowers = [typeof(LiangZiDieJiaPower), typeof(LiangZiTanSuoPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int amount = CardMagic(in s.Cards[playIdx], def);
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, CardDamage(in s.Cards[playIdx], def), 1);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaPower), amount);
                ApplyToEnemy(ref s, ref cold, rules, scratch, targetEnemySlot, typeof(LiangZiTanSuoPower), amount);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(DanShengZhongMo),
            ReferencedPowers = [typeof(LiangZiTanSuoPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackAll(ref s, ref cold, rules, scratch, playIdx, CardDamage(in s.Cards[playIdx], def), 1);
                int percent = SeleeSim.VarInt(in s.Cards[playIdx], def, "MaxHpPercent", 10);
                for (int r = 0; r < s.RosterCount; r++)
                {
                    byte slot = s.ActiveEnemyRoster[r];
                    if (!SeleeSim.HasPower(in s, rules, (byte)(3 + slot), typeof(LiangZiTanSuoPower)))
                        continue;
                    int maxHp = s.Enemies[slot].Vital.MaxHp;
                    int dmg = Math.Max(1, maxHp * percent / 100);
                    HotCombatEngine.DealDamageInternal(ref s, ref cold, rules, scratch, dealerSlot: 0, targetSlot: (byte)(3 + slot), baseDamage: dmg, isPoweredAttack: false, isUnblockable: false, cardIdx: playIdx, cardDefId: def.DefId);
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(SuHuiHaiYuDeYaoLan),
            ReferencedPowers = [typeof(JianBingDongNengPower), typeof(XingHuanBaoFaPower), typeof(XingHuanNengJiPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                AttackAll(ref s, ref cold, rules, scratch, playIdx, CardDamage(in s.Cards[playIdx], def), 1);
                int dongNeng = SeleeSim.DongNengStacks(in s, rules);
                SeleeSim.RemovePower(ref s, ref cold, rules, scratch, 0, typeof(XingHuanBaoFaPower));
                if (dongNeng > 0)
                {
                    SeleeSim.GongMingTrigger(ref s, ref cold, rules, scratch, playIdx, fromAttackCard: true);
                    int per = SeleeSim.VarInt(in s.Cards[playIdx], def, "NengJiPerDongNeng", 10);
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanNengJiPower), per * dongNeng);
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(WanLingShengXi),
            ReferencedPowers = [typeof(YuHePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int extra = SeleeSim.VarInt(in s.Cards[playIdx], def, "ExtraDamage", 3);
                int yuhe = SeleeSim.PowerAmount(in s, rules, 0, typeof(YuHePower));
                AttackAll(ref s, ref cold, rules, scratch, playIdx, extra * yuhe, 1);
                SeleeSim.RemovePower(ref s, ref cold, rules, scratch, 0, typeof(YuHePower));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(AnChao),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                LoseHp(ref s, ref cold, rules, scratch, playIdx, def, "HpLoss", 2);
                int hits = SeleeSim.VarInt(in s.Cards[playIdx], def, "HitCount", 5);
                AttackRandom(ref s, ref cold, rules, scratch, playIdx, CardDamage(in s.Cards[playIdx], def), hits);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(HunLingYueDong),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                // HunLingYueDong.cs:20-23: damage = CalculationBase + ExtraDamage × (number of
                // DamageReceivedEntry events with UnblockedDamage > 0 against the owner this combat).
                // The solver tracks exactly that in s.HistoryUnblockedHitsReceived (incremented in
                // DealDamageInternal for player-side unblocked hits — same as vanilla TearAsunder).
                int times = s.HistoryUnblockedHitsReceived;
                int dmg = SeleeSim.VarInt(in s.Cards[playIdx], def, "CalculationBase", 6)
                    + SeleeSim.VarInt(in s.Cards[playIdx], def, "ExtraDamage", 3) * times;
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, dmg, 1);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(TianZhuiDeXingHui),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                // TianZhuiDeXingHui.cs:22-37: random-target attack for Damage × HitCount, then BOTH
                // variables grow by Increase for the rest of the combat (AfterDowngraded restores them).
                // Growth modeled exactly like vanilla Rampage (HotCombatEngine.Cards.Core.cs:860-872):
                // per-instance var deltas on the played card. Var0Index = Damage (stamped via
                // vars=Damage=...), Var1Index = HitCount (the fallback fill in ExtractCardScalars
                // assigns it) so both deltas participate in the continuation fingerprint.
                ref HotCard played = ref s.Cards[playIdx];
                int dmg = CardDamage(in played, def);                                   // includes Var0Delta
                int hits = def.GetHits(played.UpgradeLevel) + played.Var1Delta;         // GetHits ignores var deltas
                AttackRandom(ref s, ref cold, rules, scratch, playIdx, dmg, hits);

                int inc = SeleeSim.VarInt(in played, def, "Increase", 1);
                if (inc != 0)
                {
                    ushort uid = played.CardUid;
                    int curIdx = HotCombatEngine.RefreshCardIdxByUid(in s, playIdx, uid);
                    if (curIdx >= 0)
                    {
                        s.Cards[curIdx].Var0Delta = (short)(s.Cards[curIdx].Var0Delta + inc);
                        s.Cards[curIdx].Var1Delta = (short)(s.Cards[curIdx].Var1Delta + inc);
                    }
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(RuXiYuJingRunBuChuo),
            ReferencedPowers = [typeof(YuHePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int yuhePer = SeleeSim.VarInt(in s.Cards[playIdx], def, "YuHePower", 2);

                // Exhaust every non-Attack card currently in hand, in exact live hand order
                // (RuXiYuJingRunBuChuo.cs:26-34 iterates PileType.Hand.GetPile(Owner).Cards and calls
                // CardCmd.Exhaust one by one, so the Exhaust pile receives the cards front-to-back).
                // Walking the hand forwards and NOT advancing the index after each removal keeps the
                // same order; the previous back-to-front walk reversed the Exhaust pile contents and
                // broke the cross-turn continuation fingerprint (STATE_DIFF field=X[1..4]).
                int exhausted = 0;
                for (int i = 0; i < s.HandCount; )
                {
                    ushort cid = s.Cards[i].CardDefId;
                    if (cid == 0 || cid >= rules.Cards.Length || rules.Cards[cid].Type == CardType.Attack)
                    {
                        i++;
                        continue;
                    }

                    int handBefore = s.HandCount;
                    HotCombatEngine.ExhaustCard(ref s, ref cold, rules, scratch, i, causedByEthereal: false);
                    if (s.HandCount >= handBefore)
                    {
                        // Exhaust vetoed (combat already ending) — nothing more will leave the hand.
                        break;
                    }
                    exhausted++;
                }

                if (exhausted > 0)
                {
                    AttackRandom(ref s, ref cold, rules, scratch, playIdx, CardDamage(in s.Cards[playIdx], def), exhausted);
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), yuhePer * exhausted);
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(RuZhaoLuXiaoSanYuChenXi),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                // RuZhaoLuXiaoSanYuChenXi.cs:23-51: self HP loss → attack all → if any enemy died:
                // heal the HP loss, then AfterCardPlayed auto-plays this card again (CardCmd.AutoPlay).
                // Kill detection modeled after vanilla Sunder (alive-before vs alive-after); the replay
                // after vanilla BeatDown's discard autoplay primitive (AutoPlayCard), which the solver
                // models as free (matching CardCmd.AutoPlay semantics).
                int aliveBefore = 0;
                for (int r = 0; r < s.RosterCount; r++)
                {
                    if ((s.Enemies[s.ActiveEnemyRoster[r]].Vital.Flags & HotCreatureFlags.Alive) != 0)
                        aliveBefore++;
                }
                LoseHp(ref s, ref cold, rules, scratch, playIdx, def, "HpLoss", 6);
                AttackAll(ref s, ref cold, rules, scratch, playIdx, CardDamage(in s.Cards[playIdx], def), 1);
                int aliveAfter = 0;
                for (int r = 0; r < s.RosterCount; r++)
                {
                    if ((s.Enemies[s.ActiveEnemyRoster[r]].Vital.Flags & HotCreatureFlags.Alive) != 0)
                        aliveAfter++;
                }
                bool killed = aliveAfter < aliveBefore;
                if (killed)
                    HealSelf(ref s, rules, SeleeSim.VarInt(in s.Cards[playIdx], def, "Heal", 6));

                // Replay: CardCmd.AutoPlay(self, cardPlay.Target) — the card is still in the Play pile
                // at this point; AutoPlayCard's alreadyInPlay path re-executes the full play lifecycle.
                if (killed && !HotCombatEngine.IsOverOrEnding(in s))
                    HotCombatEngine.AutoPlayCard(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot: -1, forceExhaust: false);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ZhanFang),
            ReferencedPowers = [typeof(XingHuanNengJiPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int x = Math.Max(0, energySpent);
                AttackRandom(ref s, ref cold, rules, scratch, playIdx, CardDamage(in s.Cards[playIdx], def), x);
                int per = SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanPerX", 10);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanNengJiPower), per * x);
            },
        });

        // ================= Skills =================

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ChenRuHaiDi),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                GainBlock(ref s, ref cold, rules, scratch, playIdx, CardBlock(in s.Cards[playIdx], def));
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiDieJiaPower", 3));
                ApplyVanillaSelf(ref s, ref cold, rules, scratch, HotPowerId.WeakPower, SeleeSim.VarInt(in s.Cards[playIdx], def, "WeakPower", 2));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(DianShuiJingLian),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiDieJiaPower", 2));
                Draw(ref s, ref cold, rules, scratch, SeleeSim.VarInt(in s.Cards[playIdx], def, "Cards", 2));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(LiZiBoDong),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                LoseHp(ref s, ref cold, rules, scratch, playIdx, def, "HpLoss", 3);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiDieJiaPower", 1));
                Draw(ref s, ref cold, rules, scratch, SeleeSim.VarInt(in s.Cards[playIdx], def, "Cards", 2));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(BaiHuaShouHu),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                LoseHp(ref s, ref cold, rules, scratch, playIdx, def, "HpLoss", 2);
                GainBlock(ref s, ref cold, rules, scratch, playIdx, CardBlock(in s.Cards[playIdx], def));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(GanHaiZhiLing),
            ReferencedPowers = [typeof(YuHePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), CardMagic(in s.Cards[playIdx], def)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(DuYuXinSheng),
            ReferencedPowers = [typeof(YuHePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), CardMagic(in s.Cards[playIdx], def)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(JiJiuXunLian),
            ReferencedPowers = [typeof(YuHePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                // JiJiuXunLian.cs:30-37: block, then 愈合 only on the FIRST play of this card this turn
                // (real check: History.CardPlaysFinished for this instance this turn). Modeled after
                // vanilla Fetch: the FetchPlayedThisTurn flag is set when the play finishes, cleared at
                // turn end (HotCombatEngine.Turn.cs) and participates in the continuation fingerprint.
                ushort uid = s.Cards[playIdx].CardUid;
                bool firstThisTurn = (s.Cards[playIdx].Flags & HotCardFlags.FetchPlayedThisTurn) == 0;

                GainBlock(ref s, ref cold, rules, scratch, playIdx, CardBlock(in s.Cards[playIdx], def));
                if (firstThisTurn)
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), SeleeSim.VarInt(in s.Cards[playIdx], def, "YuHePower", 2));

                // Mirror RecordCardPlayFinished: flag set after the play's effects complete.
                int curIdx = HotCombatEngine.FindCardIndexByUid(in s, HotPileKind.Play, uid);
                if (curIdx >= 0)
                    s.Cards[curIdx].Flags |= HotCardFlags.FetchPlayedThisTurn;
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(LuoYingXuanWu),
            ReferencedCards = [typeof(LuoYing)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                GainBlock(ref s, ref cold, rules, scratch, playIdx, CardBlock(in s.Cards[playIdx], def));
                int count = SeleeSim.VarInt(in s.Cards[playIdx], def, "LuoYingCount", 1);
                for (int i = 0; i < count; i++)
                    AddCard(ref s, ref cold, rules, scratch, typeof(LuoYing), HotPileKind.Hand, random: false);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(NingXiJuXing),
            ReferencedPowers = [typeof(XingHuanNengJiNextTurnPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                GainBlock(ref s, ref cold, rules, scratch, playIdx, CardBlock(in s.Cards[playIdx], def));
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanNengJiNextTurnPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanNengJiNextTurnPower", 15));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(HaiYongShengXi),
            ReferencedPowers = [typeof(XingHuanNengJiPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanNengJiPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanNengJiPower", 20));
                Draw(ref s, ref cold, rules, scratch, SeleeSim.VarInt(in s.Cards[playIdx], def, "Cards", 2));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(XingHuanXiJi),
            ReferencedPowers = [typeof(XingHuanNengJiPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanNengJiPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanNengJiPower", 30)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(RuFeiNiaoLveDongFengYi),
            ReferencedPowers = [typeof(XingHuanNengJiPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanNengJiPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanNengJiPower", 50));
                Draw(ref s, ref cold, rules, scratch, SeleeSim.VarInt(in s.Cards[playIdx], def, "Cards", 3));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(RuWanXinMiYinGuiTu),
            ReferencedPowers = [typeof(XingHuanBaoFaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanBaoFaPower), XingHuanBaoFaPower.BaseDurationTurn),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(SuiChuanXiaoYing),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                LoseHp(ref s, ref cold, rules, scratch, playIdx, def, "HpLoss", 3);
                Draw(ref s, ref cold, rules, scratch, SeleeSim.VarInt(in s.Cards[playIdx], def, "Cards", 2));
                ApplyVanillaSelf(ref s, ref cold, rules, scratch, HotPowerId.DrawCardsNextTurnPower, SeleeSim.VarInt(in s.Cards[playIdx], def, "NextTurnDraw", 1));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(HuanHaiShaoNv),
            ReferencedPowers = [typeof(LiangZiDieJiaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiDieJiaPower", 1));
                ApplyVanillaSelf(ref s, ref cold, rules, scratch, HotPowerId.EnergyNextTurnPower, SeleeSim.VarInt(in s.Cards[playIdx], def, "Energy", 2));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(JingDaiPianFei),
            ReferencedPowers = [typeof(XingHuanNengJiNextTurnPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                // JingDaiPianFei.cs:27-43: apply 星环能级(下回合) + 能量(下回合) → select 0..RetainCount
                // hand cards (filter: !ShouldRetainThisTurn) → CardCmd.ApplySingleTurnRetain.
                // Selection modeled after vanilla Guards/Snap (HandCard multi-pick): the solver's
                // choice machinery branches over picks, filtered to cards that do not already retain
                // this turn. The outcome is HotCardFlags.SingleTurnRetain, which the engine's hand
                // flush checks at EndPlayerTurn and clears in RunPlayerCardsEndOfTurnCleanup.
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanNengJiNextTurnPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanNengJiNextTurnPower", 30));
                ApplyVanillaSelf(ref s, ref cold, rules, scratch, HotPowerId.EnergyNextTurnPower, SeleeSim.VarInt(in s.Cards[playIdx], def, "Energy", 2));

                int retainCount = SeleeSim.VarInt(in s.Cards[playIdx], def, "RetainCount", 1);
                if (scratch.NeedsChoice || retainCount <= 0 || s.HandCount == 0)
                    return;

                int maxPicks = Math.Min(Math.Min(retainCount, s.HandCount), HotLimits.MaxChoicesPerAction);
                Span<ushort> selectedUids = stackalloc ushort[HotLimits.MaxChoicesPerAction];
                Span<ushort> eligibleUids = stackalloc ushort[HotLimits.MaxCards];
                int selectedCount = 0;
                scratch.BeginChoiceGroup(HotChoiceGroupFlags.Unordered | HotChoiceGroupFlags.Optional | HotChoiceGroupFlags.MultiPick);
                for (int i = 0; i < maxPicks; i++)
                {
                    // Real filter is !card.ShouldRetainThisTurn (Retain keyword or single-turn retain).
                    int eligibleCount = 0;
                    for (int h = 0; h < s.HandCount; h++)
                    {
                        ref readonly HotCard handCard = ref s.Cards[h];
                        if ((handCard.Flags & HotCardFlags.SingleTurnRetain) != 0
                            || HotCombatEngine.HasEffectiveRetainKeyword(in s, in handCard, rules))
                            continue;
                        if (selectedUids[..selectedCount].IndexOf(handCard.CardUid) >= 0)
                            continue;
                        eligibleUids[eligibleCount++] = handCard.CardUid;
                    }

                    if (eligibleCount == 0)
                        break;

                    if (!HotCombatEngine.RequestChoiceFiltered(ref s, scratch, HotChoiceKind.HandCard, def.DefId, 0, (byte)maxPicks, eligibleUids[..eligibleCount], out HotChoiceSelection sel, cold))
                        return; // choice branch pending
                    if (sel.Kind == HotChoiceKind.None || sel.CardUidOrIndex == 0)
                        break;
                    selectedUids[selectedCount++] = sel.CardUidOrIndex;
                }
                scratch.EndChoiceGroup();

                for (int i = 0; i < selectedCount && !scratch.NeedsChoice; i++)
                {
                    int idx = HotCombatEngine.FindCardIndexByUid(in s, HotPileKind.Hand, selectedUids[i]);
                    if (idx >= 0)
                        s.Cards[idx].Flags |= HotCardFlags.SingleTurnRetain;
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(YinMiXingJi),
            ReferencedPowers = [typeof(LiangZiDieJiaNextTurnPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaNextTurnPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiDieJiaNextTurnPower", 3)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(LiangHaoZuoXi),
            ReferencedPowers = [typeof(YuHePower)],
            CanHealPlayer = true,
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int yuhe = SeleeSim.PowerAmount(in s, rules, 0, typeof(YuHePower));
                if (yuhe > 0)
                    HealSelf(ref s, rules, yuhe * 7 / 10);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(RuJingTingDuanRenYuXin),
            ReferencedPowers = [typeof(YuHePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int yuhe = SeleeSim.PowerAmount(in s, rules, 0, typeof(YuHePower));
                if (yuhe > 0)
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), yuhe);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(QingQuanDiYu),
            ReferencedPowers = [typeof(YuHePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                if (s.HandCount > 0)
                {
                    if (!HotCombatEngine.TrySelectMandatorySingleCard(ref s, rules, scratch, HotPileKind.Hand, HotChoiceKind.HandCard, def.DefId, HotCustomCardId.None, out int idx, cold))
                        return; // choice branch pending
                    if (idx >= 0)
                        HotCombatEngine.ExhaustCard(ref s, ref cold, rules, scratch, idx, causedByEthereal: false);
                }
                if (!scratch.NeedsChoice)
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), SeleeSim.VarInt(in s.Cards[playIdx], def, "YuHePower", 3));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(FuYuGuiChao),
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                // FuYuGuiChao.cs:21-33: select 0..Cards discard cards → cost/star 0 until played →
                // add to the draw pile at a random position. Selection modeled after vanilla Hologram
                // (discard-pile pick); random position mirrors AddGeneratedCardInstance's Shuffle rng.
                int count = SeleeSim.VarInt(in s.Cards[playIdx], def, "Cards", 2);
                if (count <= 0 || s.DiscardCount == 0)
                    return;

                int maxPicks = Math.Min(Math.Min(count, s.DiscardCount), HotLimits.MaxChoicesPerAction);
                Span<ushort> selectedUids = stackalloc ushort[HotLimits.MaxChoicesPerAction];
                int selectedCount = 0;
                scratch.BeginChoiceGroup(HotChoiceGroupFlags.Unordered | HotChoiceGroupFlags.Optional | HotChoiceGroupFlags.MultiPick);
                for (int i = 0; i < maxPicks; i++)
                {
                    if (!HotCombatEngine.RequestChoiceExcluding(ref s, scratch, HotChoiceKind.DiscardPile, def.DefId, 0, (byte)maxPicks, selectedUids[..selectedCount], out HotChoiceSelection sel, cold))
                        return; // choice branch pending
                    if (sel.Kind == HotChoiceKind.None || sel.CardUidOrIndex == 0)
                        break;
                    selectedUids[selectedCount++] = sel.CardUidOrIndex;
                }
                scratch.EndChoiceGroup();

                for (int i = 0; i < selectedCount && !scratch.NeedsChoice; i++)
                {
                    int cardIdx = HotCombatEngine.FindCardIndexByUid(in s, HotPileKind.Discard, selectedUids[i]);
                    if (cardIdx < 0)
                        continue;

                    // card.EnergyCost.SetUntilPlayed(0) → absolute 0 with WhenPlayed expiration.
                    ref HotCard moved = ref s.Cards[cardIdx];
                    HotCostModifiers.AddEnergyModifierExact(ref moved, ref cold, 0, isAbsolute: true,
                        expiration: (int)MegaCrit.Sts2.Core.Entities.Cards.LocalCostModifierExpiration.WhenPlayed, isReduceOnly: false);
                    HotCostModifiers.AddTempStarCost(ref moved, ref cold, 0, clearsWhenTurnEnds: false, clearsWhenCardIsPlayed: true);

                    // CardPileCmd.Add(card, Draw, CardPilePosition.Random) → random insert offset.
                    int randOffset = HotRng.NextInt(ref s.Rng[(int)HotRngStream.Shuffle], s.DrawCount + 1);
                    HotPiles.MoveCard(ref s, cardIdx, HotPileKind.Draw, randOffset);
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(WeiGuangMengXin),
            ReferencedPowers = [typeof(YuHePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int x = Math.Max(0, energySpent);
                int yuhePer = SeleeSim.VarInt(in s.Cards[playIdx], def, "YuHeMultiplier", 3);
                int weakBase = SeleeSim.VarInt(in s.Cards[playIdx], def, "WeakBase", 0);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), yuhePer * x);
                ApplyVanillaToAllEnemies(ref s, ref cold, rules, scratch, HotPowerId.WeakPower, x + weakBase);
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ZhuaBuYaYa),
            ReferencedPowers = [typeof(YuHePower), typeof(ZhuaBuYaYaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                bool intendsAttack = false;
                if (targetEnemySlot >= 0 && targetEnemySlot < s.EnemyCount)
                {
                    short nodeId = s.Enemies[targetEnemySlot].CurrentMoveNode;
                    HotMonsterMachine? machine = rules.GetMonsterMachine(s.Enemies[targetEnemySlot].MonsterDefId);
                    if (machine != null && nodeId >= 0 && nodeId < machine.Nodes.Length)
                    {
                        HotMonsterNode node = machine.Nodes[nodeId];
                        intendsAttack = node.Repeats > 0 || node.Attacks is { Length: > 0 };
                    }
                }

                int yuhe = SeleeSim.VarInt(in s.Cards[playIdx], def, "YuHePower", 5);
                int strengthLoss = SeleeSim.VarInt(in s.Cards[playIdx], def, "StrengthLoss", 4);
                if (intendsAttack)
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), yuhe);

                // ZhuaBuYaYa.cs:32-38：愈合与力量削减都在"目标意图攻击"分支内，不攻击时什么都不做。
                if (intendsAttack && targetEnemySlot >= 0 && targetEnemySlot < s.EnemyCount)
                {
                    byte targetSlot = (byte)(3 + targetEnemySlot);
                    // ZhuaBuYaYaPower 在实机是 BaseLib 的 CustomTemporaryPowerModel（InvertInternalPowerAmount）：
                    // PowerCmd.Apply 先结算 Artifact（ModifyPowerAmountReceived），被零化后才走 BeforeApplied，
                    // 而 -Strength 正发生在 BeforeApplied 里 → Artifact 挡下时力量损失也必须一起跳过。
                    // 因此这里必须"先应用临时力量壳、成功后再扣力量"，绝不能反过来：
                    // 反序会让一次 抓步鸭鸭 消耗两层 Artifact，把本应被 Artifact 吸收的后续 debuff
                    // （如 落英 的量子探索）放进来，导致后续回合敌人伤害被低估（预测格挡偏高）。
                    int applied = ApplyToEnemy(ref s, ref cold, rules, scratch, targetEnemySlot, typeof(ZhuaBuYaYaPower), strengthLoss);
                    if (applied <= 0)
                        return;
                    // 实机 BaseLib CustomTemporaryPowerModel.BeforeApplied 用的是"经过遗物修正后"的层数
                    // （不安之灯把 debuff 翻倍时 4→8 会一起把内部力量损失翻倍），所以这里必须用
                    // ApplyPower 返回的实际增量，而不是卡面基础值。
                    // isCardSource:false —— 内部这一刀不能再被 不安之灯 翻倍一次：
                    // UnsettlingLamp.HasDoubledTemporaryPowerSource 会跳过"已翻倍临时力量壳的内部 debuff"。
                    SeleeSim.ApplyVanillaPower(ref s, ref cold, rules, scratch, targetSlot, HotPowerId.StrengthPower, -applied, isCardSource: false);
                    int idx = SeleeSim.FindLastPowerIndex(in s, targetSlot, SeleeSim.PowerDefId(rules, typeof(ZhuaBuYaYaPower)));
                    if (idx >= 0)
                        s.Powers[idx].Aux0 = s.Powers[idx].Amount; // 累计的临时力量，敌人回合结束时一次性归还
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(XiaoGeLuYing),
            ReferencedPowers = [typeof(XiaoGeLuYingPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplyToEnemy(ref s, ref cold, rules, scratch, targetEnemySlot, typeof(XiaoGeLuYingPower), CardMagic(in s.Cards[playIdx], def)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(TianChengBengLuoZhiKe),
            ReferencedPowers = [typeof(LiangZiTanSuoPower), typeof(TianChengBengLuoZhiKePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                ApplyToEnemy(ref s, ref cold, rules, scratch, targetEnemySlot, typeof(LiangZiTanSuoPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiTanSuoPower", 2));
                ApplyToEnemy(ref s, ref cold, rules, scratch, targetEnemySlot, typeof(TianChengBengLuoZhiKePower), SeleeSim.VarInt(in s.Cards[playIdx], def, "TianChengBengLuoZhiKePower", 1));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(LuoYing),
            ReferencedPowers = [typeof(LiangZiTanSuoPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplyToEnemy(ref s, ref cold, rules, scratch, targetEnemySlot, typeof(LiangZiTanSuoPower), CardMagic(in s.Cards[playIdx], def)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(X10ShiYan),
            ReferencedPowers = [typeof(LiangZiDieJiaPower), typeof(X10ShiYanPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                // X10ShiYan.cs:30-43: apply 叠加 → select 0..Cards from the draw pile → AutoPlay each → apply X-10 debuff.
                // Selection modeled after vanilla Wish (TrySelect from draw pile); autoplay after vanilla Catastrophe/BeatDown (AutoPlayCard).
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiDieJiaPower", 2));

                int maxPicks = SeleeSim.VarInt(in s.Cards[playIdx], def, "Cards", 2);
                if (maxPicks > 0 && s.DrawCount > 0)
                {
                    Span<ushort> selectedUids = stackalloc ushort[HotLimits.MaxChoicesPerAction];
                    int selectedCount = 0;
                    int picks = Math.Min(maxPicks, HotLimits.MaxChoicesPerAction);
                    scratch.BeginChoiceGroup(HotChoiceGroupFlags.Unordered | HotChoiceGroupFlags.Optional | HotChoiceGroupFlags.MultiPick);
                    for (int i = 0; i < picks; i++)
                    {
                        if (!HotCombatEngine.RequestChoiceExcluding(ref s, scratch, HotChoiceKind.DrawPile, def.DefId, 0, (byte)picks, selectedUids[..selectedCount], out HotChoiceSelection sel, cold))
                            return; // choice branch pending
                        if (sel.Kind == HotChoiceKind.None || sel.CardUidOrIndex == 0)
                            break;
                        selectedUids[selectedCount++] = sel.CardUidOrIndex;
                    }
                    scratch.EndChoiceGroup();

                    for (int i = 0; i < selectedCount && !scratch.NeedsChoice; i++)
                    {
                        int idx = HotCombatEngine.FindCardIndexByUid(in s, HotPileKind.Draw, selectedUids[i]);
                        if (idx >= 0)
                            HotCombatEngine.AutoPlayCard(ref s, ref cold, rules, scratch, idx, targetEnemySlot: -1, forceExhaust: false);
                    }
                }

                if (!scratch.NeedsChoice)
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(X10ShiYanPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "X10ShiYanPower", 1));
            },
        });

        // ================= Power cards =================

        Add(new SeleeCardRecipe
        {
            CardType = typeof(BaiHuaLingYu),
            ReferencedPowers = [typeof(BaiHuaLingYuPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(BaiHuaLingYuPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "BaiHuaLingYuPower", 1)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(BaiHuaYuXue),
            ReferencedPowers = [typeof(BaiHuaYuXuePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(BaiHuaYuXuePower), SeleeSim.VarInt(in s.Cards[playIdx], def, "BaiHuaYuXuePower", 3)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(BaiZhouDengYuHeiYe),
            ReferencedPowers = [typeof(BaiZhouDengYuHeiYePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(BaiZhouDengYuHeiYePower), SeleeSim.VarInt(in s.Cards[playIdx], def, "BaiZhouDengYuHeiYePower", 1)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ChengYong),
            ReferencedPowers = [typeof(XingHuanNengJiPower), typeof(JianBingDongNengPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                LoseHp(ref s, ref cold, rules, scratch, playIdx, def, "HpLoss", 3);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanNengJiPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanNengJiPower", 20));
                ApplySelf(ref s, ref cold, rules, scratch, typeof(JianBingDongNengPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "JianBingDongNengPower", 1));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ChuXingXinYa),
            ReferencedPowers = [typeof(LiangZiDieJiaPower), typeof(YuHePower), typeof(XingHuanNengJiPower), typeof(ChuXingXinYaPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiDieJiaPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiDieJiaPower", 3));
                HotCombatEngine.GainEnergy(ref s, rules, SeleeSim.VarInt(in s.Cards[playIdx], def, "Energy", 2));
                ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), SeleeSim.VarInt(in s.Cards[playIdx], def, "YuHePower", 10));
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanNengJiPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanNengJiPower", 30));
                ApplySelf(ref s, ref cold, rules, scratch, typeof(ChuXingXinYaPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "ChuXingXinYaPower", 2));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(CunZaiPaoYing),
            ReferencedPowers = [typeof(CunZaiPaoYingPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(CunZaiPaoYingPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "CunZaiPaoYingPower", 5)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(DiaoLingZhiWeiShengKai),
            ReferencedPowers = [typeof(YuHePower), typeof(DiaoLingZhiWeiShengKaiPower)],
            CanHealPlayer = true,
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                LoseHp(ref s, ref cold, rules, scratch, playIdx, def, "HpLoss", 6);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), SeleeSim.VarInt(in s.Cards[playIdx], def, "YuHePower", 6));
                ApplySelf(ref s, ref cold, rules, scratch, typeof(DiaoLingZhiWeiShengKaiPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "DiaoLingZhiWeiShengKaiPower", 8));
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(FenYangFengLingDeYaoYue),
            ReferencedPowers = [typeof(FenYangFengLingDeYaoYuePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                ApplySelf(ref s, ref cold, rules, scratch, typeof(FenYangFengLingDeYaoYuePower), SeleeSim.VarInt(in s.Cards[playIdx], def, "FenYangFengLingDeYaoYuePower", 1));
                int idx = SeleeSim.FindLastPowerIndex(in s, 0, SeleeSim.PowerDefId(rules, typeof(FenYangFengLingDeYaoYuePower)));
                if (idx >= 0)
                {
                    // 实机 OnPlay 把卡面 Energy/Cards 写进能力变量（可被升级改变），配方必须同步，
                    // 否则升级版会少给 1 能量。值走 Aux0/Aux1（见 SeleePowerRuntimeVar）。
                    s.Powers[idx].Aux0 = SeleeSim.VarInt(in s.Cards[playIdx], def, "Energy", 2);
                    s.Powers[idx].Aux1 = SeleeSim.VarInt(in s.Cards[playIdx], def, "Cards", 2);
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(HengChangShiYuan),
            ReferencedPowers = [typeof(HengChangShiYuanPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int amount = SeleeSim.VarInt(in s.Cards[playIdx], def, "HengChangShiYuanPower", 3);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(HengChangShiYuanPower), amount);
                int idx = SeleeSim.FindLastPowerIndex(in s, 0, SeleeSim.PowerDefId(rules, typeof(HengChangShiYuanPower)));
                if (idx >= 0)
                {
                    s.Powers[idx].Aux0 = amount;
                    s.Powers[idx].Aux1 = amount;
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(LiangZiBuQueDingXing),
            ReferencedPowers = [typeof(LiangZiBuQueDingXingPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiBuQueDingXingPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiBuQueDingXingPower", 3)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(LiangZiQuTi),
            ReferencedPowers = [typeof(LiangZiQuTiPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiQuTiPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiQuTiPower", 4)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(LiangZiXingTai),
            ReferencedPowers = [typeof(LiangZiXingTaiPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LiangZiXingTaiPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "LiangZiXingTaiPower", 2)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(LianLiXing),
            ReferencedPowers = [typeof(LianLiXingPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int amount = SeleeSim.VarInt(in s.Cards[playIdx], def, "LianLiXingPower", 1);
                int baoFaBlock = SeleeSim.VarInt(in s.Cards[playIdx], def, "BaoFaBlock", 2);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LianLiXingPower), amount);
                int idx = SeleeSim.FindLastPowerIndex(in s, 0, SeleeSim.PowerDefId(rules, typeof(LianLiXingPower)));
                if (idx >= 0)
                    // 实机是 power.DynamicVars["BaoFaBlock"].BaseValue += BaoFaBlock（每张牌累加），
                    // 这里承载在同一技能的 Aux0 上，必须同样累加而不是覆盖。
                    s.Powers[idx].Aux0 += baoFaBlock;
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(LingYuMuXin),
            ReferencedPowers = [typeof(LingYuMuXinPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int triggerCount = SeleeSim.VarInt(in s.Cards[playIdx], def, "TriggerCount", 4);
                int nengJi = SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanNengJi", 10);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(LingYuMuXinPower), triggerCount);
                int idx = SeleeSim.FindLastPowerIndex(in s, 0, SeleeSim.PowerDefId(rules, typeof(LingYuMuXinPower)));
                if (idx >= 0)
                    s.Powers[idx].Aux0 = nengJi;
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(QiQuanSuiHai),
            ReferencedPowers = [typeof(QiQuanSuiHaiPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int amount = SeleeSim.VarInt(in s.Cards[playIdx], def, "QiQuanSuiHaiPower", 7);
                int damageAdd = SeleeSim.VarInt(in s.Cards[playIdx], def, "DamageAdd", 2);
                int lastDamageAdd = SeleeSim.VarInt(in s.Cards[playIdx], def, "LastDamageAdd", 10);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(QiQuanSuiHaiPower), amount);
                int idx = SeleeSim.FindLastPowerIndex(in s, 0, SeleeSim.PowerDefId(rules, typeof(QiQuanSuiHaiPower)));
                if (idx >= 0)
                {
                    s.Powers[idx].Aux0 = damageAdd;
                    s.Powers[idx].Aux1 = lastDamageAdd;
                }
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(RenShu),
            ReferencedPowers = [typeof(RenShuPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(RenShuPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "RenShuPower", 3)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ShenHaiDeHuanMeng),
            ReferencedPowers = [typeof(ShenHaiDeHuanMengPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(ShenHaiDeHuanMengPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "ShenHaiDeHuanMengPower", 8)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ShiZhongRuYi),
            ReferencedPowers = [typeof(ShiZhongRuYiPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(ShiZhongRuYiPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "ShiZhongRuYiPower", 3)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(XingHuanYingYu),
            ReferencedPowers = [typeof(XingHuanYingYuPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XingHuanYingYuPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "XingHuanYingYuPower", 25)),
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(ShengKaiBuJuDiaoLing),
            ReferencedPowers = [typeof(ShengKaiBuJuDiaoLingPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int x = Math.Max(0, energySpent);
                int drawCount = x >= 4 ? 2 : x >= 2 ? 1 : 0;
                ApplySelf(ref s, ref cold, rules, scratch, typeof(ShengKaiBuJuDiaoLingPower), x);
                int idx = SeleeSim.FindLastPowerIndex(in s, 0, SeleeSim.PowerDefId(rules, typeof(ShengKaiBuJuDiaoLingPower)));
                if (idx >= 0)
                    // 实机是 power.DynamicVars["DrawCount"].BaseValue += drawCount（多次打出累加），
                    // 这里承载在同一技能的 Aux0 上，必须同样累加而不是覆盖。
                    s.Powers[idx].Aux0 += drawCount;
            },
        });

        Add(new SeleeCardRecipe
        {
            CardType = typeof(XueDingEDeXiEr),
            ReferencedPowers = [typeof(XueDingEDeXiErPower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int amount = SeleeSim.VarInt(in s.Cards[playIdx], def, "XueDingEDeXiErPower", 4);
                ApplySelf(ref s, ref cold, rules, scratch, typeof(XueDingEDeXiErPower), amount);
                int idx = SeleeSim.FindLastPowerIndex(in s, 0, SeleeSim.PowerDefId(rules, typeof(XueDingEDeXiErPower)));
                if (idx >= 0)
                {
                    s.Powers[idx].Aux0 = amount;
                    s.Powers[idx].Aux1 = amount;
                }
            },
        });

        // YuHeDaJi (愈合打击): heals based on the unblocked damage of its own attack.
        Add(new SeleeCardRecipe
        {
            CardType = typeof(YuHeDaJi),
            ReferencedPowers = [typeof(YuHePower)],
            Effect = (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
            {
                int dmg = CardDamage(in s.Cards[playIdx], def);
                int percent = SeleeSim.VarInt(in s.Cards[playIdx], def, "HealPercent", 50);
                int enemyBlock = targetEnemySlot >= 0 && targetEnemySlot < s.EnemyCount
                    ? s.Enemies[targetEnemySlot].Vital.Block
                    : 0;
                int expectedUnblocked = Math.Max(0, dmg - enemyBlock);
                AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, dmg, 1);
                if (expectedUnblocked > 0 && !HotCombatEngine.IsOverOrEnding(in s))
                    ApplySelf(ref s, ref cold, rules, scratch, typeof(YuHePower), expectedUnblocked * percent / 100);
            },
        });

        // Card listeners registered for the keyword events.
        dieWuEntry = SeleeSim.EntryOf(typeof(DieWu));
        feiYangDiHenEntry = SeleeSim.EntryOf(typeof(FeiYangDiHen));
        ganLinHuiXiangEntry = SeleeSim.EntryOf(typeof(GanLinHuiXiang));
        xingRuDaoGeEntry = SeleeSim.EntryOf(typeof(XingRuDaoGe));
    }

    private static void Register(SeleeCardRecipe recipe)
    {
        ByType[recipe.CardType] = recipe;
        ByEntry[SeleeSim.EntryOf(recipe.CardType)] = recipe;
    }

    /// <summary>All Selee power types referenced by any card recipe (for pre-registration).</summary>
    public static IEnumerable<Type> ReferencedPowerTypes()
    {
        HashSet<Type> seen = [];
        foreach (SeleeCardRecipe recipe in ByType.Values)
        {
            foreach (Type t in recipe.ReferencedPowers)
            {
                if (seen.Add(t))
                    yield return t;
            }
        }
    }

    /// <summary>All Selee card types referenced by any card recipe (generated cards, e.g. LuoYing).</summary>
    public static IEnumerable<Type> ReferencedCardTypes()
    {
        HashSet<Type> seen = [];
        foreach (SeleeCardRecipe recipe in ByType.Values)
        {
            foreach (Type t in recipe.ReferencedCards)
            {
                if (seen.Add(t))
                    yield return t;
            }
        }
    }

    /// <summary>All Selee card types with a registered simulation recipe.</summary>
    public static IEnumerable<Type> AllCardTypes() => ByType.Keys;

    // ========================================================================
    // Card listeners for the ISeleeHook events
    // ========================================================================

    /// <summary>DieWu: returns itself to hand whenever it is outside the hand when a DieJia trigger fires.</summary>
    public static void OnDieJiaTriggerCards(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        int triggerCardIdx)
    {
        if (dieWuEntry.Length == 0)
            return;
        ushort dieWuDef = 0;
        if (!rules.CardDefIdByEntry.TryGetValue(dieWuEntry, out dieWuDef))
            return;

        for (int i = s.TotalCardCount - 1; i >= 0; i--)
        {
            if (s.Cards[i].CardDefId != dieWuDef)
                continue;
            if (HotPiles.PileOfIndex(in s, i) == HotPileKind.Hand)
                continue;
            if (s.HandCount >= s.MaxHandSize && s.MaxHandSize > 0)
                continue;
            HotPiles.MoveCard(ref s, i, HotPileKind.Hand, s.HandCount);
        }
    }

    /// <summary>FeiYangDiHen: costs 1 less this combat per GongMing trigger.</summary>
    public static void OnGongMingTriggerCards(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        int triggerCardIdx)
    {
        if (feiYangDiHenEntry.Length == 0)
            return;
        if (!rules.CardDefIdByEntry.TryGetValue(feiYangDiHenEntry, out ushort feiDef))
            return;

        for (int i = 0; i < s.TotalCardCount; i++)
        {
            if (s.Cards[i].CardDefId == feiDef)
                HotCombatEngine.CostAddThisCombat(ref s.Cards[i], ref cold, -1, reduceOnly: true);
        }
    }

    // ========================================================================
    // Shared action helpers
    // ========================================================================

    private static void AttackSingle(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int playIdx, int targetEnemySlot, int dmg, int hits)
        => HotCombatEngine.ExecuteSingleTargetAttack(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, dmg, hits, powered: true);

    private static void AttackAll(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int playIdx, int dmg, int hits)
        => HotCombatEngine.ExecuteAllEnemiesAttack(ref s, ref cold, rules, scratch, playIdx, dmg, hits, powered: true);

    private static void AttackRandom(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int playIdx, int dmg, int hits)
        => HotCombatEngine.ExecuteRandomEnemiesAttack(ref s, ref cold, rules, scratch, playIdx, dmg, hits, powered: true);

    private static void GainBlock(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int playIdx, int amount)
    {
        if (amount <= 0)
            return;
        ushort defId = (ushort)(playIdx >= 0 && playIdx < s.TotalCardCount ? s.Cards[playIdx].CardDefId : 0);
        HotCombatEngine.GainBlockInternal(ref s, ref cold, rules, scratch, targetSlot: 0, baseAmount: amount, isCardBlock: true, cardIdx: playIdx, cardDefId: defId);
    }

    private static void Draw(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int count)
    {
        if (count > 0)
            HotCombatEngine.DrawCards(ref s, ref cold, rules, scratch, count, fromHandDraw: false);
    }

    private static void LoseHp(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int playIdx, HotCardDef def, string varName, int fallback)
    {
        int amount = SeleeSim.VarInt(in s.Cards[playIdx], def, varName, fallback);
        if (amount > 0)
            HotCombatEngine.DealDamageInternal(ref s, ref cold, rules, scratch, dealerSlot: 0, targetSlot: 0, baseDamage: amount, isPoweredAttack: false, isUnblockable: true, cardIdx: playIdx, cardDefId: def.DefId);
    }

    private static void HealSelf(ref CombatHotState s, HotRules rules, int amount)
    {
        if (amount > 0)
            HotCombatEngine.HealCreature(ref s, 0, amount);
    }

    private static int ApplySelf(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, Type powerType, int amount)
        => SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, 0, powerType, amount);

    private static int ApplyToEnemy(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, int targetEnemySlot, Type powerType, int amount)
    {
        if ((uint)targetEnemySlot >= (uint)s.EnemyCount)
            return 0;
        return SeleeSim.ApplySeleePower(ref s, ref cold, rules, scratch, (byte)(3 + targetEnemySlot), powerType, amount);
    }

    private static void ApplyVanilla(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, byte ownerSlot, HotPowerId powerId, int amount)
        => SeleeSim.ApplyVanillaPower(ref s, ref cold, rules, scratch, ownerSlot, powerId, amount);

    private static void ApplyVanillaSelf(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotPowerId powerId, int amount)
        => ApplyVanilla(ref s, ref cold, rules, scratch, 0, powerId, amount);

    private static void ApplyVanillaToAllEnemies(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotPowerId powerId, int amount)
        => SeleeSim.ApplyVanillaPowerToAllEnemies(ref s, ref cold, rules, scratch, powerId, amount);

    private static void AddCard(ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, Type cardType, HotPileKind pile, bool random)
    {
        if (!rules.CardDefIdByEntry.TryGetValue(SeleeSim.EntryOf(cardType), out ushort defId))
            return;
        HotCombatEngine.AddGeneratedFixedCard(ref s, ref cold, rules, scratch, defId, pile, random ? -2 : -1, upgraded: false, createdByPlayer: true);
    }

    private static int CardDamage(in HotCard card, HotCardDef def) => SeleeSim.CardDamage(in card, def);
    private static int CardBlock(in HotCard card, HotCardDef def) => SeleeSim.CardBlock(in card, def);
    private static int CardMagic(in HotCard card, HotCardDef def) => SeleeSim.CardMagic(in card, def);

    /// <summary>Shared shape: attack + conditional TanSuo mark + DieJia trigger (ShiTiTanSuo / HuaXuWeiShi).</summary>
    private static SeleeCardEffect DieJiaAttackWithTanSuo(int baseFallback, int extraFallback, int tanSuoFallback)
        => (ref CombatHotState s, ref HotColdSidecar? cold, HotRules rules, HotExecScratch scratch, HotCardDef def, int playIdx, int targetEnemySlot, int energySpent) =>
        {
            bool dieJia = SeleeSim.DieJiaStacks(in s, rules) > 0;
            int dmg = SeleeSim.CalcDamage(in s.Cards[playIdx], def, dieJia);
            AttackSingle(ref s, ref cold, rules, scratch, playIdx, targetEnemySlot, dmg, 1);
            if (dieJia)
            {
                ApplyToEnemy(ref s, ref cold, rules, scratch, targetEnemySlot, typeof(LiangZiTanSuoPower), SeleeSim.VarInt(in s.Cards[playIdx], def, "DieJiaLiangZiTanSuoPower", tanSuoFallback));
                SeleeSim.DieJiaTrigger(ref s, ref cold, rules, scratch, playIdx);
            }
        };
}

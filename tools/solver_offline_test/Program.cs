using System.Reflection;
using System.Runtime.Loader;
using CombatSolver.HotKernel;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Runs;

namespace Selee.SolverOfflineTest;

/// <summary>
/// 离线验证宿主：用 CombatSolver 开发分支的 HotKernel + 本 mod 真实的 SolverCompat 配方/补丁，
/// 在合成战斗根上复现问题包里的跨回合状态偏差，不需要启动游戏。
///
/// 被测缺陷 A（问题包 CombatSolver-1.0.9-KAISER_CRAB_BOSS-a672364faaf）：白花领域（AfterEnergyReset
/// 自伤）在模拟里被派发到 AfterSideTurnStart（抽牌后），于是同一回合准备阶段由仁术（BeforeHandDraw）
/// 获得的愈合把这次自伤治疗掉 → 跨回合续用出现 hp +1 / 愈合 -1 的 STATE_DIFF。
///
///   用例：
///     TC1（修复后）：白花领域 +1 / 仁术 3 / 无愈合 → 回合开始 hp-1、愈合=3（自伤先发生，愈合拿不到治疗目标）
///     TC2（等价修复前配方，对照）：白花领域自伤延迟到 AfterSideTurnStart → hp 不变、愈合=2（复现原 bug）
///     TC2 证明该用例本身能检出缺陷；TC1 通过即说明修复生效。
///
/// 被测缺陷 B（问题包 CombatSolver-1.0.9-SLIMED_BERSERKER_NORMAL-0bdf71f1abda）：补丁 8
/// （ResolveMovedCardInPlay 后缀）用「打出前的 play 区下标」在**结算之后**重新读牌，而引擎把打出的牌
/// 移出 play 区时会左移压实 [Hand|Draw|Discard|Exhaust|Play]，该下标此时指向消耗堆末尾的牌
/// → 甘霖回响的「共鸣时回到手牌」永远不会生效，实机手里的牌在模拟里进了弃牌堆；回合末洗牌池少一张，
/// 第 7 回合 SEARCH_REUSE_MISS H/D/C + Y 共 17 条 STATE_DIFF。
///
///   用例：
///     TC3（消耗堆非空 = 实机条件）：打出甘霖回响后必须回到手牌，弃牌堆里不能有它
///     TC4（消耗堆为空，旧实现偶然命中的情形）：同样必须回到手牌
///
/// 被测缺陷 C（问题包 CombatSolver-1.0.9-QUEEN_BOSS-bcd83c6882f5）：仁术（RenShuPower）实机在
/// BeforeHandDraw 开头就有 `drawPile.Cards.Count == 0 → return`，而 STS2 的洗牌发生在随后的回合开始
/// 抽牌里，所以"弃牌堆刚攒起来、抽牌堆已抽空"的那一回合仁术整段空过（不消耗、不给愈合）。旧配方此时
/// 仍然发放愈合 → 模拟多出 SELEE-YU_HE_POWER=3，第 4 回合 SEARCH_REUSE_MISS（P 字段整体位移 4 条）。
///
///   用例：
///     TC5（抽牌堆为空 + 弃牌堆非空）：愈合必须为 0、消耗堆必须为 0
///     TC1 同时回归"抽牌堆非空时仁术照常消耗 1 张并给愈合"
/// </summary>
internal static class Program
{
    private const ushort BaiHuaDefId = 1;
    private const ushort RenShuDefId = 2;
    private const ushort YuHeDefId = 3;

    /// <summary>仁术用例里抽牌堆/弃牌堆用的填充牌（Skill，不会被仁术翻倍）。</summary>
    private const ushort RenShuFillerDefId = 1;

    private static readonly List<string> Transcript = [];
    private static int _failures;

    private static int Main()
    {
        try
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
        }
        catch
        {
            // 控制台不支持 UTF-8 时忽略（只影响终端显示，不影响 last-run.txt）
        }

        Dictionary<string, string> meta = Assembly.GetExecutingAssembly()
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(a => a.Value is { Length: > 0 })
            .ToDictionary(a => a.Key, a => a.Value!, StringComparer.Ordinal);

        string dataDir = meta["Sts2DataDir"];
        AssemblyLoadContext.Default.Resolving += (context, name) => ResolveAssembly(context, name, dataDir, meta["ModsPath"]);

        Record("=== Selee × CombatSolver 回合开始时序离线验证 ===");
        Record($"game_data   = {dataDir}");
        Record($"solver_dll  = {meta["SolverDll"]}");
        Record($"selee_dll   = {meta["SeleeDll"]}");
        Record($"compat_dll  = {meta["SeleeCompatDll"]}");
        Record("");

        try
        {
            Assembly sts2 = LoadAssembly(Path.Combine(dataDir, "sts2.dll"));
            Assembly solver = LoadAssembly(meta["SolverDll"]);
            LoadAssembly(meta["SeleeDll"]);
            string? baseLibPath = FindBaseLib(meta["ModsPath"], dataDir);
            if (baseLibPath == null)
                throw new FileNotFoundException("BaseLib.dll not found (mods dir / Steam workshop).");
            LoadAssembly(baseLibPath);
            Assembly compat = LoadAssembly(meta["SeleeCompatDll"]);
            Record($"sts2={sts2.GetName().Name} solver={solver.GetName().Name} compat={compat.GetName().Name} baselib={baseLibPath}");

            // The compat layer is built against a specific CombatSolver build; loading a different
            // solver version into the same ALC fails later with an obscure FileLoadException, so
            // fail fast with an actionable message instead.
            Version? compatSolverRef = compat.GetReferencedAssemblies()
                .FirstOrDefault(a => string.Equals(a.Name, "CombatSolver", StringComparison.Ordinal))?.Version;
            Version? loadedSolver = solver.GetName().Version;
            if (compatSolverRef != null && loadedSolver != null && compatSolverRef != loadedSolver)
            {
                throw new InvalidOperationException(
                    $"兼容包按 CombatSolver {compatSolverRef} 编译，但加载的是 {loadedSolver}（{meta["SolverDll"]}）。" +
                    "请用 /p:SolverDevDll=... 指向与兼容包同版本的求解器 DLL，或先重建兼容包（dotnet build 主项目）。");
            }
            Record("");

            SilenceMainThreadProbe(sts2);
            InstallCompatRecipes(compat);
            RunPoolGateCases();

            HotRules fixedRules = BuildRules(baiHuaMask: HotHookMask.ModifyMaxEnergy);
            (int hpFixed, int yuHeFixed, int exhaustFixed, int drawFixed) =
                RunPlayerTurnStart(fixedRules, drawFillers: 1, discardFillers: 0);

            Record($"[TC1 修复后] hp={hpFixed} (期望 49)  愈合={yuHeFixed} (期望 3)  消耗堆={exhaustFixed} (期望 1)  抽牌堆={drawFixed} (期望 0)");
            Check(hpFixed == 49, "TC1 hp = 49：白花领域 1 点自伤在回合开始最前段生效，没有被新获得的愈合治疗");
            Check(yuHeFixed == 3, "TC1 愈合 = 3：仁术在自伤之后才授予愈合，层数不被消耗");
            Check(exhaustFixed == 1, "TC1 消耗堆 = 1：抽牌堆非空时仁术照常消耗 1 张牌");

            RunRenShuEmptyDrawPileCase(fixedRules);
            ApplyLegacyRenShuRecipe(compat);
            RunRenShuLegacyContrastCase(fixedRules);

            ApplyLegacyBaiHuaRecipe(compat);

            HotRules legacyRules = BuildRules(baiHuaMask: HotHookMask.ModifyMaxEnergy | HotHookMask.AfterSideTurnStart);
            (int hpLegacy, int yuHeLegacy, _, _) = RunPlayerTurnStart(legacyRules, drawFillers: 1, discardFillers: 0);

            Record("");
            Record($"[TC2 修复前配方对照] hp={hpLegacy} (期望 50)  愈合={yuHeLegacy} (期望 2)");
            Check(hpLegacy == 50, "TC2 hp = 50：自伤被延迟到抽牌之后，愈合把它治疗掉（原 bug 现象）");
            Check(yuHeLegacy == 2, "TC2 愈合 = 2：愈合被这次自伤消耗 1 层（原 bug 现象）");
            Check(hpLegacy != hpFixed || yuHeLegacy != yuHeFixed,
                "TC2 与 TC1 结果不同：本用例确实能检出该缺陷");

            RunGanLinResultPileCases(compat);
            RunDieWuDamageCases(compat);
            RunX10DieJiaConsumeCases(compat);
            RunDiaoLingVictoryHealCases(compat);
            RunXCostGeneratedCardCases(compat);
            RunUnsettlingLampApplierCases(compat);
            RunInstancedPowerDecrementCases(compat);
            RunSeleeHookWiringCase();

        }
        catch (Exception ex)
        {
            Record($"EXCEPTION {ex}");
            _failures++;
        }

        Record("");
        Record(_failures == 0 ? "RESULT: PASS" : $"RESULT: FAIL ({_failures} 项断言未通过)");
        try
        {
            File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "last-run.txt"), Transcript);
        }
        catch
        {
            // 诊断输出失败不影响判定
        }
        return _failures == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------
    // 组装：合成规则 / 状态 / 回合推进
    // ------------------------------------------------------------------

    private static HotRules BuildRules(HotHookMask baiHuaMask)
    {
        HotMonsterNode idleNode = new()
        {
            NodeId = 0,
            MoveId = "SYNTH_IDLE",
            NodeKind = HotMonsterNodeKind.Move,
            BaseDamage = 0,
            Repeats = 1,
            Attacks = [],
            NextNode = 0,
            BranchTargets = [],
            BranchWeights = [],
            BranchRepeatTypes = [],
            BranchMaxTimes = [],
            BranchCooldowns = [],
            Cooldown = 0,
            MustPerformOnceBeforeRepeat = false,
            CannotRepeat = false,
            ConditionalKind = HotMonsterConditionalKind.None,
            MoveEffects = [],
        };
        HotMonsterMachine machine = new()
        {
            MonsterDefId = 1,
            MonsterEntry = "SYNTH_IDLE_BUG",
            InitialNode = 0,
            Nodes = [idleNode],
            NodeById = new Dictionary<string, short>(StringComparer.Ordinal) { ["SYNTH_IDLE"] = 0 },
        };
        HotMonsterDef monsterDef = new()
        {
            DefId = 1,
            Entry = "SYNTH_IDLE_BUG",
            TypeName = "SynthIdleBug",
            StateKind = HotMonsterStateKind.None,
            MachineIndex = 0,
        };
        HotMonsterDef[] monsters = [null!, monsterDef];
        HotMonsterMachine[] machines = [machine];

        HotPowerDef[] powers =
        [
            null!,
            MakePower(BaiHuaDefId, "SELEE-BAI_HUA_LING_YU_POWER", baiHuaMask, PowerType.Buff, canHeal: false, setupWeight: 18),
            MakePower(RenShuDefId, "SELEE-REN_SHU_POWER", HotHookMask.BeforeHandDraw, PowerType.Buff, canHeal: false, setupWeight: 14),
            MakePower(YuHeDefId, "SELEE-YU_HE_POWER", HotHookMask.AfterDamageReceived, PowerType.Buff, canHeal: true, setupWeight: 18),
        ];

        // 仁术要从抽牌堆真选一张牌来消耗，合成根里必须有一张合法的牌 def（否则选牌不可达）。
        HotCardDef[] cards = [null!, MakeFillerCard(RenShuFillerDefId, "SYNTH_FILLER_RS")];
        Dictionary<string, ushort> cardByEntry = new(StringComparer.Ordinal)
        {
            ["SYNTH_FILLER_RS"] = RenShuFillerDefId,
        };

        ushort[] powerDefByPowerId = new ushort[Enum.GetValues<HotPowerId>().Length + 1];
        Dictionary<string, ushort> powerByEntry = new(StringComparer.Ordinal);
        for (int i = 1; i < powers.Length; i++)
        {
            int pid = (int)powers[i].PowerId;
            if ((uint)pid < (uint)powerDefByPowerId.Length)
                powerDefByPowerId[pid] = powers[i].DefId;
            powerByEntry[powers[i].Entry] = powers[i].DefId;
        }

        byte[][] relicHooksByBit = new byte[64][];
        for (int b = 0; b < relicHooksByBit.Length; b++)
            relicHooksByBit[b] = [];

        return new HotRules
        {
            Cards = cards,
            Powers = powers,
            Relics = [null!],
            Potions = [null!],
            Orbs = [null!],
            Enchantments = [null!],
            Afflictions = [null!],
            Monsters = monsters,
            EffectOps = [],
            MonsterMachines = machines,
            CardDefIdByCardId = new ushort[(int)HotCustomCardId.Count],
            PowerDefIdByPowerId = powerDefByPowerId,
            ActiveRelicDefIds = [],
            ActiveRelics = [],
            StatefulRelicOrder = [],
            TrackedRelicOrder = [],
            RelicHooksByBit = relicHooksByBit,
            RelicDefIdToStateSlot = new Dictionary<ushort, byte>(),
            StaticRelicHookMask = 0,
            RulesSnapshot = new HotCombatRulesSnapshot(GameMode.Standard, 0, 0, null),
            MaxHandSize = 10,
            EncounterGoldForfeited = false,
            BaseMaxEnergy = 3,
            BaseHandDraw = 0,
            EnemySlotNames = ["E0"],
            EnemyMonsterEntries = ["SYNTH_IDLE_BUG"],
            RootPets = [],
            RootAllyOwnerSlots = [],
            CoverageManifest = new HotCoverageManifest
            {
                SupportedCardDefs = cards.Select(_ => true).ToArray(),
                SupportedPowerDefs = powers.Select(_ => true).ToArray(),
                SupportedRelicDefs = [true],
                SupportedMonsterDefs = [true, true],
                IsRootFullySupported = true,
                UnsupportedReasons = [],
            },
            CardDefIdByEntry = cardByEntry,
            PowerDefIdByEntry = powerByEntry,
            RelicDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal),
            MonsterDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal)
            {
                ["SYNTH_IDLE_BUG"] = 1,
            },
        };
    }

    private static HotPowerDef MakePower(
        ushort defId,
        string entry,
        HotHookMask mask,
        PowerType type,
        bool canHeal,
        short setupWeight) => new()
    {
        DefId = defId,
        PowerId = HotPowerId.None,
        Domain = HotPowerDomain.Core,
        Entry = entry,
        Type = type,
        HookMask = mask,
        CanHealPlayer = canHeal,
        HasRelevantTurnStartAmount = false,
        HasRelevantSkipDurationTick = false,
        SetupWeight = setupWeight,
        OrderedVarNames = [],
        DefaultVarValues = [],
        OrderedVarStrings = null,
        SpecialKind = HotPowerSpecialKind.None,
        InstanceType = PowerInstanceType.None,
        StackType = PowerStackType.Counter,
    };

    private static HotCardDef MakeFillerCard(ushort defId, string entry) => new()
    {
        DefId = defId,
        CanonicalDefId = defId,
        CardId = HotCustomCardId.None,
        CustomCardId = HotCustomCardId.None,
        Domain = HotCardDomain.Silent,
        CalcVar = HotCalcVarKind.None,
        Entry = entry,
        Type = CardType.Skill,
        Rarity = CardRarity.Common,
        Target = TargetType.Self,
        BaseCost = 1,
        UpgradedCost = 1,
        BaseStarCost = -1,
        BaseKeywords = 0,
        BaseDamage = 0,
        UpgradedDamage = 0,
        BaseBlock = 0,
        UpgradedBlock = 0,
        BaseMagic = 0,
        UpgradedMagic = 0,
        BaseHits = 1,
        UpgradedHits = 1,
        HookMask = HotHookMask.None,
        CanHealPlayer = false,
        CanGenerateUnknown = false,
        SetupWeight = 1,
        OpStart = 0,
        OpCount = 0,
        CalcVarKind = 0,
        CustomHandlerId = 0,
        OrderedVarNames = [],
        BaseVarValues = [],
        UpgradedVarValues = [],
        IsAllowedInBlitz = true,
    };

    /// <summary>
    /// 合成战斗根：<paramref name="drawFillers"/> 张填充牌在抽牌堆、<paramref name="discardFillers"/> 张在弃牌堆。
    /// 抽牌堆 1 张 = 仁术的选牌唯一候选（不产生选牌分支）；抽牌堆 0 张 + 弃牌堆非空 = 仁术空过（实机遇到的那一回合）。
    /// </summary>
    private static CombatHotState BuildState(HotRules rules, int drawFillers, int discardFillers)
    {
        CombatHotState s = default;
        s.CombatFlags = HotCombatFlags.IsInProgress;
        s.CurrentSide = HotCombatSide.Player;
        s.PlayerPhase = (byte)PlayerTurnPhase.Play;
        s.RoundNumber = 1;
        s.PlayerTurnNumber = 1;
        s.Energy = 3;
        s.Counters[(int)HotCounterSlot.BaseMaxEnergy] = 3;
        s.Counters[(int)HotCounterSlot.BaseHandDraw] = 0;
        s.MaxHandSize = 10;
        s.NextCardUid = 50;
        s.Player = new HotCreature
        {
            CombatId = 1,
            CurrentHp = 50,
            MaxHp = 80,
            Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster | HotCreatureFlags.IsPlayer,
            SlotIdx = 0,
        };
        s.EnemyCount = 1;
        s.RosterCount = 1;
        s.ActiveEnemyRoster[0] = 0;
        s.Enemies[0] = new HotEnemy
        {
            Vital = new HotCreature
            {
                CombatId = 10,
                CurrentHp = 200,
                MaxHp = 200,
                Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster,
                SlotIdx = 3,
            },
            MonsterDefId = 1,
            CurrentMoveNode = 0,
            Flags = HotEnemyFlags.Awake,
        };

        // [Hand | Draw | Discard | Exhaust | Play]
        int cardIdx = 0;
        for (int i = 0; i < drawFillers; i++)
            s.Cards[cardIdx++] = new HotCard { CardDefId = RenShuFillerDefId, BaseEnergyCost = 1, BaseStarCost = -1 };
        s.DrawCount = (ushort)drawFillers;
        for (int i = 0; i < discardFillers; i++)
            s.Cards[cardIdx++] = new HotCard { CardDefId = RenShuFillerDefId, BaseEnergyCost = 1, BaseStarCost = -1 };
        s.DiscardCount = (ushort)discardFillers;
        s.HandCount = 0;
        s.ExhaustCount = 0;
        s.PlayCount = 0;

        s.Powers[0] = new HotPower
        {
            PowerDefId = BaiHuaDefId,
            OwnerSlot = 0,
            ApplierSlot = 0,
            TargetSlot = 0,
            Amount = 1,
        };
        s.Powers[1] = new HotPower
        {
            PowerDefId = RenShuDefId,
            OwnerSlot = 0,
            ApplierSlot = 0,
            TargetSlot = 0,
            Amount = 3,
        };
        s.PowerCount = 2;
        s.ActiveHookMask = HotCombatEngine.RecomputeActiveHookMask(in s, rules);
        return s;
    }

    /// <summary>
    /// 结束当前回合（敌人回合无攻击）→ 执行下一个玩家回合开始，返回 (hp, 愈合层数, 消耗堆张数, 抽牌堆张数)。
    /// </summary>
    private static (int Hp, int YuHe, int Exhaust, int Draw) RunPlayerTurnStart(
        HotRules rules,
        int drawFillers,
        int discardFillers)
    {
        CombatHotState s = BuildState(rules, drawFillers, discardFillers);
        HotColdSidecar? cold = null;
        HotExecScratch scratch = new();

        HotStepResult endTurn = HotCombatEngine.StepEndTurnBeforePlayerStart(ref s, ref cold, rules, scratch);
        if (!endTurn.Executed)
            throw new InvalidOperationException($"StepEndTurnBeforePlayerStart 未执行: outcome={endTurn.Outcome}");

        HotStepResult startTurn = HotCombatEngine.StepStartPlayerTurn(ref s, ref cold, rules, scratch);
        if (!startTurn.Executed)
            throw new InvalidOperationException($"StepStartPlayerTurn 未执行: outcome={startTurn.Outcome}");
        if (startTurn.NeedsChoice)
            throw new InvalidOperationException("回合开始出现未预期的选牌分支（抽牌堆候选必须 <= 1 张）。");

        int yuHeIdx = HotCombatEngine.FindPowerIndex(in s, 0, YuHeDefId);
        int yuHe = yuHeIdx >= 0 ? s.Powers[yuHeIdx].Amount : 0;
        return (s.Player.CurrentHp, yuHe, s.ExhaustCount, s.DrawCount);
    }

    /// <summary>
    /// TC5（问题包 CombatSolver-1.0.9-QUEEN_BOSS-bcd83c6882f5 回归）：回合开始时抽牌堆已抽空、弃牌堆仍有牌
    /// （洗牌发生在随后的回合开始抽牌 `CardPileCmd.Draw` 里），实机 `RenShuPower.BeforeHandDraw` 的
    /// `drawPile.Cards.Count == 0 → return` 会让仁术整段空过——既不消耗牌，也不给愈合。
    /// 旧配方在这里仍然发放愈合 → 模拟多出一份 SELEE-YU_HE_POWER → 下一回合 SEARCH_REUSE_MISS。
    /// </summary>
    private static void RunRenShuEmptyDrawPileCase(HotRules rules)
    {
        try
        {
            CombatHotState s = BuildState(rules, drawFillers: 0, discardFillers: 3);
            HotColdSidecar? cold = null;
            HotExecScratch scratch = new();

            HotStepResult endTurn = HotCombatEngine.StepEndTurnBeforePlayerStart(ref s, ref cold, rules, scratch);
            if (!endTurn.Executed)
                throw new InvalidOperationException($"StepEndTurnBeforePlayerStart 未执行: outcome={endTurn.Outcome}");

            HotStepResult startTurn = HotCombatEngine.StepStartPlayerTurn(ref s, ref cold, rules, scratch);
            if (!startTurn.Executed)
                throw new InvalidOperationException($"StepStartPlayerTurn 未执行: outcome={startTurn.Outcome}");
            if (startTurn.NeedsChoice)
                throw new InvalidOperationException("回合开始出现未预期的选牌分支（抽牌堆为空，仁术应当直接空过）。");

            int yuHeIdx = HotCombatEngine.FindPowerIndex(in s, 0, YuHeDefId);
            int yuHe = yuHeIdx >= 0 ? s.Powers[yuHeIdx].Amount : 0;

            Record("");
            Record($"[TC5 空抽牌堆] hp={s.Player.CurrentHp} (期望 49)  愈合={yuHe} (期望 0)  消耗堆={s.ExhaustCount} (期望 0)  手牌={s.HandCount}/抽牌堆={s.DrawCount}/弃牌堆={s.DiscardCount}");
            Check(yuHe == 0, "TC5 愈合 = 0：抽牌堆为空时仁术空过，不发放愈合");
            Check(s.ExhaustCount == 0, "TC5 消耗堆 = 0：抽牌堆为空时仁术不消耗任何牌");
            Check(s.HandCount == 3 && s.DiscardCount == 0,
                "TC5 弃牌堆 3 张在回合开始的抽牌里洗入抽牌堆并抽到手牌（洗牌不发生在 BeforeHandDraw 之前）");
            Check(s.Player.CurrentHp == 49, "TC5 hp = 49：白花领域的回合开始自伤照常发生");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC5 空抽牌堆] EXCEPTION {ex}");
            _failures++;
        }
    }

    /// <summary>把仁术配方改回修复前行为（抽牌堆为空也发放愈合），用于证明 TC5 能检出该缺陷。</summary>
    private static void ApplyLegacyRenShuRecipe(Assembly compat)
    {
        Type recipes = compat.GetType("Selee.SeleeCode.SolverCompat.SeleePowerRecipes", throwOnError: true)!;
        object recipe = recipes.GetMethod("FindByEntry", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, [typeof(string)], null)!
            .Invoke(null, ["SELEE-REN_SHU_POWER"])
            ?? throw new InvalidOperationException("未找到仁术能力配方。");

        Type recipeType = recipe.GetType();
        FieldInfo hookField = recipeType.GetField("Hook")!;
        MethodInfo legacyHook = typeof(Program).GetMethod(nameof(LegacyRenShuIgnoreEmptyDrawPile), BindingFlags.NonPublic | BindingFlags.Static)!;
        hookField.SetValue(recipe, Delegate.CreateDelegate(hookField.FieldType, legacyHook));
        Record("对照用例：仁术配方已切回修复前行为（抽牌堆为空时仍然发放愈合）。");
    }

    /// <summary>修复前的写法：不看抽牌堆，无条件 `ApplySelf(YuHePower, Amount)`。</summary>
    private static void LegacyRenShuIgnoreEmptyDrawPile(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        HotHookMask hook,
        int powerIdx,
        HotPowerDef def,
        ref HotHookArgs args)
    {
        if (hook != HotHookMask.BeforeHandDraw || s.Powers[powerIdx].OwnerSlot != 0)
            return;

        HotCombatEngine.ApplyPower(ref s, ref cold, rules, scratch, 0, 0, YuHeDefId, s.Powers[powerIdx].Amount, isCardSource: false);
    }

    /// <summary>TC6：旧配方在同一个空抽牌堆场景下会多给 3 层愈合（复现问题包的 STATE_DIFF）。</summary>
    private static void RunRenShuLegacyContrastCase(HotRules rules)
    {
        try
        {
            CombatHotState s = BuildState(rules, drawFillers: 0, discardFillers: 3);
            HotColdSidecar? cold = null;
            HotExecScratch scratch = new();

            HotStepResult endTurn = HotCombatEngine.StepEndTurnBeforePlayerStart(ref s, ref cold, rules, scratch);
            if (!endTurn.Executed)
                throw new InvalidOperationException($"StepEndTurnBeforePlayerStart 未执行: outcome={endTurn.Outcome}");

            HotStepResult startTurn = HotCombatEngine.StepStartPlayerTurn(ref s, ref cold, rules, scratch);
            if (!startTurn.Executed)
                throw new InvalidOperationException($"StepStartPlayerTurn 未执行: outcome={startTurn.Outcome}");

            int yuHeIdx = HotCombatEngine.FindPowerIndex(in s, 0, YuHeDefId);
            int yuHe = yuHeIdx >= 0 ? s.Powers[yuHeIdx].Amount : 0;

            Record("");
            Record($"[TC6 修复前仁术配方对照] 愈合={yuHe} (期望 3)");
            Check(yuHe == 3, "TC6 愈合 = 3：旧配方在空抽牌堆时仍然发放愈合（原 bug 现象，问题包 P[10] 的 expected）");
            Check(yuHe != 0, "TC6 与 TC5 结果不同：本用例确实能检出该缺陷");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC6 修复前仁术配方对照] EXCEPTION {ex}");
            _failures++;
        }
    }

    // ------------------------------------------------------------------
    // 适配层装载
    // ------------------------------------------------------------------

    /// <summary>把 MainFile.Logger 的“主线程”判据固定为 false，避免离线进程里写游戏日志。</summary>
    private static void SilenceMainThreadProbe(Assembly sts2)
    {
        Type? nGame = sts2.GetType("MegaCrit.Sts2.Core.Nodes.NGame");
        MethodInfo? isMainThread = nGame?.GetMethod(
            "IsMainThread",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
            binder: null,
            Type.EmptyTypes,
            modifiers: null);
        if (isMainThread == null)
        {
            Record("WARN: 未找到 NGame.IsMainThread，跳过日志静默（不影响判定）。");
            return;
        }
        MethodInfo prefix = typeof(Program).GetMethod(nameof(FalsePrefix), BindingFlags.NonPublic | BindingFlags.Static)!;
        new Harmony("Selee.SolverCompat.OfflineTest").Patch(isMainThread, prefix: new HarmonyMethod(prefix));
    }

    private static bool FalsePrefix(ref bool __result)
    {
        __result = false;
        return false;
    }

    private static void InstallCompatRecipes(Assembly compat)
    {
        foreach (string recipes in new[]
        {
            "Selee.SeleeCode.SolverCompat.SeleeCardRecipes",
            "Selee.SeleeCode.SolverCompat.SeleePowerRecipes",
            "Selee.SeleeCode.SolverCompat.SeleeRelicRecipes",
        })
        {
            Type recipeType = compat.GetType(recipes, throwOnError: true)!;
            recipeType.GetMethod("RegisterAll", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, null);
        }

        Type patches = compat.GetType("Selee.SeleeCode.SolverCompat.SolverCompatPatches", throwOnError: true)!;
        patches.GetMethod("Apply", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [new Harmony("Selee.SolverCompat.OfflineTest")]);

        // In game this runs from the BuildFromLive postfix (main thread, model DB available). The
        // offline host has no ModelDb, so the per-entry X-cost table falls back to its explicit list.
        Type sim = compat.GetType("Selee.SeleeCode.SolverCompat.SeleeSim", throwOnError: true)!;
        sim.GetMethod("PrepareCardFlagEntries", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null);

        Record("适配层：SeleeCard/Power/RelicRecipes.RegisterAll() + SolverCompatPatches.Apply() + PrepareCardFlagEntries() 完成");
    }

    /// <summary>
    /// 把白花领域配方改回修复前的时序（自伤挂在 AfterSideTurnStart），用于证明本用例能检出该缺陷。
    /// </summary>
    private static void ApplyLegacyBaiHuaRecipe(Assembly compat)
    {
        Type recipes = compat.GetType("Selee.SeleeCode.SolverCompat.SeleePowerRecipes", throwOnError: true)!;
        object recipe = recipes.GetMethod("FindByEntry", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, [typeof(string)], null)!
            .Invoke(null, ["SELEE-BAI_HUA_LING_YU_POWER"])
            ?? throw new InvalidOperationException("未找到白花领域能力配方。");

        Type recipeType = recipe.GetType();
        recipeType.GetProperty("HookMask")!.SetValue(recipe, HotHookMask.ModifyMaxEnergy | HotHookMask.AfterSideTurnStart);
        recipeType.GetField("OnEnergyReset")!.SetValue(recipe, null);

        FieldInfo hookField = recipeType.GetField("Hook")!;
        MethodInfo legacyHook = typeof(Program).GetMethod(nameof(LegacyAfterSideTurnStartDamage), BindingFlags.NonPublic | BindingFlags.Static)!;
        hookField.SetValue(recipe, Delegate.CreateDelegate(hookField.FieldType, legacyHook));
        Record("对照用例：白花领域配方已切回修复前时序（AfterSideTurnStart 自伤）。");
    }

    /// <summary>修复前的写法：在 AfterSideTurnStart 批次里对玩家造成 Amount 点不可格挡伤害。</summary>
    private static void LegacyAfterSideTurnStartDamage(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        HotHookMask hook,
        int powerIdx,
        HotPowerDef def,
        ref HotHookArgs args)
    {
        if (hook != HotHookMask.AfterSideTurnStart
            || args.Side != HotCombatSide.Player
            || s.Powers[powerIdx].OwnerSlot != 0)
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

    // ------------------------------------------------------------------
    // 补丁 8（ResolveMovedCardInPlay 结果牌堆）回归用例：甘霖回响 + 共鸣
    // ------------------------------------------------------------------

    private const ushort GanLinCardDefId = 1;
    private const ushort FillerCardDefId = 2;
    private const ushort JianBingPowerDefId = 1;
    private const ushort BaoFaPowerDefId = 2;

    private static void RunGanLinResultPileCases(Assembly compat)
    {
        string ganLinEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Cards.GanLinHuiXiang");
        string jianBingEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.JianBingDongNengPower");
        string baoFaEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.XingHuanBaoFaPower");

        foreach (bool withExhaust in new[] { true, false })
        {
            string label = withExhaust
                ? "TC3 消耗堆非空（实机条件）"
                : "TC4 消耗堆为空（旧实现偶然可见）";
            try
            {
                HotRules rules = BuildGanLinRules(ganLinEntry, jianBingEntry, baoFaEntry);
                (int ganLinInHand, int ganLinInDiscard, int handCount, int discardCount, int jianBing) =
                    RunGanLinPlay(rules, withExhaust);

                Record("");
                Record($"[{label}] hand={handCount} 手牌甘霖={ganLinInHand} 弃牌堆甘霖={ganLinInDiscard} 简并动能={jianBing}");
                Check(ganLinInHand == 1 && ganLinInDiscard == 0,
                    $"{label}：共鸣时甘霖回响回到手牌，而不是留在弃牌堆");
                Check(jianBing == 1, $"{label}：简并动能 2 → 1（共鸣消耗 1 层）");
                Check(handCount == 2 && discardCount == 1,
                    $"{label}：共鸣抽 1 张（手牌 2 = 甘霖 + 抽到的牌，弃牌堆 1 = 原有的填充牌）");
            }
            catch (Exception ex)
            {
                Record("");
                Record($"[{label}] EXCEPTION {ex}");
                _failures++;
            }
        }
    }

    private static string SeleeEntryOf(Assembly compat, string typeName)
    {
        Assembly selee = AppDomain.CurrentDomain.GetAssemblies()
            .First(a => string.Equals(a.GetName().Name, "Selee", StringComparison.Ordinal));
        Type model = selee.GetType(typeName, throwOnError: true)!;
        Type sim = compat.GetType("Selee.SeleeCode.SolverCompat.SeleeSim", throwOnError: true)!;
        return (string)sim.GetMethod("EntryOf", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [model])!;
    }

    private static HotRules BuildGanLinRules(string ganLinEntry, string jianBingEntry, string baoFaEntry)
    {
        HotMonsterNode idleNode = new()
        {
            NodeId = 0,
            MoveId = "SYNTH_IDLE",
            NodeKind = HotMonsterNodeKind.Move,
            BaseDamage = 0,
            Repeats = 1,
            Attacks = [],
            NextNode = 0,
            BranchTargets = [],
            BranchWeights = [],
            BranchRepeatTypes = [],
            BranchMaxTimes = [],
            BranchCooldowns = [],
            Cooldown = 0,
            MustPerformOnceBeforeRepeat = false,
            CannotRepeat = false,
            ConditionalKind = HotMonsterConditionalKind.None,
            MoveEffects = [],
        };
        HotMonsterMachine machine = new()
        {
            MonsterDefId = 1,
            MonsterEntry = "SYNTH_IDLE_GANLIN",
            InitialNode = 0,
            Nodes = [idleNode],
            NodeById = new Dictionary<string, short>(StringComparer.Ordinal) { ["SYNTH_IDLE"] = 0 },
        };
        HotMonsterDef monsterDef = new()
        {
            DefId = 1,
            Entry = "SYNTH_IDLE_GANLIN",
            TypeName = "SynthIdleGanLin",
            StateKind = HotMonsterStateKind.None,
            MachineIndex = 0,
        };

        HotCardDef[] cards =
        [
            null!,
            new HotCardDef
            {
                DefId = GanLinCardDefId,
                CanonicalDefId = GanLinCardDefId,
                CardId = HotCustomCardId.None,
                CustomCardId = HotCustomCardId.None,
                Domain = HotCardDomain.Silent,
                CalcVar = HotCalcVarKind.None,
                Entry = ganLinEntry,
                Type = CardType.Attack,
                Rarity = CardRarity.Common,
                Target = TargetType.AnyEnemy,
                BaseCost = 0,
                UpgradedCost = 0,
                BaseStarCost = -1,
                BaseKeywords = 0,
                BaseDamage = 5,
                UpgradedDamage = 5,
                BaseBlock = 0,
                UpgradedBlock = 0,
                BaseMagic = 0,
                UpgradedMagic = 0,
                BaseHits = 1,
                UpgradedHits = 1,
                HookMask = HotHookMask.None,
                CanHealPlayer = false,
                CanGenerateUnknown = false,
                SetupWeight = 10,
                OpStart = 0,
                OpCount = 0,
                CalcVarKind = 0,
                CustomHandlerId = 0,
                OrderedVarNames = ["Damage"],
                BaseVarValues = [5m],
                UpgradedVarValues = [5m],
                IsAllowedInBlitz = true,
            },
            new HotCardDef
            {
                DefId = FillerCardDefId,
                CanonicalDefId = FillerCardDefId,
                CardId = HotCustomCardId.None,
                CustomCardId = HotCustomCardId.None,
                Domain = HotCardDomain.Silent,
                CalcVar = HotCalcVarKind.None,
                Entry = "SYNTH_FILLER",
                Type = CardType.Skill,
                Rarity = CardRarity.Common,
                Target = TargetType.Self,
                BaseCost = 1,
                UpgradedCost = 1,
                BaseStarCost = -1,
                BaseKeywords = 0,
                BaseDamage = 0,
                UpgradedDamage = 0,
                BaseBlock = 0,
                UpgradedBlock = 0,
                BaseMagic = 0,
                UpgradedMagic = 0,
                BaseHits = 1,
                UpgradedHits = 1,
                HookMask = HotHookMask.None,
                CanHealPlayer = false,
                CanGenerateUnknown = false,
                SetupWeight = 1,
                OpStart = 0,
                OpCount = 0,
                CalcVarKind = 0,
                CustomHandlerId = 0,
                OrderedVarNames = [],
                BaseVarValues = [],
                UpgradedVarValues = [],
                IsAllowedInBlitz = true,
            },
        ];

        HotPowerDef[] powers =
        [
            null!,
            new HotPowerDef
            {
                DefId = JianBingPowerDefId,
                PowerId = HotPowerId.None,
                Entry = jianBingEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.BeforeCardPlayed | HotHookMask.AfterCardPlayed | HotHookMask.ModifyDamageMultiplicative,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 20,
                OrderedVarNames = ["DamageMultiplier"],
                DefaultVarValues = [2m],
                StackType = PowerStackType.Counter,
            },
            new HotPowerDef
            {
                DefId = BaoFaPowerDefId,
                PowerId = HotPowerId.None,
                Entry = baoFaEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.AfterPowerAmountChanged | HotHookMask.AfterTurnEnd,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 30,
                OrderedVarNames = ["Cards"],
                DefaultVarValues = [1m],
                StackType = PowerStackType.Counter,
            },
        ];

        ushort[] powerDefByPowerId = new ushort[Enum.GetValues<HotPowerId>().Length + 1];
        Dictionary<string, ushort> powerByEntry = new(StringComparer.Ordinal);
        foreach (HotPowerDef power in powers)
        {
            if (power == null)
                continue;
            int pid = (int)power.PowerId;
            if ((uint)pid < (uint)powerDefByPowerId.Length)
                powerDefByPowerId[pid] = power.DefId;
            powerByEntry[power.Entry] = power.DefId;
        }

        Dictionary<string, ushort> cardByEntry = new(StringComparer.Ordinal);
        foreach (HotCardDef card in cards)
        {
            if (card != null)
                cardByEntry[card.Entry] = card.DefId;
        }

        byte[][] relicHooksByBit = new byte[64][];
        for (int b = 0; b < relicHooksByBit.Length; b++)
            relicHooksByBit[b] = [];

        return new HotRules
        {
            Cards = cards,
            Powers = powers,
            Relics = [null!],
            Potions = [null!],
            Orbs = [null!],
            Enchantments = [null!],
            Afflictions = [null!],
            Monsters = [null!, monsterDef],
            EffectOps = [],
            MonsterMachines = [machine],
            CardDefIdByCardId = new ushort[(int)HotCustomCardId.Count],
            PowerDefIdByPowerId = powerDefByPowerId,
            ActiveRelicDefIds = [],
            ActiveRelics = [],
            StatefulRelicOrder = [],
            TrackedRelicOrder = [],
            RelicHooksByBit = relicHooksByBit,
            RelicDefIdToStateSlot = new Dictionary<ushort, byte>(),
            StaticRelicHookMask = 0,
            RulesSnapshot = new HotCombatRulesSnapshot(GameMode.Standard, 0, 0, null),
            MaxHandSize = 10,
            EncounterGoldForfeited = false,
            BaseMaxEnergy = 3,
            BaseHandDraw = 0,
            EnemySlotNames = ["E0"],
            EnemyMonsterEntries = ["SYNTH_IDLE_GANLIN"],
            RootPets = [],
            RootAllyOwnerSlots = [],
            CoverageManifest = new HotCoverageManifest
            {
                SupportedCardDefs = cards.Select(_ => true).ToArray(),
                SupportedPowerDefs = powers.Select(_ => true).ToArray(),
                SupportedRelicDefs = [true],
                SupportedMonsterDefs = [true, true],
                IsRootFullySupported = true,
                UnsupportedReasons = [],
            },
            CardDefIdByEntry = cardByEntry,
            PowerDefIdByEntry = powerByEntry,
            RelicDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal),
            MonsterDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal)
            {
                ["SYNTH_IDLE_GANLIN"] = 1,
            },
        };
    }

    private static CombatHotState BuildGanLinState(HotRules rules, bool withExhaust)
    {
        CombatHotState s = default;
        s.CombatFlags = HotCombatFlags.IsInProgress;
        s.CurrentSide = HotCombatSide.Player;
        s.PlayerPhase = (byte)PlayerTurnPhase.Play;
        s.RoundNumber = 1;
        s.PlayerTurnNumber = 1;
        s.Energy = 3;
        s.Counters[(int)HotCounterSlot.BaseMaxEnergy] = 3;
        s.Counters[(int)HotCounterSlot.BaseHandDraw] = 0;
        s.MaxHandSize = 10;
        s.NextCardUid = 50;
        s.Player = new HotCreature
        {
            CombatId = 1,
            CurrentHp = 50,
            MaxHp = 80,
            Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster | HotCreatureFlags.IsPlayer,
            SlotIdx = 0,
        };
        s.EnemyCount = 1;
        s.RosterCount = 1;
        s.ActiveEnemyRoster[0] = 0;
        s.Enemies[0] = new HotEnemy
        {
            Vital = new HotCreature
            {
                CombatId = 10,
                CurrentHp = 200,
                MaxHp = 200,
                Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster,
                SlotIdx = 3,
            },
            MonsterDefId = 1,
            CurrentMoveNode = 0,
            Flags = HotEnemyFlags.Awake,
        };

        // [Hand | Draw | Discard | Exhaust | Play]
        s.Cards[0] = new HotCard
        {
            CardDefId = GanLinCardDefId,
            BaseEnergyCost = 0,
            BaseStarCost = -1,
        };
        s.HandCount = 1;

        s.Cards[1] = new HotCard { CardDefId = FillerCardDefId, BaseEnergyCost = 1, BaseStarCost = -1 };
        s.DrawCount = 1;

        s.Cards[2] = new HotCard { CardDefId = FillerCardDefId, BaseEnergyCost = 1, BaseStarCost = -1 };
        s.DiscardCount = 1;

        if (withExhaust)
        {
            s.Cards[3] = new HotCard { CardDefId = FillerCardDefId, BaseEnergyCost = 1, BaseStarCost = -1 };
            s.ExhaustCount = 1;
        }

        s.PlayCount = 0;

        s.Powers[0] = new HotPower
        {
            PowerDefId = JianBingPowerDefId,
            OwnerSlot = 0,
            ApplierSlot = 0,
            TargetSlot = 0,
            Amount = 2,
        };
        s.Powers[1] = new HotPower
        {
            PowerDefId = BaoFaPowerDefId,
            OwnerSlot = 0,
            ApplierSlot = 0,
            TargetSlot = 0,
            Amount = 1,
        };
        s.PowerCount = 2;
        s.ActiveHookMask = HotCombatEngine.RecomputeActiveHookMask(in s, rules);
        return s;
    }

    private static (int GanLinInHand, int GanLinInDiscard, int HandCount, int DiscardCount, int JianBing) RunGanLinPlay(
        HotRules rules,
        bool withExhaust)
    {
        CombatHotState s = BuildGanLinState(rules, withExhaust);
        HotColdSidecar? cold = null;
        HotExecScratch scratch = new();

        HotStepResult step = HotCombatEngine.Step(ref s, ref cold, rules, scratch, HotAction.PlayCard(handIdx: 0, targetEnemySlot: 0));
        if (!step.Executed)
            throw new InvalidOperationException($"PlayCard 未执行: outcome={step.Outcome}");
        if (step.NeedsChoice)
            throw new InvalidOperationException("打出甘霖回响时出现未预期的选牌分支。");

        int ganLinInHand = 0;
        for (int i = 0; i < s.HandCount; i++)
        {
            if (s.Cards[i].CardDefId == GanLinCardDefId)
                ganLinInHand++;
        }

        int discardStart = HotPiles.ZoneStart(in s, HotPileKind.Discard);
        int ganLinInDiscard = 0;
        for (int i = discardStart; i < discardStart + s.DiscardCount; i++)
        {
            if (s.Cards[i].CardDefId == GanLinCardDefId)
                ganLinInDiscard++;
        }

        int jianBingIdx = HotCombatEngine.FindPowerIndex(in s, 0, JianBingPowerDefId);
        int jianBing = jianBingIdx >= 0 ? s.Powers[jianBingIdx].Amount : 0;
        return (ganLinInHand, ganLinInDiscard, s.HandCount, s.DiscardCount, jianBing);
    }

    // ------------------------------------------------------------------
    // 蝶舞（DieWu）伤害回归用例：问题包 1.1.0-SLIMED_BERSERKER_NORMAL-8bee4846
    // ------------------------------------------------------------------

    private const ushort DieWuCardDefId = 1;
    private const ushort DieWuFillerDefId = 2;
    private const ushort DieWuJianBingDefId = 1;
    private const ushort DieWuBaoFaDefId = 2;
    private const ushort DieWuShenHaiDefId = 3;
    private const ushort DieWuVulnerableDefId = 4;

    /// <summary>
    /// 1.1.0-SLIMED_BERSERKER_NORMAL-8bee4846：第 1 回合计划里打出蝶舞，实机掉 12 血
    /// （4 基伤 × 简并动能 ×2 × 易伤 ×1.5），求解器只算出 8（蝶舞没有配方 = 0 伤害，只有深海
    /// 共鸣的 8），于是第 2 回合 SEARCH_REUSE_MISS turn=2 field=E0.hp expected={264} actual={260}、
    /// 重算后预计战损 0 → 2（RecalculationHpLossIncreased）。
    ///
    /// 用例固定这一回合：简并动能 6 + 星环爆发 3 + 深海 8 + 敌人易伤 3，打出蝶舞后期望
    /// 敌人 -20（攻击 12 + 深海共鸣 8），简并动能 6 → 5，星环爆发共鸣抽 1 张。
    /// 对照用例把蝶舞配方 Effect 置空（修复前行为），只能造成深海的 8。
    /// </summary>
    private static void RunDieWuDamageCases(Assembly compat)
    {
        string dieWuEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Cards.DieWu");
        string jianBingEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.JianBingDongNengPower");
        string baoFaEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.XingHuanBaoFaPower");
        string shenHaiEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.ShenHaiDeHuanMengPower");

        try
        {
            HotRules rules = BuildDieWuRules(dieWuEntry, jianBingEntry, baoFaEntry, shenHaiEntry);
            (int enemyHp, int jianBing, int hand) = RunDieWuPlay(rules);

            Record("");
            Record($"[TC7 蝶舞配方] 敌人 hp={enemyHp} (期望 180)  简并动能={jianBing} (期望 5)  手牌={hand} (期望 1)");
            Check(enemyHp == 180, "TC7 蝶舞造成 12 点（4 × 简并动能 ×2 × 易伤 ×1.5）+ 深海共鸣 8 = 20");
            Check(jianBing == 5, "TC7 蝶舞消耗 1 层简并动能（6 → 5）");
            Check(hand == 1, "TC7 星环爆发在共鸣时抽 1 张牌");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC7 蝶舞配方] EXCEPTION {ex}");
            _failures++;
        }

        // 对照：把蝶舞配方置空 = 修复前求解器看到的状态（自定义卡没有字节码 → 0 伤害）。
        Type recipes = compat.GetType("Selee.SeleeCode.SolverCompat.SeleeCardRecipes", throwOnError: true)!;
        object? recipe = recipes.GetMethod("FindByEntry", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, [typeof(string)], null)!
            .Invoke(null, [dieWuEntry]);
        if (recipe == null)
        {
            Record("  FAIL TC7 对照：蝶舞配方未注册");
            _failures++;
            return;
        }

        Type recipeType = recipe.GetType();
        FieldInfo effectField = recipeType.GetField("Effect")!;
        effectField.SetValue(recipe, null);
        Record("对照用例：蝶舞配方 Effect 置空（修复前行为）。");

        try
        {
            HotRules rules = BuildDieWuRules(dieWuEntry, jianBingEntry, baoFaEntry, shenHaiEntry);
            (int enemyHp, _, _) = RunDieWuPlay(rules);

            Record("");
            Record($"[TC7 修复前蝶舞配方对照] 敌人 hp={enemyHp} (期望 192)");
            Check(enemyHp == 192, "TC7 对照 hp = 192（蝶舞 0 伤害 + 深海共鸣 8，问题包 expected 的状态）");
            Check(enemyHp != 180, "TC7 对照与本用例结果不同：本用例确实能检出该缺陷");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC7 修复前蝶舞配方对照] EXCEPTION {ex}");
            _failures++;
        }
    }

    private static HotRules BuildDieWuRules(
        string dieWuEntry,
        string jianBingEntry,
        string baoFaEntry,
        string shenHaiEntry)
    {
        HotMonsterNode idleNode = new()
        {
            NodeId = 0,
            MoveId = "SYNTH_IDLE",
            NodeKind = HotMonsterNodeKind.Move,
            BaseDamage = 0,
            Repeats = 1,
            Attacks = [],
            NextNode = 0,
            BranchTargets = [],
            BranchWeights = [],
            BranchRepeatTypes = [],
            BranchMaxTimes = [],
            BranchCooldowns = [],
            Cooldown = 0,
            MustPerformOnceBeforeRepeat = false,
            CannotRepeat = false,
            ConditionalKind = HotMonsterConditionalKind.None,
            MoveEffects = [],
        };
        HotMonsterMachine machine = new()
        {
            MonsterDefId = 1,
            MonsterEntry = "SYNTH_IDLE_DIEWU",
            InitialNode = 0,
            Nodes = [idleNode],
            NodeById = new Dictionary<string, short>(StringComparer.Ordinal) { ["SYNTH_IDLE"] = 0 },
        };
        HotMonsterDef monsterDef = new()
        {
            DefId = 1,
            Entry = "SYNTH_IDLE_DIEWU",
            TypeName = "SynthIdleDieWu",
            StateKind = HotMonsterStateKind.None,
            MachineIndex = 0,
        };

        HotCardDef[] cards =
        [
            null!,
            new HotCardDef
            {
                DefId = DieWuCardDefId,
                CanonicalDefId = DieWuCardDefId,
                CardId = HotCustomCardId.None,
                CustomCardId = HotCustomCardId.None,
                Domain = HotCardDomain.Silent,
                CalcVar = HotCalcVarKind.None,
                Entry = dieWuEntry,
                Type = CardType.Attack,
                Rarity = CardRarity.Uncommon,
                Target = TargetType.AnyEnemy,
                BaseCost = 0,
                UpgradedCost = 0,
                BaseStarCost = -1,
                BaseKeywords = 0,
                BaseDamage = 4,
                UpgradedDamage = 6,
                BaseBlock = 0,
                UpgradedBlock = 0,
                BaseMagic = 0,
                UpgradedMagic = 0,
                BaseHits = 1,
                UpgradedHits = 1,
                HookMask = HotHookMask.None,
                CanHealPlayer = false,
                CanGenerateUnknown = false,
                SetupWeight = 14,
                OpStart = 0,
                OpCount = 0,
                CalcVarKind = 0,
                CustomHandlerId = 0,
                OrderedVarNames = ["Damage"],
                BaseVarValues = [4m],
                UpgradedVarValues = [6m],
                IsAllowedInBlitz = true,
            },
            MakeDieWuFillerCard(),
        ];

        HotPowerDef[] powers =
        [
            null!,
            new HotPowerDef
            {
                DefId = DieWuJianBingDefId,
                PowerId = HotPowerId.None,
                Entry = jianBingEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.BeforeCardPlayed | HotHookMask.AfterCardPlayed | HotHookMask.ModifyDamageMultiplicative,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 20,
                OrderedVarNames = ["DamageMultiplier"],
                DefaultVarValues = [2m],
                StackType = PowerStackType.Counter,
            },
            new HotPowerDef
            {
                DefId = DieWuBaoFaDefId,
                PowerId = HotPowerId.None,
                Entry = baoFaEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.AfterPowerAmountChanged | HotHookMask.AfterTurnEnd,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 30,
                OrderedVarNames = ["Cards"],
                DefaultVarValues = [1m],
                StackType = PowerStackType.Counter,
            },
            new HotPowerDef
            {
                DefId = DieWuShenHaiDefId,
                PowerId = HotPowerId.None,
                Entry = shenHaiEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.None, // 纯共鸣事件驱动
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 16,
                OrderedVarNames = [],
                DefaultVarValues = [],
                StackType = PowerStackType.Counter,
            },
            new HotPowerDef
            {
                DefId = DieWuVulnerableDefId,
                PowerId = HotPowerId.VulnerablePower,
                Entry = "VULNERABLE_POWER",
                Type = PowerType.Debuff,
                HookMask = HotHookMask.ModifyDamageMultiplicative,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 12,
                OrderedVarNames = [],
                DefaultVarValues = [],
                StackType = PowerStackType.Counter,
            },
        ];

        ushort[] powerDefByPowerId = new ushort[Enum.GetValues<HotPowerId>().Length + 1];
        Dictionary<string, ushort> powerByEntry = new(StringComparer.Ordinal);
        foreach (HotPowerDef power in powers)
        {
            if (power == null)
                continue;
            int pid = (int)power.PowerId;
            if ((uint)pid < (uint)powerDefByPowerId.Length)
                powerDefByPowerId[pid] = power.DefId;
            powerByEntry[power.Entry] = power.DefId;
        }

        Dictionary<string, ushort> cardByEntry = new(StringComparer.Ordinal);
        foreach (HotCardDef card in cards)
        {
            if (card != null)
                cardByEntry[card.Entry] = card.DefId;
        }

        byte[][] relicHooksByBit = new byte[64][];
        for (int b = 0; b < relicHooksByBit.Length; b++)
            relicHooksByBit[b] = [];

        return new HotRules
        {
            Cards = cards,
            Powers = powers,
            Relics = [null!],
            Potions = [null!],
            Orbs = [null!],
            Enchantments = [null!],
            Afflictions = [null!],
            Monsters = [null!, monsterDef],
            EffectOps = [],
            MonsterMachines = [machine],
            CardDefIdByCardId = new ushort[(int)HotCustomCardId.Count],
            PowerDefIdByPowerId = powerDefByPowerId,
            ActiveRelicDefIds = [],
            ActiveRelics = [],
            StatefulRelicOrder = [],
            TrackedRelicOrder = [],
            RelicHooksByBit = relicHooksByBit,
            RelicDefIdToStateSlot = new Dictionary<ushort, byte>(),
            StaticRelicHookMask = 0,
            RulesSnapshot = new HotCombatRulesSnapshot(GameMode.Standard, 0, 0, null),
            MaxHandSize = 10,
            EncounterGoldForfeited = false,
            BaseMaxEnergy = 3,
            BaseHandDraw = 0,
            EnemySlotNames = ["E0"],
            EnemyMonsterEntries = ["SYNTH_IDLE_DIEWU"],
            RootPets = [],
            RootAllyOwnerSlots = [],
            CoverageManifest = new HotCoverageManifest
            {
                SupportedCardDefs = cards.Select(_ => true).ToArray(),
                SupportedPowerDefs = powers.Select(_ => true).ToArray(),
                SupportedRelicDefs = [true],
                SupportedMonsterDefs = [true, true],
                IsRootFullySupported = true,
                UnsupportedReasons = [],
            },
            CardDefIdByEntry = cardByEntry,
            PowerDefIdByEntry = powerByEntry,
            RelicDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal),
            MonsterDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal)
            {
                ["SYNTH_IDLE_DIEWU"] = 1,
            },
        };
    }

    private static HotCardDef MakeDieWuFillerCard() => new()
    {
        DefId = DieWuFillerDefId,
        CanonicalDefId = DieWuFillerDefId,
        CardId = HotCustomCardId.None,
        CustomCardId = HotCustomCardId.None,
        Domain = HotCardDomain.Silent,
        CalcVar = HotCalcVarKind.None,
        Entry = "SYNTH_FILLER_DIEWU",
        Type = CardType.Skill,
        Rarity = CardRarity.Common,
        Target = TargetType.Self,
        BaseCost = 1,
        UpgradedCost = 1,
        BaseStarCost = -1,
        BaseKeywords = 0,
        BaseDamage = 0,
        UpgradedDamage = 0,
        BaseBlock = 0,
        UpgradedBlock = 0,
        BaseMagic = 0,
        UpgradedMagic = 0,
        BaseHits = 1,
        UpgradedHits = 1,
        HookMask = HotHookMask.None,
        CanHealPlayer = false,
        CanGenerateUnknown = false,
        SetupWeight = 1,
        OpStart = 0,
        OpCount = 0,
        CalcVarKind = 0,
        CustomHandlerId = 0,
        OrderedVarNames = [],
        BaseVarValues = [],
        UpgradedVarValues = [],
        IsAllowedInBlitz = true,
    };

    private static CombatHotState BuildDieWuState(HotRules rules)
    {
        CombatHotState s = default;
        s.CombatFlags = HotCombatFlags.IsInProgress;
        s.CurrentSide = HotCombatSide.Player;
        s.PlayerPhase = (byte)PlayerTurnPhase.Play;
        s.RoundNumber = 1;
        s.PlayerTurnNumber = 1;
        s.Energy = 3;
        s.Counters[(int)HotCounterSlot.BaseMaxEnergy] = 3;
        s.Counters[(int)HotCounterSlot.BaseHandDraw] = 0;
        s.MaxHandSize = 10;
        s.NextCardUid = 50;
        s.Player = new HotCreature
        {
            CombatId = 1,
            CurrentHp = 78,
            MaxHp = 82,
            Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster | HotCreatureFlags.IsPlayer,
            SlotIdx = 0,
        };
        s.EnemyCount = 1;
        s.RosterCount = 1;
        s.ActiveEnemyRoster[0] = 0;
        s.Enemies[0] = new HotEnemy
        {
            Vital = new HotCreature
            {
                CombatId = 10,
                CurrentHp = 200,
                MaxHp = 281,
                Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster,
                SlotIdx = 3,
            },
            MonsterDefId = 1,
            CurrentMoveNode = 0,
            Flags = HotEnemyFlags.Awake,
        };

        // [Hand | Draw | Discard | Exhaust | Play]
        s.Cards[0] = new HotCard { CardDefId = DieWuCardDefId, BaseEnergyCost = 0, BaseStarCost = -1 };
        s.HandCount = 1;
        s.Cards[1] = new HotCard { CardDefId = DieWuFillerDefId, BaseEnergyCost = 1, BaseStarCost = -1 };
        s.DrawCount = 1;
        s.DiscardCount = 0;
        s.ExhaustCount = 0;
        s.PlayCount = 0;

        s.Powers[0] = new HotPower { PowerDefId = DieWuJianBingDefId, OwnerSlot = 0, ApplierSlot = 0, TargetSlot = 0, Amount = 6 };
        s.Powers[1] = new HotPower { PowerDefId = DieWuBaoFaDefId, OwnerSlot = 0, ApplierSlot = 0, TargetSlot = 0, Amount = 3 };
        s.Powers[2] = new HotPower { PowerDefId = DieWuShenHaiDefId, OwnerSlot = 0, ApplierSlot = 0, TargetSlot = 0, Amount = 8 };
        s.Powers[3] = new HotPower { PowerDefId = DieWuVulnerableDefId, OwnerSlot = 3, ApplierSlot = 0, TargetSlot = 3, Amount = 3 };
        s.PowerCount = 4;
        s.ActiveHookMask = HotCombatEngine.RecomputeActiveHookMask(in s, rules);
        return s;
    }

    private static (int EnemyHp, int JianBing, int Hand) RunDieWuPlay(HotRules rules)
    {
        CombatHotState s = BuildDieWuState(rules);
        HotColdSidecar? cold = null;
        HotExecScratch scratch = new();

        HotStepResult step = HotCombatEngine.Step(ref s, ref cold, rules, scratch, HotAction.PlayCard(handIdx: 0, targetEnemySlot: 0));
        if (!step.Executed)
            throw new InvalidOperationException($"PlayCard 未执行: outcome={step.Outcome}");
        if (step.NeedsChoice)
            throw new InvalidOperationException("打出蝶舞时出现未预期的选牌分支。");

        int jianBingIdx = HotCombatEngine.FindPowerIndex(in s, 0, DieWuJianBingDefId);
        int jianBing = jianBingIdx >= 0 ? s.Powers[jianBingIdx].Amount : 0;
        return (s.Enemies[0].Vital.CurrentHp, jianBing, s.HandCount);
    }

    // ------------------------------------------------------------------
    // X-10实验 × 量子叠加：BeforeHandDraw 把叠加扣到 0 之后 powerIdx 失效
    // 问题包 CombatSolver-1.1.0-QUEEN_BOSS-ae463f4ec5624d659297d86d531af941
    //   turn=4 SEARCH_REUSE_MISS reason=state_mismatch field=H[4]（模拟少 1 张）/ D[0..5]
    // ------------------------------------------------------------------

    private const ushort X10QuantumDefId = 1;
    private const ushort X10FormDefId = 2;
    private const ushort X10DebuffDefId = 3;
    private const ushort X10FillerCardDefId = 1;

    /// <summary>
    /// 实机回合开始链（CombatManager.SetupPlayerTurn）：AfterEnergyReset → BeforeHandDraw → 抽牌
    /// （ModifyHandDraw）→ AfterSideTurnStart。
    /// X-10实验 的 BeforeHandDraw 会扣掉 Amount 层量子叠加抵消抽牌惩罚，并把"已抵消"写进自己的
    /// Aux0。当叠加恰好被扣到 0 时 HotCombatEngine.SetPowerAmount 会把那条能力从 s.Powers 里移除
    /// （RemovePowerAt 左移压实）——量子叠加是战斗开始由遗物施加的、索引比 X-10 靠前，于是旧实现
    /// 用失效的 powerIdx 写 Aux0，写到别的能力上，X-10 自己的 Aux0 还是 0 → 同一回合的
    /// ModifyHandDraw 依旧扣掉 1 张（实机已经用叠加抵消并抽满）。
    ///
    /// 用例固定这一回合：量子叠加 2 → 回合末 -1 → 回合开始扣掉最后 1 层（= 走移除分支）。
    /// 修复后：手牌 5 / 抽牌堆 1 / 叠加被量子形态补回 3；
    /// 修复前：手牌 4 / 抽牌堆 2（叠加同样被补回 3，所以只表现为牌堆差异，与问题包一致）。
    /// </summary>
    private static void RunX10DieJiaConsumeCases(Assembly compat)
    {
        string quantumEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.LiangZiDieJiaPower");
        string formEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.LiangZiXingTaiPower");
        string x10Entry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.X10ShiYanPower");

        try
        {
            HotRules rules = BuildX10Rules(quantumEntry, formEntry, x10Entry);
            (int hand, int draw, int quantum) = RunX10TurnStart(rules);

            Record("");
            Record($"[TC9 修复后] 手牌={hand} (期望 5)  抽牌堆={draw} (期望 1)  量子叠加={quantum} (期望 3)");
            Check(hand == 5 && draw == 1,
                "TC9 X-10 用掉最后 1 层量子叠加抵消抽牌惩罚：本回合仍然抽满 5 张");
            Check(quantum == 3,
                "TC9 量子形态在 AfterSideTurnStart 补回 3 层量子叠加（与问题包 turn=4 的 P 字段一致）");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC9 修复后] EXCEPTION {ex}");
            _failures++;
        }

        if (!ApplyLegacyX10Recipe(compat))
            return;

        try
        {
            HotRules rules = BuildX10Rules(quantumEntry, formEntry, x10Entry);
            (int hand, int draw, int quantum) = RunX10TurnStart(rules);

            Record("");
            Record($"[TC9 修复前配方对照] 手牌={hand} (期望 4)  抽牌堆={draw} (期望 2)  量子叠加={quantum} (期望 3)");
            Check(hand == 4 && draw == 2,
                "TC9 对照：旧实现用失效的 powerIdx 写 Aux0 → 抽牌仍被扣 1 张（问题包 H[4]/D[*] 的形态）");
            Check(quantum == 3, "TC9 对照：叠加层数同样被量子形态补回 3（差异只体现在牌堆）");
            Check(hand != 5, "TC9 对照与本用例结果不同：本用例确实能检出该缺陷");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC9 修复前配方对照] EXCEPTION {ex}");
            _failures++;
        }
    }

    /// <summary>把 X-10 配方改回修复前写法（扣完叠加以旧 powerIdx 写 Aux0），用于证明本用例能检出该缺陷。</summary>
    private static bool ApplyLegacyX10Recipe(Assembly compat)
    {
        Type recipes = compat.GetType("Selee.SeleeCode.SolverCompat.SeleePowerRecipes", throwOnError: true)!;
        object? recipe = recipes.GetMethod(
                "FindByEntry",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                [typeof(string)],
                null)!
            .Invoke(null, ["SELEE-X10_SHI_YAN_POWER"]);
        if (recipe == null)
        {
            Record("  FAIL TC9 对照：X-10实验配方未注册");
            _failures++;
            return false;
        }

        Type recipeType = recipe.GetType();
        FieldInfo hookField = recipeType.GetField("Hook")!;
        MethodInfo legacyHook = typeof(Program).GetMethod(nameof(LegacyX10BeforeHandDrawStaleIndex), BindingFlags.NonPublic | BindingFlags.Static)!;
        hookField.SetValue(recipe, Delegate.CreateDelegate(hookField.FieldType, legacyHook));
        Record("对照用例：X-10实验配方已切回修复前写法（扣叠加以旧 powerIdx 写 Aux0）。");
        return true;
    }

    /// <summary>修复前的写法：扣完量子叠加以旧 powerIdx 写 Aux0（叠加被扣到 0 时会写到别的能力上）。</summary>
    private static void LegacyX10BeforeHandDrawStaleIndex(
        ref CombatHotState s,
        ref HotColdSidecar? cold,
        HotRules rules,
        HotExecScratch scratch,
        HotHookMask hook,
        int powerIdx,
        HotPowerDef def,
        ref HotHookArgs args)
    {
        switch (hook)
        {
            case HotHookMask.BeforeHandDraw:
                s.Powers[powerIdx].Aux0 = 0;
                if (s.Powers[powerIdx].OwnerSlot != 0)
                    return;
                int amount = s.Powers[powerIdx].Amount;
                int dieJia = QuantumStacks(in s, rules);
                if (dieJia >= amount)
                {
                    if (X10QuantumDefId != 0)
                        HotCombatEngine.SetPowerAmount(ref s, rules, 0, X10QuantumDefId, dieJia - amount);
                    s.Powers[powerIdx].Aux0 = 1;
                }
                break;

            case HotHookMask.ModifyHandDraw:
                if (s.Powers[powerIdx].OwnerSlot != 0 || s.Powers[powerIdx].Aux0 != 0)
                    return;
                args.HandDrawCount = Math.Max(0, args.HandDrawCount - s.Powers[powerIdx].Amount);
                break;
        }
    }

    private static int QuantumStacks(in CombatHotState s, HotRules rules)
        => HotCombatEngine.GetPowerAmount(in s, 0, X10QuantumDefId);

    private static HotRules BuildX10Rules(string quantumEntry, string formEntry, string x10Entry)
    {
        HotMonsterNode idleNode = new()
        {
            NodeId = 0,
            MoveId = "SYNTH_IDLE",
            NodeKind = HotMonsterNodeKind.Move,
            BaseDamage = 0,
            Repeats = 1,
            Attacks = [],
            NextNode = 0,
            BranchTargets = [],
            BranchWeights = [],
            BranchRepeatTypes = [],
            BranchMaxTimes = [],
            BranchCooldowns = [],
            Cooldown = 0,
            MustPerformOnceBeforeRepeat = false,
            CannotRepeat = false,
            ConditionalKind = HotMonsterConditionalKind.None,
            MoveEffects = [],
        };
        HotMonsterMachine machine = new()
        {
            MonsterDefId = 1,
            MonsterEntry = "SYNTH_IDLE_X10",
            InitialNode = 0,
            Nodes = [idleNode],
            NodeById = new Dictionary<string, short>(StringComparer.Ordinal) { ["SYNTH_IDLE"] = 0 },
        };
        HotMonsterDef monsterDef = new()
        {
            DefId = 1,
            Entry = "SYNTH_IDLE_X10",
            TypeName = "SynthIdleX10",
            StateKind = HotMonsterStateKind.None,
            MachineIndex = 0,
        };

        HotCardDef[] cards = [null!, MakeFillerCard(X10FillerCardDefId, "SYNTH_FILLER_X10")];

        HotPowerDef[] powers =
        [
            null!,
            // 量子叠加：索引 0（战斗开始由遗物施加，比后续能力都靠前——正是失效下标的前提）
            new HotPowerDef
            {
                DefId = X10QuantumDefId,
                PowerId = HotPowerId.None,
                Entry = quantumEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.ModifyBlockAdditive | HotHookMask.AfterTurnEnd,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 18,
                OrderedVarNames = ["block_add"],
                DefaultVarValues = [1m],
                StackType = PowerStackType.Counter,
            },
            // 量子形态：AfterSideTurnStart 补 +Amount 层量子叠加
            new HotPowerDef
            {
                DefId = X10FormDefId,
                PowerId = HotPowerId.None,
                Entry = formEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.AfterSideTurnStart,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 20,
                OrderedVarNames = ["Cards"],
                DefaultVarValues = [2m],
                StackType = PowerStackType.Counter,
            },
            // X-10实验（debuff）：BeforeHandDraw 抵消抽牌惩罚 / ModifyHandDraw 施加惩罚
            new HotPowerDef
            {
                DefId = X10DebuffDefId,
                PowerId = HotPowerId.None,
                Entry = x10Entry,
                Type = PowerType.Debuff,
                HookMask = HotHookMask.BeforeHandDraw | HotHookMask.ModifyHandDraw,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 0,
                OrderedVarNames = [],
                DefaultVarValues = [],
                StackType = PowerStackType.Counter,
            },
        ];

        ushort[] powerDefByPowerId = new ushort[Enum.GetValues<HotPowerId>().Length + 1];
        Dictionary<string, ushort> powerByEntry = new(StringComparer.Ordinal);
        foreach (HotPowerDef power in powers)
        {
            if (power == null)
                continue;
            int pid = (int)power.PowerId;
            if ((uint)pid < (uint)powerDefByPowerId.Length)
                powerDefByPowerId[pid] = power.DefId;
            powerByEntry[power.Entry] = power.DefId;
        }

        Dictionary<string, ushort> cardByEntry = new(StringComparer.Ordinal);
        foreach (HotCardDef card in cards)
        {
            if (card != null)
                cardByEntry[card.Entry] = card.DefId;
        }

        byte[][] relicHooksByBit = new byte[64][];
        for (int b = 0; b < relicHooksByBit.Length; b++)
            relicHooksByBit[b] = [];

        return new HotRules
        {
            Cards = cards,
            Powers = powers,
            Relics = [null!],
            Potions = [null!],
            Orbs = [null!],
            Enchantments = [null!],
            Afflictions = [null!],
            Monsters = [null!, monsterDef],
            EffectOps = [],
            MonsterMachines = [machine],
            CardDefIdByCardId = new ushort[(int)HotCustomCardId.Count],
            PowerDefIdByPowerId = powerDefByPowerId,
            ActiveRelicDefIds = [],
            ActiveRelics = [],
            StatefulRelicOrder = [],
            TrackedRelicOrder = [],
            RelicHooksByBit = relicHooksByBit,
            RelicDefIdToStateSlot = new Dictionary<ushort, byte>(),
            StaticRelicHookMask = 0,
            RulesSnapshot = new HotCombatRulesSnapshot(GameMode.Standard, 0, 0, null),
            MaxHandSize = 10,
            EncounterGoldForfeited = false,
            BaseMaxEnergy = 3,
            BaseHandDraw = 0,
            EnemySlotNames = ["E0"],
            EnemyMonsterEntries = ["SYNTH_IDLE_X10"],
            RootPets = [],
            RootAllyOwnerSlots = [],
            CoverageManifest = new HotCoverageManifest
            {
                SupportedCardDefs = cards.Select(_ => true).ToArray(),
                SupportedPowerDefs = powers.Select(_ => true).ToArray(),
                SupportedRelicDefs = [true],
                SupportedMonsterDefs = [true, true],
                IsRootFullySupported = true,
                UnsupportedReasons = [],
            },
            CardDefIdByEntry = cardByEntry,
            PowerDefIdByEntry = powerByEntry,
            RelicDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal),
            MonsterDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal)
            {
                ["SYNTH_IDLE_X10"] = 1,
            },
        };
    }

    /// <summary>回合末状态：量子叠加 2 / 量子形态 3 / X-10 1，抽牌堆 6 张填充牌。</summary>
    private static CombatHotState BuildX10State(HotRules rules)
    {
        CombatHotState s = default;
        s.CombatFlags = HotCombatFlags.IsInProgress;
        s.CurrentSide = HotCombatSide.Player;
        s.PlayerPhase = (byte)PlayerTurnPhase.Play;
        s.RoundNumber = 3;
        s.PlayerTurnNumber = 3;
        s.Energy = 3;
        s.Counters[(int)HotCounterSlot.BaseMaxEnergy] = 3;
        s.Counters[(int)HotCounterSlot.BaseHandDraw] = 5;
        s.MaxHandSize = 10;
        s.NextCardUid = 50;
        s.Player = new HotCreature
        {
            CombatId = 1,
            CurrentHp = 50,
            MaxHp = 80,
            Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster | HotCreatureFlags.IsPlayer,
            SlotIdx = 0,
        };
        s.EnemyCount = 1;
        s.RosterCount = 1;
        s.ActiveEnemyRoster[0] = 0;
        s.Enemies[0] = new HotEnemy
        {
            Vital = new HotCreature
            {
                CombatId = 10,
                CurrentHp = 200,
                MaxHp = 200,
                Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster,
                SlotIdx = 3,
            },
            MonsterDefId = 1,
            CurrentMoveNode = 0,
            Flags = HotEnemyFlags.Awake,
        };

        // [Hand | Draw | Discard | Exhaust | Play] —— 6 张填充牌在抽牌堆
        for (int i = 0; i < 6; i++)
            s.Cards[i] = new HotCard { CardDefId = X10FillerCardDefId, BaseEnergyCost = 1, BaseStarCost = -1 };
        s.HandCount = 0;
        s.DrawCount = 6;
        s.DiscardCount = 0;
        s.ExhaustCount = 0;
        s.PlayCount = 0;

        s.Powers[0] = new HotPower
        {
            PowerDefId = X10QuantumDefId,
            OwnerSlot = 0,
            ApplierSlot = 0,
            TargetSlot = 0,
            Amount = 2,
        };
        s.Powers[1] = new HotPower
        {
            PowerDefId = X10FormDefId,
            OwnerSlot = 0,
            ApplierSlot = 0,
            TargetSlot = 0,
            Amount = 3,
        };
        s.Powers[2] = new HotPower
        {
            PowerDefId = X10DebuffDefId,
            OwnerSlot = 0,
            ApplierSlot = 0,
            TargetSlot = 0,
            Amount = 1,
        };
        s.PowerCount = 3;
        s.ActiveHookMask = HotCombatEngine.RecomputeActiveHookMask(in s, rules);
        return s;
    }

    private static (int Hand, int Draw, int Quantum) RunX10TurnStart(HotRules rules)
    {
        CombatHotState s = BuildX10State(rules);
        HotColdSidecar? cold = null;
        HotExecScratch scratch = new();

        HotStepResult endTurn = HotCombatEngine.StepEndTurnBeforePlayerStart(ref s, ref cold, rules, scratch);
        if (!endTurn.Executed)
            throw new InvalidOperationException($"StepEndTurnBeforePlayerStart 未执行: outcome={endTurn.Outcome}");
        if (endTurn.NeedsChoice)
            throw new InvalidOperationException("回合结束出现未预期的选牌分支。");

        HotStepResult startTurn = HotCombatEngine.StepStartPlayerTurn(ref s, ref cold, rules, scratch);
        if (!startTurn.Executed)
            throw new InvalidOperationException($"StepStartPlayerTurn 未执行: outcome={startTurn.Outcome}");
        if (startTurn.NeedsChoice)
            throw new InvalidOperationException("回合开始出现未预期的选牌分支。");

        return (s.HandCount, s.DrawCount, QuantumStacks(in s, rules));
    }

    // ------------------------------------------------------------------
    // X 费卡在模拟内被生成：CostsX 丢失
    // 问题包 CombatSolver-1.1.0-TEST_SUBJECT_BOSS-b41ec94ea11246ee81984e9bdf9e0a7f
    //   turn=1 TURN_SETUP_STATE_MISMATCH field=H[5]
    //   expected={SELEE-WEI_GUANG_MENG_XIN+0/False:0/...} actual={...+0/True:0/...}
    // ------------------------------------------------------------------

    private const ushort XCostCardDefId = 1;
    private const ushort NonXCostCardDefId = 2;

    /// <summary>
    /// 验「模拟内生成的希儿 X 费卡必须带 CostsX」。原版 <c>HotCombatEngine.GetInitialCardFlags</c>
    /// 的 X 费判定来自 <c>HotCustomCardId</c> 表（<c>IsEnergyCostXCard</c>），希儿卡导入为
    /// <c>HotCustomCardId.None</c>，所以 ChoiceParadox（选择悖论）把「微光萌新」生成进手牌时
    /// <c>CostsX</c> 丢失：卡片状态键在 <c>costsX</c> 槽与实机不同（实机 True / 模拟 False）→
    /// 回合准备精确比对失败 → 整场重算；而且计划会把它当 0 费牌（X=0，效果为 0）。
    ///
    /// 用例：
    ///   TC11a：补丁后 <c>GetInitialCardFlags</c>（按 Entry 回填）给出 CostsX；非 X 费希儿卡不受影响；
    ///          对照证明原版表根本不认识希儿卡（修复前必然为 False）。
    ///   TC11b：端到端——生成进手牌后，<c>HotContinuationStamp</c> 的手牌状态键在 costsX 槽为
    ///          <c>True:0</c>，与问题包实机键一致（这正是 STATE_DIFF 里唯一不同的字段）。
    /// </summary>
    private static void RunXCostGeneratedCardCases(Assembly compat)
    {
        string xEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Cards.WeiGuangMengXin");
        string nonXEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Cards.DieWu");

        try
        {
            HotRules rules = BuildXCostRules(xEntry, nonXEntry);

            HotCardDef xDef = rules.Cards[XCostCardDefId];
            HotCardFlags xFlags = HotCombatEngine.GetInitialCardFlags(xDef);
            HotCardFlags nonXFlags = HotCombatEngine.GetInitialCardFlags(rules.Cards[NonXCostCardDefId]);
            bool vanillaTableKnowsXCost = HotCombatEngine.IsEnergyCostXCard(xDef.CardId);

            bool xCosts = (xFlags & HotCardFlags.CostsX) != 0;
            bool nonXCosts = (nonXFlags & HotCardFlags.CostsX) != 0;
            Record("");
            Record($"[TC11a] X费卡 CostsX={xCosts} (期望 True)  非X费卡 CostsX={nonXCosts} (期望 False)  " +
                   $"原版 X 费表认识该卡={vanillaTableKnowsXCost} (期望 False)");
            Check(xCosts, "TC11a 模拟内生成的希儿 X 费卡带 CostsX（补丁按卡牌 Entry 回填）");
            Check(!nonXCosts, "TC11a 非 X 费希儿卡不被误标（补丁只命中 X 费 Entry）");
            Check(!vanillaTableKnowsXCost,
                "TC11a 对照：引擎的 X 费表只认识原版 HotCustomCardId，修复前这张卡生成时 CostsX 必定丢失");

            string handSegment = GenerateXCostCardIntoHand(rules);
            string expectedKey = $"{xEntry}+0/True:0/";
            Record($"[TC11b] 生成进手牌后的状态键 = {handSegment}");
            Check(!handSegment.Contains($"{xEntry}+0/False:0/", StringComparison.Ordinal),
                "TC11b 状态键的 costsX 槽不再是 False（修复前的表现）");
            Check(handSegment.Contains(expectedKey, StringComparison.Ordinal),
                $"TC11b 状态键的 costsX 槽为 True（{expectedKey}），与问题包实机的 H[5] 键一致");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC11 X 费卡生成标记缺失] EXCEPTION {ex}");
            _failures++;
        }
    }

    private static HotRules BuildXCostRules(string xEntry, string nonXEntry)
    {
        HotMonsterNode idleNode = new()
        {
            NodeId = 0,
            MoveId = "SYNTH_IDLE",
            NodeKind = HotMonsterNodeKind.Move,
            BaseDamage = 0,
            Repeats = 1,
            Attacks = [],
            NextNode = 0,
            BranchTargets = [],
            BranchWeights = [],
            BranchRepeatTypes = [],
            BranchMaxTimes = [],
            BranchCooldowns = [],
            Cooldown = 0,
            MustPerformOnceBeforeRepeat = false,
            CannotRepeat = false,
            ConditionalKind = HotMonsterConditionalKind.None,
            MoveEffects = [],
        };
        HotMonsterMachine machine = new()
        {
            MonsterDefId = 1,
            MonsterEntry = "SYNTH_IDLE_XCOST",
            InitialNode = 0,
            Nodes = [idleNode],
            NodeById = new Dictionary<string, short>(StringComparer.Ordinal) { ["SYNTH_IDLE"] = 0 },
        };
        HotMonsterDef monsterDef = new()
        {
            DefId = 1,
            Entry = "SYNTH_IDLE_XCOST",
            TypeName = "SynthIdleXCost",
            StateKind = HotMonsterStateKind.None,
            MachineIndex = 0,
        };

        HotCardDef xDef = new()
        {
            DefId = XCostCardDefId,
            CanonicalDefId = XCostCardDefId,
            CardId = HotCustomCardId.None,
            CustomCardId = HotCustomCardId.None,
            Domain = HotCardDomain.Silent,
            CalcVar = HotCalcVarKind.None,
            Entry = xEntry,
            Type = CardType.Skill,
            Rarity = CardRarity.Uncommon,
            Target = TargetType.AllEnemies,
            // 微光萌新：X 费，CanonicalEnergyCost = 0（费用 X 由 HasEnergyCostX 表达）。
            BaseCost = 0,
            UpgradedCost = 0,
            BaseStarCost = -1,
            BaseKeywords = 0,
            BaseDamage = 0,
            UpgradedDamage = 0,
            BaseBlock = 0,
            UpgradedBlock = 0,
            BaseMagic = 0,
            UpgradedMagic = 0,
            BaseHits = 1,
            UpgradedHits = 1,
            HookMask = HotHookMask.None,
            CanHealPlayer = false,
            CanGenerateUnknown = false,
            SetupWeight = 8,
            OpStart = 0,
            OpCount = 0,
            CalcVarKind = 0,
            CustomHandlerId = 0,
            OrderedVarNames = ["WeakBase", "YuHeMultiplier"],
            BaseVarValues = [0m, 3m],
            UpgradedVarValues = [1m, 4m],
            IsAllowedInBlitz = true,
        };

        HotCardDef[] cards = [null!, xDef, MakeFillerCard(NonXCostCardDefId, nonXEntry)];

        return new HotRules
        {
            Cards = cards,
            Powers = [null!],
            Relics = [null!],
            Potions = [null!],
            Orbs = [null!],
            Enchantments = [null!],
            Afflictions = [null!],
            Monsters = [null!, monsterDef],
            EffectOps = [],
            MonsterMachines = [machine],
            CardDefIdByCardId = new ushort[(int)HotCustomCardId.Count],
            PowerDefIdByPowerId = new ushort[Enum.GetValues<HotPowerId>().Length + 1],
            ActiveRelicDefIds = [],
            ActiveRelics = [],
            StatefulRelicOrder = [],
            TrackedRelicOrder = [],
            RelicHooksByBit = CreateEmptyRelicHookBuckets(),
            RelicDefIdToStateSlot = new Dictionary<ushort, byte>(),
            StaticRelicHookMask = 0,
            RulesSnapshot = new HotCombatRulesSnapshot(GameMode.Standard, 0, 0, null),
            MaxHandSize = 10,
            EncounterGoldForfeited = false,
            BaseMaxEnergy = 3,
            BaseHandDraw = 0,
            EnemySlotNames = ["E0"],
            EnemyMonsterEntries = ["SYNTH_IDLE_XCOST"],
            RootPets = [],
            RootAllyOwnerSlots = [],
            CoverageManifest = new HotCoverageManifest
            {
                SupportedCardDefs = cards.Select(_ => true).ToArray(),
                SupportedPowerDefs = [true],
                SupportedRelicDefs = [true],
                SupportedMonsterDefs = [true, true],
                IsRootFullySupported = true,
                UnsupportedReasons = [],
            },
            CardDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal)
            {
                [xEntry] = XCostCardDefId,
                [nonXEntry] = NonXCostCardDefId,
            },
            PowerDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal),
            RelicDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal),
            MonsterDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal)
            {
                ["SYNTH_IDLE_XCOST"] = 1,
            },
        };
    }

    private static byte[][] CreateEmptyRelicHookBuckets()
    {
        byte[][] buckets = new byte[64][];
        for (int b = 0; b < buckets.Length; b++)
            buckets[b] = [];
        return buckets;
    }

    /// <summary>把 X 费卡生成进手牌，返回 <c>;H=</c> 段的状态键文本。</summary>
    private static string GenerateXCostCardIntoHand(HotRules rules)
    {
        CombatHotState s = default;
        s.CombatFlags = HotCombatFlags.IsInProgress;
        s.CurrentSide = HotCombatSide.Player;
        s.PlayerPhase = (byte)PlayerTurnPhase.Play;
        s.RoundNumber = 1;
        s.PlayerTurnNumber = 1;
        s.Energy = 3;
        s.Counters[(int)HotCounterSlot.BaseMaxEnergy] = 3;
        s.Counters[(int)HotCounterSlot.BaseHandDraw] = 0;
        s.MaxHandSize = 10;
        s.NextCardUid = 50;
        s.Player = new HotCreature
        {
            CombatId = 1,
            CurrentHp = 82,
            MaxHp = 82,
            Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster | HotCreatureFlags.IsPlayer,
            SlotIdx = 0,
        };
        s.EnemyCount = 1;
        s.RosterCount = 1;
        s.ActiveEnemyRoster[0] = 0;
        s.Enemies[0] = new HotEnemy
        {
            Vital = new HotCreature
            {
                CombatId = 10,
                CurrentHp = 200,
                MaxHp = 200,
                Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster,
                SlotIdx = 3,
            },
            MonsterDefId = 1,
            CurrentMoveNode = 0,
            Flags = HotEnemyFlags.Awake,
        };
        s.HandCount = 0;
        s.DrawCount = 0;
        s.DiscardCount = 0;
        s.ExhaustCount = 0;
        s.PlayCount = 0;
        s.PowerCount = 0;
        s.ActiveHookMask = HotCombatEngine.RecomputeActiveHookMask(in s, rules);

        // ChoicesParadox（选择悖论）的生成路径：AddGeneratedFixedCard → CreateFreshCard。
        HotColdSidecar? cold = null;
        HotExecScratch scratch = new();
        int idx = HotCombatEngine.AddGeneratedFixedCard(
            ref s, ref cold, rules, scratch, XCostCardDefId, HotPileKind.Hand, dstOffset: -1, upgraded: false, createdByPlayer: true);
        if (idx < 0)
            throw new InvalidOperationException("生成 X 费卡进手牌失败。");

        string stateText = HotContinuationStamp.CaptureFromHot(in s, cold, rules);
        int start = stateText.IndexOf(";H=", StringComparison.Ordinal);
        int end = stateText.IndexOf(";D=", StringComparison.Ordinal);
        return start < 0 || end < start ? stateText : stateText[start..end];
    }

    // ------------------------------------------------------------------
    // ISeleeHook 接线检查：默认接口实现会把「签名没对上」的重载静默吞掉
    // ------------------------------------------------------------------

    /// <summary>
    /// SeleeHook.cs 的 ISeleeHook 方法都带 <c>PlayerChoiceContext? choiceContext = null</c> 默认实现。
    /// 一个类如果只写了少一个参数的重载（例如
    /// <c>public Task AfterGongMingTrigger(Player, CardModel)</c>），编译器不会报错——它会安静地
    /// 落到接口的默认空实现上，实机能力完全不触发，而兼容包按"文档效果"建模 → 每回合状态偏差。
    /// 1.1.0-SLIMED_BERSERKER_NORMAL-8bee4846 的深海地幻梦就是这样（模拟 8 点共鸣伤害，实机 0）。
    ///
    /// 这里做两层校验：
    /// 1. 接口映射（决定性证据）：<see cref="Type.GetInterfaceMap"/> 的 TargetMethod 若仍是接口自己的
    ///    默认实现，而类里却声明了同名方法 → 那个方法就是没人调用的死代码（正是本 bug 的形态）。
    /// 2. 签名比对：凡是声明了同名方法的具体类型，其参数类型必须与接口签名完全一致。
    /// </summary>
    private static void RunSeleeHookWiringCase()
    {
        try
        {
            Assembly selee = AppDomain.CurrentDomain.GetAssemblies()
                .First(a => string.Equals(a.GetName().Name, "Selee", StringComparison.Ordinal));
            Type iface = selee.GetType("Selee.SeleeCode.Patch.ISeleeHook", throwOnError: true)!;
            Type[] implementers = selee.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && iface.IsAssignableFrom(t))
                .OrderBy(t => t.Name, StringComparer.Ordinal)
                .ToArray();

            List<string> broken = CollectHookWiringProblems(iface, implementers, out int checkedMethods, out List<string> defaultImplemented);

            Record("");
            Record($"[TC8 ISeleeHook 接线] 实现类型={implementers.Length} 检查的同名重写={checkedMethods} 接线异常={broken.Count} 走默认实现={defaultImplemented.Count}");
            foreach (string item in broken)
                Record($"  接线异常：{item}");
            foreach (string item in defaultImplemented)
                Record($"  默认实现（合法）：{item}");
            Check(broken.Count == 0,
                "TC8 ISeleeHook 的所有同名重写都真正绑定到实现类（少写 choiceContext 会静默落到默认空实现）");
            Check(checkedMethods >= 6,
                "TC8 检查覆盖到了具体实现（并非全部落到接口默认实现）");

            // 自检：同一个判据必须能抓出"少写一个参数"的合成坏样本，且放过正确实现。
            List<string> synth = CollectHookWiringProblems(
                typeof(ISyntheticHook),
                [typeof(SyntheticBrokenHook), typeof(SyntheticGoodHook)],
                out _,
                out _);
            Record("");
            Record($"[TC8 自检] 合成坏样本检出={string.Join(" / ", synth)}");
            Check(synth.Count == 1 && synth[0].Contains(nameof(SyntheticBrokenHook), StringComparison.Ordinal),
                "TC8 自检：合成坏样本被检出、正确实现不被误报（证明本判据能发现该缺陷）");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC8 ISeleeHook 接线] EXCEPTION {ex}");
            _failures++;
        }
    }

    private interface ISyntheticHook
    {
        Task Fire(string name, string? detail = null) => Task.CompletedTask;
    }

    /// <summary>少写一个参数的重载：编译通过，但接口派发落到默认实现（真实 bug 的形态）。</summary>
    private sealed class SyntheticBrokenHook : ISyntheticHook
    {
        public Task Fire(string name) => Task.CompletedTask;
    }

    private sealed class SyntheticGoodHook : ISyntheticHook
    {
        public Task Fire(string name, string? detail = null) => Task.CompletedTask;
    }

    /// <summary>
    /// 找出"声明了同名方法却没有真正绑定到接口"的类型：接口映射仍指向接口默认实现（决定性证据），
    /// 或同名方法的参数类型与接口不一致。
    /// </summary>
    private static List<string> CollectHookWiringProblems(
        Type iface,
        IEnumerable<Type> implementers,
        out int checkedMethods,
        out List<string> defaultImplemented)
    {
        List<string> broken = [];
        defaultImplemented = [];
        checkedMethods = 0;

        foreach (Type impl in implementers)
        {
            InterfaceMapping map = impl.GetInterfaceMap(iface);
            HashSet<string> fallbacks = new(StringComparer.Ordinal);
            for (int i = 0; i < map.InterfaceMethods.Length; i++)
            {
                MethodInfo ifaceMethod = map.InterfaceMethods[i];
                if (map.TargetMethods[i].DeclaringType == iface)
                {
                    fallbacks.Add(ifaceMethod.Name);
                    defaultImplemented.Add($"{impl.Name}.{ifaceMethod.Name}");
                }
            }

            foreach (MethodInfo ifaceMethod in iface.GetMethods())
            {
                MethodInfo[] sameName = impl
                    .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(m => string.Equals(m.Name, ifaceMethod.Name, StringComparison.Ordinal))
                    .ToArray();
                if (sameName.Length == 0)
                    continue; // 完全没写 → 使用接口默认实现（合法）
                checkedMethods++;

                ParameterInfo[] want = ifaceMethod.GetParameters();
                bool exact = sameName.Any(m =>
                {
                    ParameterInfo[] got = m.GetParameters();
                    if (got.Length != want.Length)
                        return false;
                    for (int i = 0; i < got.Length; i++)
                    {
                        if (got[i].ParameterType != want[i].ParameterType)
                            return false;
                    }
                    return true;
                });

                if (!exact)
                    broken.Add($"{impl.Name}.{ifaceMethod.Name}({string.Join(", ", want.Select(p => p.ParameterType.Name))})");
                else if (fallbacks.Contains(ifaceMethod.Name))
                    broken.Add($"{impl.Name}.{ifaceMethod.Name} 落到接口默认实现（同名方法无人调用）");
            }
        }

        return broken;
    }

    // ------------------------------------------------------------------
    // 凋零，只为盛开 × 战斗结束回血（AfterCombatEnd）
    // ------------------------------------------------------------------

    private const ushort DiaoLingCardDefId = 1;
    private const ushort DiaoLingFillerDefId = 2;
    private const ushort DiaoLingYuHeDefId = 1;
    private const ushort DiaoLingPowerDefId = 2;

    /// <summary>
    /// 凋零，只为盛开（DiaoLingZhiWeiShengKai）：1 费 Power，打出时先失去 6 HP，再获得 6 愈合与 8 层
    /// 「战斗结束时回复等量 HP」的能力（升级后 9 愈合 / 12 回血）。
    ///
    /// 求解器从不把 <c>HotHookMask.AfterCombatEnd</c> 派发给能力：唯一消费它的是
    /// <c>HotRelics.HandleAfterCombatEnd</c>（只清遗物的逐战斗状态），而原版的战后回血
    /// （燃烧之血 / 黑血 / 碎肉）走的是 relic-only 的 <c>PostCombatRelicHealProfile</c>。于是修复前
    /// 这张牌的结束回血完全不进入路线评分，搜索只看到"少 6 点血 + 一层愈合"，永远不打出它。
    ///
    /// 修复（补丁 13）：胜利结算 HotCombatEngine.CheckWinCondition 的前缀记下"战斗此前仍在进行"
    /// （一次性闩锁），后缀对注册了 OnCombatVictory 的姐姐能力派发 HealCreature(Amount)。上限截断与
    /// 求解器自己的单调战后回血口径一致，且只作用于真的打出过这张牌的分支。
    ///
    ///   用例：
    ///     TC10a 8 层版本：打出后 hp 44（自伤先于愈合生效）→ 胜利 52（+8），重复结算仍 52
    ///     TC10b 升级版 12 层：hp 44 → 56（+12），愈合 9
    ///     TC10c 没打出这张牌的分支：胜利不回血（证明不是静态加成）
    ///     TC10d 预置 20 层：70/80 → 80（回血被生命上限截断）
    /// </summary>
    private static void RunDiaoLingVictoryHealCases(Assembly compat)
    {
        string cardEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Cards.DiaoLingZhiWeiShengKai");
        string yuHeEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.YuHePower");
        string powerEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.DiaoLingZhiWeiShengKaiPower");

        try
        {
            HotRules rules = BuildDiaoLingRules(cardEntry, yuHeEntry, powerEntry);

            (int hpAfterPlay, int powerAmount, int yuHe, int victoryHp, int victoryHpRepeat) =
                RunDiaoLingVictory(rules, playCard: true, upgradeLevel: 0, presetPowerAmount: 0, playerHp: 50);
            Record("");
            Record($"[TC10a 凋零·8 层] 打出后 hp={hpAfterPlay} (期望 44)  能力={powerAmount} (期望 8)  愈合={yuHe} (期望 6)  胜利 hp={victoryHp} (期望 52)  再次判定={victoryHpRepeat} (期望 52)");
            Check(hpAfterPlay == 44, "TC10a 打出凋零：先失去 6 HP，之后才获得愈合（44 = 50 - 6）");
            Check(powerAmount == 8 && yuHe == 6, "TC10a 凋零配方发放 6 愈合 + 8 层结束回血能力");
            Check(victoryHp == 52, "TC10a 胜利结算回血 8 点（44 → 52）：战后回血已计入路线终局血量");
            Check(victoryHpRepeat == 52, "TC10a 重复调用 CheckWinCondition 不会二次回血（一次性闩锁）");

            (_, int upgradedPower, int upgradedYuHe, int upgradedVictoryHp, _) =
                RunDiaoLingVictory(rules, playCard: true, upgradeLevel: 1, presetPowerAmount: 0, playerHp: 50);
            Record("");
            Record($"[TC10b 凋零+·12 层] 能力={upgradedPower} (期望 12)  愈合={upgradedYuHe} (期望 9)  胜利 hp={upgradedVictoryHp} (期望 56)");
            Check(upgradedPower == 12 && upgradedYuHe == 9, "TC10b 升级版按卡面变量发放 9 愈合 + 12 层能力");
            Check(upgradedVictoryHp == 56, "TC10b 升级版胜利回血 12 点（44 → 56）");

            (_, _, _, int controlVictoryHp, _) =
                RunDiaoLingVictory(rules, playCard: false, upgradeLevel: 0, presetPowerAmount: 0, playerHp: 50);
            Record("");
            Record($"[TC10c 未打出的分支] 胜利 hp={controlVictoryHp} (期望 50)");
            Check(controlVictoryHp == 50, "TC10c 没打出凋零的分支胜利不回血：回血只作用于真的打出过这张牌的路线");

            (_, _, _, int cappedVictoryHp, _) =
                RunDiaoLingVictory(rules, playCard: false, upgradeLevel: 0, presetPowerAmount: 20, playerHp: 70);
            Record("");
            Record($"[TC10d 回血上限] 70/80 + 20 层能力 → 胜利 hp={cappedVictoryHp} (期望 80)");
            Check(cappedVictoryHp == 80, "TC10d 结束回血被生命上限截断（与求解器单调战后回血口径一致）");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC10 凋零·战斗结束回血] EXCEPTION {ex}");
            _failures++;
        }
    }

    private static HotRules BuildDiaoLingRules(string cardEntry, string yuHeEntry, string powerEntry)
    {
        HotMonsterNode idleNode = new()
        {
            NodeId = 0,
            MoveId = "SYNTH_IDLE",
            NodeKind = HotMonsterNodeKind.Move,
            BaseDamage = 0,
            Repeats = 1,
            Attacks = [],
            NextNode = 0,
            BranchTargets = [],
            BranchWeights = [],
            BranchRepeatTypes = [],
            BranchMaxTimes = [],
            BranchCooldowns = [],
            Cooldown = 0,
            MustPerformOnceBeforeRepeat = false,
            CannotRepeat = false,
            ConditionalKind = HotMonsterConditionalKind.None,
            MoveEffects = [],
        };
        HotMonsterMachine machine = new()
        {
            MonsterDefId = 1,
            MonsterEntry = "SYNTH_IDLE_DIAOLING",
            InitialNode = 0,
            Nodes = [idleNode],
            NodeById = new Dictionary<string, short>(StringComparer.Ordinal) { ["SYNTH_IDLE"] = 0 },
        };
        HotMonsterDef monsterDef = new()
        {
            DefId = 1,
            Entry = "SYNTH_IDLE_DIAOLING",
            TypeName = "SynthIdleDiaoLing",
            StateKind = HotMonsterStateKind.None,
            MachineIndex = 0,
        };

        HotCardDef[] cards =
        [
            null!,
            new HotCardDef
            {
                DefId = DiaoLingCardDefId,
                CanonicalDefId = DiaoLingCardDefId,
                CardId = HotCustomCardId.None,
                CustomCardId = HotCustomCardId.None,
                Domain = HotCardDomain.Silent,
                CalcVar = HotCalcVarKind.None,
                Entry = cardEntry,
                Type = CardType.Power,
                Rarity = CardRarity.Rare,
                Target = TargetType.Self,
                BaseCost = 1,
                UpgradedCost = 1,
                BaseStarCost = -1,
                BaseKeywords = 0,
                BaseDamage = 0,
                UpgradedDamage = 0,
                BaseBlock = 0,
                UpgradedBlock = 0,
                BaseMagic = 0,
                UpgradedMagic = 0,
                BaseHits = 1,
                UpgradedHits = 1,
                HookMask = HotHookMask.None,
                CanHealPlayer = true,
                CanGenerateUnknown = false,
                SetupWeight = 16,
                OpStart = 0,
                OpCount = 0,
                CalcVarKind = 0,
                CustomHandlerId = 0,
                // Ordinal-sorted (HotCombatEngine.FindNamedVarIndex binary-searches).
                OrderedVarNames = ["DiaoLingZhiWeiShengKaiPower", "HpLoss", "YuHePower"],
                BaseVarValues = [8m, 6m, 6m],
                UpgradedVarValues = [12m, 6m, 9m],
                IsAllowedInBlitz = true,
            },
            new HotCardDef
            {
                DefId = DiaoLingFillerDefId,
                CanonicalDefId = DiaoLingFillerDefId,
                CardId = HotCustomCardId.None,
                CustomCardId = HotCustomCardId.None,
                Domain = HotCardDomain.Silent,
                CalcVar = HotCalcVarKind.None,
                Entry = "SYNTH_FILLER_DIAOLING",
                Type = CardType.Skill,
                Rarity = CardRarity.Common,
                Target = TargetType.Self,
                BaseCost = 1,
                UpgradedCost = 1,
                BaseStarCost = -1,
                BaseKeywords = 0,
                BaseDamage = 0,
                UpgradedDamage = 0,
                BaseBlock = 0,
                UpgradedBlock = 0,
                BaseMagic = 0,
                UpgradedMagic = 0,
                BaseHits = 1,
                UpgradedHits = 1,
                HookMask = HotHookMask.None,
                CanHealPlayer = false,
                CanGenerateUnknown = false,
                SetupWeight = 1,
                OpStart = 0,
                OpCount = 0,
                CalcVarKind = 0,
                CustomHandlerId = 0,
                OrderedVarNames = [],
                BaseVarValues = [],
                UpgradedVarValues = [],
                IsAllowedInBlitz = true,
            },
        ];

        HotPowerDef[] powers =
        [
            null!,
            MakePower(DiaoLingYuHeDefId, yuHeEntry, HotHookMask.AfterDamageReceived, PowerType.Buff, canHeal: true, setupWeight: 18),
            MakePower(DiaoLingPowerDefId, powerEntry, HotHookMask.AfterCombatEnd, PowerType.Buff, canHeal: true, setupWeight: 16),
        ];

        ushort[] powerDefByPowerId = new ushort[Enum.GetValues<HotPowerId>().Length + 1];
        Dictionary<string, ushort> powerByEntry = new(StringComparer.Ordinal);
        for (int i = 1; i < powers.Length; i++)
        {
            int pid = (int)powers[i].PowerId;
            if ((uint)pid < (uint)powerDefByPowerId.Length)
                powerDefByPowerId[pid] = powers[i].DefId;
            powerByEntry[powers[i].Entry] = powers[i].DefId;
        }

        byte[][] relicHooksByBit = new byte[64][];
        for (int b = 0; b < relicHooksByBit.Length; b++)
            relicHooksByBit[b] = [];

        return new HotRules
        {
            Cards = cards,
            Powers = powers,
            Relics = [null!],
            Potions = [null!],
            Orbs = [null!],
            Enchantments = [null!],
            Afflictions = [null!],
            Monsters = [null!, monsterDef],
            EffectOps = [],
            MonsterMachines = [machine],
            CardDefIdByCardId = new ushort[(int)HotCustomCardId.Count],
            PowerDefIdByPowerId = powerDefByPowerId,
            ActiveRelicDefIds = [],
            ActiveRelics = [],
            StatefulRelicOrder = [],
            TrackedRelicOrder = [],
            RelicHooksByBit = relicHooksByBit,
            RelicDefIdToStateSlot = new Dictionary<ushort, byte>(),
            StaticRelicHookMask = 0,
            RulesSnapshot = new HotCombatRulesSnapshot(GameMode.Standard, 0, 0, null),
            MaxHandSize = 10,
            EncounterGoldForfeited = false,
            BaseMaxEnergy = 3,
            BaseHandDraw = 0,
            EnemySlotNames = ["E0"],
            EnemyMonsterEntries = ["SYNTH_IDLE_DIAOLING"],
            RootPets = [],
            RootAllyOwnerSlots = [],
            CoverageManifest = new HotCoverageManifest
            {
                SupportedCardDefs = cards.Select(_ => true).ToArray(),
                SupportedPowerDefs = powers.Select(_ => true).ToArray(),
                SupportedRelicDefs = [true],
                SupportedMonsterDefs = [true, true],
                IsRootFullySupported = true,
                UnsupportedReasons = [],
            },
            CardDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal)
            {
                [cardEntry] = DiaoLingCardDefId,
                ["SYNTH_FILLER_DIAOLING"] = DiaoLingFillerDefId,
            },
            PowerDefIdByEntry = powerByEntry,
            RelicDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal),
            MonsterDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal)
            {
                ["SYNTH_IDLE_DIAOLING"] = 1,
            },
        };
    }

    /// <summary>
    /// 合成一场"打死最后一个敌人即胜利"的战斗：手牌 1 张凋零（可换成预置若干层结束回血能力），
    /// 敌人 5 HP。返回 (打出后 hp, 能力层数, 愈合层数, 胜利 hp, 再次结算后的 hp)。
    /// </summary>
    private static (int HpAfterPlay, int PowerAmount, int YuHe, int VictoryHp, int VictoryHpRepeat)
        RunDiaoLingVictory(HotRules rules, bool playCard, byte upgradeLevel, int presetPowerAmount, int playerHp)
    {
        CombatHotState s = default;
        s.CombatFlags = HotCombatFlags.IsInProgress;
        s.CurrentSide = HotCombatSide.Player;
        s.PlayerPhase = (byte)PlayerTurnPhase.Play;
        s.RoundNumber = 1;
        s.PlayerTurnNumber = 1;
        s.Energy = 3;
        s.Counters[(int)HotCounterSlot.BaseMaxEnergy] = 3;
        s.Counters[(int)HotCounterSlot.BaseHandDraw] = 0;
        s.MaxHandSize = 10;
        s.NextCardUid = 50;
        s.Player = new HotCreature
        {
            CombatId = 1,
            CurrentHp = playerHp,
            MaxHp = 80,
            Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster | HotCreatureFlags.IsPlayer,
            SlotIdx = 0,
        };
        s.EnemyCount = 1;
        s.RosterCount = 1;
        s.ActiveEnemyRoster[0] = 0;
        s.Enemies[0] = new HotEnemy
        {
            Vital = new HotCreature
            {
                CombatId = 10,
                CurrentHp = 5,
                MaxHp = 200,
                Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster,
                SlotIdx = 3,
            },
            MonsterDefId = 1,
            CurrentMoveNode = 0,
            Flags = HotEnemyFlags.Awake,
        };

        // [Hand | Draw | Discard | Exhaust | Play]
        s.Cards[0] = new HotCard
        {
            CardDefId = DiaoLingCardDefId,
            BaseEnergyCost = 1,
            BaseStarCost = -1,
            UpgradeLevel = upgradeLevel,
        };
        s.HandCount = playCard ? (ushort)1 : (ushort)0;
        s.Cards[1] = new HotCard { CardDefId = DiaoLingFillerDefId, BaseEnergyCost = 1, BaseStarCost = -1 };
        s.DrawCount = 1;
        s.DiscardCount = 0;
        s.ExhaustCount = 0;
        s.PlayCount = 0;

        if (presetPowerAmount > 0)
        {
            s.Powers[0] = new HotPower
            {
                PowerDefId = DiaoLingPowerDefId,
                OwnerSlot = 0,
                ApplierSlot = 0,
                TargetSlot = 0,
                Amount = presetPowerAmount,
            };
            s.PowerCount = 1;
        }

        s.ActiveHookMask = HotCombatEngine.RecomputeActiveHookMask(in s, rules);

        HotColdSidecar? cold = null;
        HotExecScratch scratch = new();

        if (playCard)
        {
            HotStepResult step = HotCombatEngine.Step(ref s, ref cold, rules, scratch, HotAction.PlayCard(handIdx: 0, targetEnemySlot: -1));
            if (!step.Executed)
                throw new InvalidOperationException($"PlayCard 未执行: outcome={step.Outcome}");
            if (step.NeedsChoice)
                throw new InvalidOperationException("打出凋零时出现未预期的选牌分支。");
        }

        int hpAfterPlay = s.Player.CurrentHp;
        int powerIdx = HotCombatEngine.FindPowerIndex(in s, 0, DiaoLingPowerDefId);
        int powerAmount = powerIdx >= 0 ? s.Powers[powerIdx].Amount : 0;
        int yuHeIdx = HotCombatEngine.FindPowerIndex(in s, 0, DiaoLingYuHeDefId);
        int yuHe = yuHeIdx >= 0 ? s.Powers[yuHeIdx].Amount : 0;

        // 击杀最后一个敌人：KillCreature 只标 Victory，IsInProgress 仍为 true，随后 CheckWinCondition
        // 完成结算 —— 与搜索里每次 ExecuteAction 之后的收尾完全一致。
        HotCombatEngine.DealDamageInternal(
            ref s, ref cold, rules, scratch,
            dealerSlot: 0,
            targetSlot: 3,
            baseDamage: 200,
            isPoweredAttack: false,
            isUnblockable: true,
            cardIdx: -1,
            cardDefId: 0);

        if (!HotCombatEngine.CheckWinCondition(ref s, rules))
            throw new InvalidOperationException($"击杀最后一个敌人后未判定胜利: outcome={s.TerminalOutcome}");
        int victoryHp = s.Player.CurrentHp;

        HotCombatEngine.CheckWinCondition(ref s, rules);
        int victoryHpRepeat = s.Player.CurrentHp;

        return (hpAfterPlay, powerAmount, yuHe, victoryHp, victoryHpRepeat);
    }

    // ------------------------------------------------------------------
    // 不安之灯（UnsettlingLamp）翻倍"卡牌施加的敌方 debuff"
    // 来源问题包：CombatSolver-1.1.0-TEST_SUBJECT_BOSS-e16150ac6b4b40799be7896626e4fab7
    //   turn=3 SEARCH_REUSE_MISS diff_count=2
    //     field=relicCounters expected={...,UNSETTLING_LAMP/0/0} actual={...,UNSETTLING_LAMP/1/0}
    //     field=P[10] expected={1:SELEE-LIANG_ZI_TAN_SUO_POWER=2/0…} actual={…=4/0…}
    // 实机第 2 回合先打 华胥为实（叠加 2 层量子探索 → 灯翻倍成 4），再打 落英（+1）= 5 层，
    // 敌人回合结束量子探索 -1 → 第 3 回合开始 4 层；模拟只到 2（(2+1)-1），因为
    // ApplySeleePower 把"目标槽"当 applier 传进引擎，而灯的 BeforePowerAmountChanged
    // 要求 applier == 玩家(0) 才翻倍（RuinedHelmet 之外唯一读 applier 的翻倍类遗物）。
    // ------------------------------------------------------------------

    private const ushort LampHuaXuCardDefId = 1;
    private const ushort LampLuoYingCardDefId = 2;
    private const ushort LampFillerCardDefId = 3;
    private const ushort LampTanSuoPowerDefId = 1;
    private const ushort LampDieJiaPowerDefId = 2;
    private const ushort LampRelicDefId = 1;

    /// <summary>
    /// TC14 (CombatSolver 1.1.1): HotRootBuilder.PreRegisterPoolsAndTokens calls
    /// VanillaRootGate.CheckModelType directly for every eligible card in a generation pool.
    /// The compat gate must let Selee card types through there while still rejecting foreign mods.
    /// </summary>
    private static void RunPoolGateCases()
    {
        try
        {
            Type seleeCard = Type.GetType("Selee.SeleeCode.Cards.AnChao, Selee", throwOnError: true)!;
            VanillaRootGate.CheckModelType(seleeCard, "card_pool");
            Record("[TC14 pool gate] Selee card type allowed (no throw)");
            Check(true, "TC14 Selee card type passes VanillaRootGate.CheckModelType (card_pool)");

            bool foreignThrew = false;
            try
            {
                VanillaRootGate.CheckModelType(typeof(Program), "card_pool");
            }
            catch (CombatSolver.IncompatibleGameplayModException)
            {
                foreignThrew = true;
            }
            Record($"[TC14 pool gate] foreign type threw={foreignThrew} (expected True)");
            Check(foreignThrew, "TC14 foreign mod type still rejected by CheckModelType");

            MethodInfo? captureTitle = typeof(CombatSolver.SolverDisplayNames).GetMethod(
                "CaptureCanonicalTitle",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            Patches? titlePatches = captureTitle == null ? null : Harmony.GetPatchInfo(captureTitle);
            int titlePrefixes = titlePatches?.Prefixes.Count(p => p.owner == "Selee.SolverCompat.OfflineTest") ?? 0;
            Record($"[TC15 card title] CaptureCanonicalTitle found={captureTitle != null} compatPrefixes={titlePrefixes} (expected 1)");
            Check(captureTitle != null && titlePrefixes == 1,
                "TC15 SolverDisplayNames.CaptureCanonicalTitle is patched to include Selee card titles");
        }
        catch (Exception ex)
        {
            Record($"[TC14 pool gate] EXCEPTION {ex}");
            Check(false, "TC14 pool gate cases did not throw");
        }
    }

    private static void RunUnsettlingLampApplierCases(Assembly compat)
    {
        string huaXuEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Cards.HuaXuWeiShi");
        string luoYingEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Cards.LuoYing");
        string tanSuoEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.LiangZiTanSuoPower");
        string dieJiaEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.LiangZiDieJiaPower");

        try
        {
            HotRules rules = BuildLampRules(huaXuEntry, luoYingEntry, tanSuoEntry, dieJiaEntry);
            (int afterFirst, int afterSecond, int lampCurrent, int applier) = RunLampCardPlays(rules);

            Record("");
            Record($"[TC12 修复后] 华胥为实后量子探索={afterFirst} (期望 4)  两张后={afterSecond} (期望 5)  " +
                $"不安之灯已触发={lampCurrent} (期望 1)  量子探索 applier={applier} (期望 0)");
            Check(afterFirst == 4, "TC12 不安之灯把华胥为实的 2 层量子探索翻倍成 4 层");
            Check(afterSecond == 5, "TC12 灯只在第一张牌上结算一次：落英再 +1 = 5（实机 5 - 敌人回合末 1 = 问题包的 4）");
            Check(lampCurrent == 1, "TC12 不安之灯 _isFinishedTriggering 置位（relicCounters 的 Current=/1/，= 问题包 actual）");
            Check(applier == 0, "TC12 量子探索的 ApplierSlot 记的是施加者（玩家 0），不是目标槽 3");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC12 修复后] EXCEPTION {ex}");
            _failures++;
        }

        // 对照：把 applier 写回"目标槽"（修复前的 ApplySeleePower 行为）→ 复现问题包 expected。
        try
        {
            HotRules rules = BuildLampRules(huaXuEntry, luoYingEntry, tanSuoEntry, dieJiaEntry);
            (int stacks, int lampCurrent) = RunLampTanSuoWithApplier(rules, applierSlot: 3, amount: 2);

            Record("");
            Record($"[TC12 修复前对照] 量子探索={stacks} (期望 2)  不安之灯已触发={lampCurrent} (期望 0)");
            Check(stacks == 2, "TC12 对照：applier=目标槽时灯不翻倍 → 2 层，正是问题包 P 字段的 expected");
            Check(lampCurrent == 0, "TC12 对照：灯的位置保持 0，正是问题包 relicCounters 的 expected");
            Check(stacks != 4 && lampCurrent != 1,
                "TC12 对照与修复后的结果不同，说明这个用例确实能抓到这个适配缺陷");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC12 修复前对照] EXCEPTION {ex}");
            _failures++;
        }
    }

    private static HotRules BuildLampRules(string huaXuEntry, string luoYingEntry, string tanSuoEntry, string dieJiaEntry)
    {
        HotMonsterNode idleNode = new()
        {
            NodeId = 0,
            MoveId = "SYNTH_IDLE",
            NodeKind = HotMonsterNodeKind.Move,
            BaseDamage = 0,
            Repeats = 1,
            Attacks = [],
            NextNode = 0,
            BranchTargets = [],
            BranchWeights = [],
            BranchRepeatTypes = [],
            BranchMaxTimes = [],
            BranchCooldowns = [],
            Cooldown = 0,
            MustPerformOnceBeforeRepeat = false,
            CannotRepeat = false,
            ConditionalKind = HotMonsterConditionalKind.None,
            MoveEffects = [],
        };
        HotMonsterMachine machine = new()
        {
            MonsterDefId = 1,
            MonsterEntry = "SYNTH_IDLE_LAMP",
            InitialNode = 0,
            Nodes = [idleNode],
            NodeById = new Dictionary<string, short>(StringComparer.Ordinal) { ["SYNTH_IDLE"] = 0 },
        };
        HotMonsterDef monsterDef = new()
        {
            DefId = 1,
            Entry = "SYNTH_IDLE_LAMP",
            TypeName = "SynthIdleLamp",
            StateKind = HotMonsterStateKind.None,
            MachineIndex = 0,
        };

        HotCardDef[] cards =
        [
            null!,
            MakeLampCard(LampHuaXuCardDefId, huaXuEntry, CardType.Attack, baseCost: 1, baseDamage: 12, baseMagic: 0, "DieJiaLiangZiTanSuoPower", 2m),
            MakeLampCard(LampLuoYingCardDefId, luoYingEntry, CardType.Skill, baseCost: 0, baseDamage: 0, baseMagic: 1, null, 0m),
            MakeFillerCard(LampFillerCardDefId, "SYNTH_FILLER_LAMP"),
        ];

        HotPowerDef[] powers =
        [
            null!,
            new HotPowerDef
            {
                DefId = LampTanSuoPowerDefId,
                PowerId = HotPowerId.None,
                Entry = tanSuoEntry,
                Type = PowerType.Debuff,
                HookMask = HotHookMask.ModifyDamageMultiplicative | HotHookMask.AfterTurnEnd,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 10,
                OrderedVarNames = ["DamageDealtMultiplier", "DamageTakenMultiplier"],
                DefaultVarValues = [0.75m, 1.25m],
                StackType = PowerStackType.Counter,
            },
            // 叠加：只用于 H 的 dieJia 判定（配方按 Entry 查值），没有钩子。
            new HotPowerDef
            {
                DefId = LampDieJiaPowerDefId,
                PowerId = HotPowerId.None,
                Entry = dieJiaEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.None,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 18,
                OrderedVarNames = [],
                DefaultVarValues = [],
                StackType = PowerStackType.Counter,
            },
        ];

        // 不安之灯：stateful 遗物，钩子与 HotCatalog.Relics 里的定义一致。
        HotRelicDef[] relics =
        [
            null!,
            new HotRelicDef
            {
                DefId = LampRelicDefId,
                RelicId = HotRelicId.UnsettlingLamp,
                Entry = "UNSETTLING_LAMP",
                HookMask = HotHookMask.BeforeSideTurnStart | HotHookMask.BeforePowerAmountChanged
                    | HotHookMask.AfterCardPlayed | HotHookMask.AfterCombatEnd,
                IsStateful = true,
                IsTracked = false,
                CanHealPlayer = false,
                CanGenerateUnknown = false,
                SpecialKind = HotRelicSpecialKind.UnsettlingLamp,
            },
        ];

        byte[][] relicHooksByBit = new byte[64][];
        ulong staticRelicHookMask = 0;
        for (int b = 0; b < relicHooksByBit.Length; b++)
        {
            ulong bit = 1UL << b;
            relicHooksByBit[b] = (relics[LampRelicDefId].HookMask & (HotHookMask)bit) != 0 ? [0] : [];
            if (relicHooksByBit[b].Length != 0)
                staticRelicHookMask |= bit;
        }

        ushort[] powerDefByPowerId = new ushort[Enum.GetValues<HotPowerId>().Length + 1];
        Dictionary<string, ushort> powerByEntry = new(StringComparer.Ordinal);
        foreach (HotPowerDef power in powers)
        {
            if (power == null)
                continue;
            int pid = (int)power.PowerId;
            if ((uint)pid < (uint)powerDefByPowerId.Length)
                powerDefByPowerId[pid] = power.DefId;
            powerByEntry[power.Entry] = power.DefId;
        }

        Dictionary<string, ushort> cardByEntry = new(StringComparer.Ordinal);
        foreach (HotCardDef card in cards)
        {
            if (card != null)
                cardByEntry[card.Entry] = card.DefId;
        }

        return new HotRules
        {
            Cards = cards,
            Powers = powers,
            Relics = relics,
            Potions = [null!],
            Orbs = [null!],
            Enchantments = [null!],
            Afflictions = [null!],
            Monsters = [null!, monsterDef],
            EffectOps = [],
            MonsterMachines = [machine],
            CardDefIdByCardId = new ushort[(int)HotCustomCardId.Count],
            PowerDefIdByPowerId = powerDefByPowerId,
            ActiveRelicDefIds = [LampRelicDefId],
            ActiveRelics = [new HotActiveRelic(LampRelicDefId, 0)],
            StatefulRelicOrder = [0],
            TrackedRelicOrder = [],
            RelicHooksByBit = relicHooksByBit,
            RelicDefIdToStateSlot = new Dictionary<ushort, byte> { [LampRelicDefId] = 0 },
            StaticRelicHookMask = staticRelicHookMask,
            RulesSnapshot = new HotCombatRulesSnapshot(GameMode.Standard, 0, 0, null),
            MaxHandSize = 10,
            EncounterGoldForfeited = false,
            BaseMaxEnergy = 3,
            BaseHandDraw = 0,
            EnemySlotNames = ["E0"],
            EnemyMonsterEntries = ["SYNTH_IDLE_LAMP"],
            RootPets = [],
            RootAllyOwnerSlots = [],
            CoverageManifest = new HotCoverageManifest
            {
                SupportedCardDefs = cards.Select(_ => true).ToArray(),
                SupportedPowerDefs = powers.Select(_ => true).ToArray(),
                SupportedRelicDefs = [true, true],
                SupportedMonsterDefs = [true, true],
                IsRootFullySupported = true,
                UnsupportedReasons = [],
            },
            CardDefIdByEntry = cardByEntry,
            PowerDefIdByEntry = powerByEntry,
            RelicDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal) { ["UNSETTLING_LAMP"] = LampRelicDefId },
            MonsterDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal) { ["SYNTH_IDLE_LAMP"] = 1 },
        };
    }

    private static HotCardDef MakeLampCard(
        ushort defId,
        string entry,
        CardType type,
        int baseCost,
        int baseDamage,
        int baseMagic,
        string? varName,
        decimal varValue)
    {
        string[] varNames = varName == null ? [] : [varName];
        decimal[] varValues = varName == null ? [] : [varValue];
        return new HotCardDef
        {
            DefId = defId,
            CanonicalDefId = defId,
            CardId = HotCustomCardId.None,
            CustomCardId = HotCustomCardId.None,
            Domain = HotCardDomain.Silent,
            CalcVar = HotCalcVarKind.None,
            Entry = entry,
            Type = type,
            Rarity = CardRarity.Common,
            Target = TargetType.AnyEnemy,
            BaseCost = (sbyte)baseCost,
            UpgradedCost = (sbyte)baseCost,
            BaseStarCost = -1,
            BaseKeywords = 0,
            BaseDamage = (short)baseDamage,
            UpgradedDamage = (short)baseDamage,
            BaseBlock = 0,
            UpgradedBlock = 0,
            BaseMagic = (short)baseMagic,
            UpgradedMagic = (short)baseMagic,
            BaseHits = 1,
            UpgradedHits = 1,
            HookMask = HotHookMask.None,
            CanHealPlayer = false,
            CanGenerateUnknown = false,
            SetupWeight = 10,
            OpStart = 0,
            OpCount = 0,
            CalcVarKind = 0,
            CustomHandlerId = 0,
            OrderedVarNames = varNames,
            BaseVarValues = varValues,
            UpgradedVarValues = varValues,
            IsAllowedInBlitz = true,
        };
    }

    /// <summary>回合内先打 华胥为实（叠加 2 层量子探索），再打 落英（+1）。</summary>
    private static (int AfterFirst, int AfterSecond, int LampCurrent, int Applier) RunLampCardPlays(HotRules rules)
    {
        CombatHotState s = BuildLampState(rules);
        HotColdSidecar? cold = null;
        HotExecScratch scratch = new();

        HotStepResult first = HotCombatEngine.Step(ref s, ref cold, rules, scratch, HotAction.PlayCard(handIdx: 0, targetEnemySlot: 0));
        if (!first.Executed)
            throw new InvalidOperationException($"PlayCard(华胥为实) 未执行: outcome={first.Outcome}");
        if (first.NeedsChoice)
            throw new InvalidOperationException("华胥为实出现未预期的选牌分支。");

        int tanSuoIdx = HotCombatEngine.FindPowerIndex(in s, 3, LampTanSuoPowerDefId);
        int afterFirst = tanSuoIdx >= 0 ? s.Powers[tanSuoIdx].Amount : 0;
        int applier = tanSuoIdx >= 0 ? s.Powers[tanSuoIdx].ApplierSlot : -1;
        int lampCurrent = s.RelicStates[0].Current;

        HotStepResult second = HotCombatEngine.Step(ref s, ref cold, rules, scratch, HotAction.PlayCard(handIdx: 0, targetEnemySlot: 0));
        if (!second.Executed)
            throw new InvalidOperationException($"PlayCard(落英) 未执行: outcome={second.Outcome}");
        if (second.NeedsChoice)
            throw new InvalidOperationException("落英出现未预期的选牌分支。");

        tanSuoIdx = HotCombatEngine.FindPowerIndex(in s, 3, LampTanSuoPowerDefId);
        int afterSecond = tanSuoIdx >= 0 ? s.Powers[tanSuoIdx].Amount : 0;
        return (afterFirst, afterSecond, lampCurrent, applier);
    }

    /// <summary>修复前对照：直接用目标槽当 applier（ApplySeleePower 旧写法）。</summary>
    private static (int Stacks, int LampCurrent) RunLampTanSuoWithApplier(HotRules rules, byte applierSlot, int amount)
    {
        CombatHotState s = BuildLampState(rules);
        HotColdSidecar? cold = null;
        HotExecScratch scratch = new();

        HotCombatEngine.ApplyPower(ref s, ref cold, rules, scratch, ownerSlot: 3, applierSlot, LampTanSuoPowerDefId, amount, isCardSource: true);

        int tanSuoIdx = HotCombatEngine.FindPowerIndex(in s, 3, LampTanSuoPowerDefId);
        return (tanSuoIdx >= 0 ? s.Powers[tanSuoIdx].Amount : 0, s.RelicStates[0].Current);
    }

    private static CombatHotState BuildLampState(HotRules rules)
    {
        CombatHotState s = default;
        s.CombatFlags = HotCombatFlags.IsInProgress;
        s.CurrentSide = HotCombatSide.Player;
        s.PlayerPhase = (byte)PlayerTurnPhase.Play;
        s.RoundNumber = 2;
        s.PlayerTurnNumber = 2;
        s.Energy = 3;
        s.Counters[(int)HotCounterSlot.BaseMaxEnergy] = 3;
        s.Counters[(int)HotCounterSlot.BaseHandDraw] = 5;
        s.MaxHandSize = 10;
        s.NextCardUid = 50;
        s.Player = new HotCreature
        {
            CombatId = 1,
            CurrentHp = 82,
            MaxHp = 82,
            Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster | HotCreatureFlags.IsPlayer,
            SlotIdx = 0,
        };
        s.EnemyCount = 1;
        s.RosterCount = 1;
        s.ActiveEnemyRoster[0] = 0;
        s.Enemies[0] = new HotEnemy
        {
            Vital = new HotCreature
            {
                CombatId = 10,
                CurrentHp = 200,
                MaxHp = 200,
                Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster,
                SlotIdx = 3,
            },
            MonsterDefId = 1,
            CurrentMoveNode = 0,
            Flags = HotEnemyFlags.Awake,
        };

        // [Hand | Draw | Discard | Exhaust | Play]：手牌 = 华胥为实 / 落英
        s.Cards[0] = new HotCard { CardDefId = LampHuaXuCardDefId, BaseEnergyCost = 1, BaseStarCost = -1 };
        s.Cards[1] = new HotCard { CardDefId = LampLuoYingCardDefId, BaseEnergyCost = 0, BaseStarCost = -1 };
        s.HandCount = 2;
        s.Cards[2] = new HotCard { CardDefId = LampFillerCardDefId, BaseEnergyCost = 1, BaseStarCost = -1 };
        s.DrawCount = 1;
        s.DiscardCount = 0;
        s.ExhaustCount = 0;
        s.PlayCount = 0;

        s.Powers[0] = new HotPower
        {
            PowerDefId = LampDieJiaPowerDefId,
            OwnerSlot = 0,
            ApplierSlot = 0,
            TargetSlot = 0,
            Amount = 5,
        };
        s.PowerCount = 1;

        s.RelicStateCount = 1;
        s.RelicStates[0] = new HotRelicState { Current = 0, PreviousOrAux = 0 };

        s.ActiveHookMask = HotCombatEngine.RecomputeActiveHookMask(in s, rules);
        return s;
    }

    // ------------------------------------------------------------------
    // 实例化能力(Instanced)的自我扣层
    // 来源：问题包（日志）CombatSolver-1.1.0-TEST_SUBJECT_BOSS 第 7 回合 SEARCH_REUSE_MISS
    //   field=P[1] expected={0:SELEE-QI_QUAN_SUI_HAI_POWER=6/0} actual={0:...=1/0}
    //   expected_count=7 actual_count=8（实机同时存在 1 与 5 两层）
    // 实机：七拳碎海/灵羽沐心是 PowerInstanceType.Instanced，PowerCmd.Decrement(this) 只扣
    // 拿到钩子的那一条；旧配方用 FindPowerIndex + SetPowerAmount 永远扣第一条，于是
    // {2,6} 在两张攻击牌后塌成 {6}（数值总和一致，但实例结构不同 → 指纹不一致重算）。
    // ------------------------------------------------------------------

    private const ushort InstCardDefId = 1;
    private const ushort InstQiQuanDefId = 1;
    private const ushort InstLingYuDefId = 2;
    private const ushort InstNengJiDefId = 3;

    private static void RunInstancedPowerDecrementCases(Assembly compat)
    {
        string qiQuanEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.QiQuanSuiHaiPower");
        string lingYuEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.LingYuMuXinPower");
        string nengJiEntry = SeleeEntryOf(compat, "Selee.SeleeCode.Powers.XingHuanNengJiPower");

        try
        {
            HotRules rules = BuildInstancedPowerRules(qiQuanEntry, lingYuEntry, nengJiEntry);
            (int qiCount, int qiFirst, int qiSecond) = RunInstancedDecrement(rules, InstQiQuanDefId);
            Record("");
            Record($"[TC13 七拳碎海] 实例数={qiCount} (期望 2)  层数={qiFirst}/{qiSecond} (期望 1/5)");
            Check(qiCount == 2, "TC13 七拳碎海：一张攻击牌后仍保留两条实例（旧实现塌成 1 条）");
            Check(qiFirst == 1 && qiSecond == 5, "TC13 七拳碎海：两条实例各自从 2/6 扣到 1/5（实机 turn=7 的 actual）");

            (int lingCount, int lingFirst, int lingSecond, int nengJi) =
                RunLingYuDecrement(rules);
            Record($"[TC13 灵羽沐心] 实例数={lingCount} (期望 2)  层数={lingFirst}/{lingSecond} (期望 1/5)  星环能级={nengJi} (期望 20)");
            Check(lingCount == 2, "TC13 灵羽沐心：同样按实例各自扣层，不塌成一条");
            Check(lingFirst == 1 && lingSecond == 5, "TC13 灵羽沐心：2/6 → 1/5");
            Check(nengJi == 20, "TC13 灵羽沐心：两条实例各发放 10 星环能级（先发放再扣层）");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC13 实例化能力扣层] EXCEPTION {ex}");
            _failures++;
        }

        // 对照：旧实现（FindPowerIndex + SetPowerAmount）在同样输入下会塌成单条 6 层。
        try
        {
            HotRules rules = BuildInstancedPowerRules(qiQuanEntry, lingYuEntry, nengJiEntry);
            CombatHotState s = BuildInstancedState(rules, InstQiQuanDefId, firstAmount: 2, secondAmount: 6);
            for (int i = 0; i < 2; i++)
            {
                int idx = HotCombatEngine.FindPowerIndex(in s, 0, InstQiQuanDefId);
                if (idx >= 0 && s.Powers[idx].Amount > 0)
                    HotCombatEngine.SetPowerAmount(ref s, rules, 0, InstQiQuanDefId, s.Powers[idx].Amount - 1);
            }

            (int legacyCount, int legacyAmount) = CollectInstanceSummary(in s, InstQiQuanDefId);
            Record("");
            Record($"[TC13 旧实现对照] 实例数={legacyCount} (期望 1)  层数={legacyAmount} (期望 6)");
            Check(legacyCount == 1 && legacyAmount == 6,
                "TC13 对照：FindPowerIndex 旧实现把 2/6 塌成单条 6（问题包 expected 的形态）");
            Check(legacyCount != 2,
                "TC13 对照与修复后结果不同：本用例确实能抓住实例塌缩缺陷");
        }
        catch (Exception ex)
        {
            Record("");
            Record($"[TC13 旧实现对照] EXCEPTION {ex}");
            _failures++;
        }
    }

    private static (int Count, int First, int Second) RunInstancedDecrement(HotRules rules, ushort defId)
    {
        CombatHotState s = BuildInstancedState(rules, defId, firstAmount: 2, secondAmount: 6);
        HotColdSidecar? cold = null;
        HotExecScratch scratch = new();
        HotStepResult step = HotCombatEngine.Step(ref s, ref cold, rules, scratch, HotAction.PlayCard(handIdx: 0, targetEnemySlot: 0));
        if (!step.Executed)
            throw new InvalidOperationException($"PlayCard(攻击填充牌) 未执行: outcome={step.Outcome}");
        if (step.NeedsChoice)
            throw new InvalidOperationException("攻击填充牌出现未预期的选牌分支。");
        (int count, int first, int second) = CollectInstances(in s, defId);
        return (count, first, second);
    }

    private static (int Count, int First, int Second, int NengJi) RunLingYuDecrement(HotRules rules)
    {
        CombatHotState s = BuildInstancedState(rules, InstLingYuDefId, firstAmount: 2, secondAmount: 6);
        HotColdSidecar? cold = null;
        HotExecScratch scratch = new();
        HotStepResult step = HotCombatEngine.Step(ref s, ref cold, rules, scratch, HotAction.PlayCard(handIdx: 0, targetEnemySlot: 0));
        if (!step.Executed)
            throw new InvalidOperationException($"PlayCard(攻击填充牌) 未执行: outcome={step.Outcome}");
        if (step.NeedsChoice)
            throw new InvalidOperationException("攻击填充牌出现未预期的选牌分支。");
        (int count, int first, int second) = CollectInstances(in s, InstLingYuDefId);
        return (count, first, second, HotCombatEngine.GetPowerAmount(in s, 0, InstNengJiDefId));
    }

    private static (int Count, int First, int Second) CollectInstances(in CombatHotState s, ushort defId)
    {
        int count = 0, first = 0, second = 0;
        for (int i = 0; i < s.PowerCount; i++)
        {
            if (s.Powers[i].OwnerSlot != 0 || s.Powers[i].PowerDefId != defId)
                continue;
            count++;
            if (count == 1) first = s.Powers[i].Amount;
            else if (count == 2) second = s.Powers[i].Amount;
        }
        return (count, first, second);
    }

    private static (int Count, int Amount) CollectInstanceSummary(in CombatHotState s, ushort defId)
    {
        int count = 0, amount = 0;
        for (int i = 0; i < s.PowerCount; i++)
        {
            if (s.Powers[i].OwnerSlot != 0 || s.Powers[i].PowerDefId != defId)
                continue;
            count++;
            amount = s.Powers[i].Amount;
        }
        return (count, amount);
    }

    private static HotRules BuildInstancedPowerRules(string qiQuanEntry, string lingYuEntry, string nengJiEntry)
    {
        HotMonsterNode idleNode = new()
        {
            NodeId = 0,
            MoveId = "SYNTH_IDLE",
            NodeKind = HotMonsterNodeKind.Move,
            BaseDamage = 0,
            Repeats = 1,
            Attacks = [],
            NextNode = 0,
            BranchTargets = [],
            BranchWeights = [],
            BranchRepeatTypes = [],
            BranchMaxTimes = [],
            BranchCooldowns = [],
            Cooldown = 0,
            MustPerformOnceBeforeRepeat = false,
            CannotRepeat = false,
            ConditionalKind = HotMonsterConditionalKind.None,
            MoveEffects = [],
        };
        HotMonsterMachine machine = new()
        {
            MonsterDefId = 1,
            MonsterEntry = "SYNTH_IDLE_INSTANCED",
            InitialNode = 0,
            Nodes = [idleNode],
            NodeById = new Dictionary<string, short>(StringComparer.Ordinal) { ["SYNTH_IDLE"] = 0 },
        };
        HotMonsterDef monsterDef = new()
        {
            DefId = 1,
            Entry = "SYNTH_IDLE_INSTANCED",
            TypeName = "SynthIdleInstanced",
            StateKind = HotMonsterStateKind.None,
            MachineIndex = 0,
        };

        HotCardDef[] cards =
        [
            null!,
            MakeLampCard(InstCardDefId, "SYNTH_INSTANCED_ATTACK", CardType.Attack, baseCost: 0, baseDamage: 0, baseMagic: 0, null, 0m),
        ];

        HotPowerDef[] powers =
        [
            null!,
            new HotPowerDef
            {
                DefId = InstQiQuanDefId,
                PowerId = HotPowerId.None,
                Entry = qiQuanEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.ModifyDamageAdditive | HotHookMask.AfterCardPlayed,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 18,
                OrderedVarNames = ["DamageAdd", "LastDamageAdd"],
                DefaultVarValues = [2m, 10m],
                StackType = PowerStackType.Counter,
                InstanceType = PowerInstanceType.Instanced,
            },
            new HotPowerDef
            {
                DefId = InstLingYuDefId,
                PowerId = HotPowerId.None,
                Entry = lingYuEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.AfterCardPlayed,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 16,
                OrderedVarNames = ["XingHuanNengJi"],
                DefaultVarValues = [10m],
                StackType = PowerStackType.Counter,
                InstanceType = PowerInstanceType.Instanced,
            },
            new HotPowerDef
            {
                DefId = InstNengJiDefId,
                PowerId = HotPowerId.None,
                Entry = nengJiEntry,
                Type = PowerType.Buff,
                HookMask = HotHookMask.AfterPowerAmountChanged,
                CanHealPlayer = false,
                HasRelevantTurnStartAmount = false,
                HasRelevantSkipDurationTick = false,
                SetupWeight = 18,
                OrderedVarNames = ["Threshold"],
                DefaultVarValues = [100m],
                StackType = PowerStackType.Counter,
                InstanceType = PowerInstanceType.None,
            },
        ];

        byte[][] relicHooksByBit = new byte[64][];
        for (int b = 0; b < relicHooksByBit.Length; b++)
            relicHooksByBit[b] = [];

        ushort[] powerDefByPowerId = new ushort[Enum.GetValues<HotPowerId>().Length + 1];
        Dictionary<string, ushort> powerByEntry = new(StringComparer.Ordinal);
        foreach (HotPowerDef power in powers)
        {
            if (power == null)
                continue;
            int pid = (int)power.PowerId;
            if ((uint)pid < (uint)powerDefByPowerId.Length)
                powerDefByPowerId[pid] = power.DefId;
            powerByEntry[power.Entry] = power.DefId;
        }

        Dictionary<string, ushort> cardByEntry = new(StringComparer.Ordinal);
        foreach (HotCardDef card in cards)
        {
            if (card != null)
                cardByEntry[card.Entry] = card.DefId;
        }

        return new HotRules
        {
            Cards = cards,
            Powers = powers,
            Relics = [null!],
            Potions = [null!],
            Orbs = [null!],
            Enchantments = [null!],
            Afflictions = [null!],
            Monsters = [null!, monsterDef],
            EffectOps = [],
            MonsterMachines = [machine],
            CardDefIdByCardId = new ushort[(int)HotCustomCardId.Count],
            PowerDefIdByPowerId = powerDefByPowerId,
            ActiveRelicDefIds = [],
            ActiveRelics = [],
            StatefulRelicOrder = [],
            TrackedRelicOrder = [],
            RelicHooksByBit = relicHooksByBit,
            RelicDefIdToStateSlot = new Dictionary<ushort, byte>(),
            StaticRelicHookMask = 0,
            RulesSnapshot = new HotCombatRulesSnapshot(GameMode.Standard, 0, 0, null),
            MaxHandSize = 10,
            EncounterGoldForfeited = false,
            BaseMaxEnergy = 3,
            BaseHandDraw = 0,
            EnemySlotNames = ["E0"],
            EnemyMonsterEntries = ["SYNTH_IDLE_INSTANCED"],
            RootPets = [],
            RootAllyOwnerSlots = [],
            CoverageManifest = new HotCoverageManifest
            {
                SupportedCardDefs = cards.Select(_ => true).ToArray(),
                SupportedPowerDefs = powers.Select(_ => true).ToArray(),
                SupportedRelicDefs = [true],
                SupportedMonsterDefs = [true, true],
                IsRootFullySupported = true,
                UnsupportedReasons = [],
            },
            CardDefIdByEntry = cardByEntry,
            PowerDefIdByEntry = powerByEntry,
            RelicDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal),
            MonsterDefIdByEntry = new Dictionary<string, ushort>(StringComparer.Ordinal) { ["SYNTH_IDLE_INSTANCED"] = 1 },
        };
    }

    private static CombatHotState BuildInstancedState(HotRules rules, ushort powerDefId, int firstAmount, int secondAmount)
    {
        CombatHotState s = default;
        s.CombatFlags = HotCombatFlags.IsInProgress;
        s.CurrentSide = HotCombatSide.Player;
        s.PlayerPhase = (byte)PlayerTurnPhase.Play;
        s.RoundNumber = 7;
        s.PlayerTurnNumber = 7;
        s.Energy = 3;
        s.Counters[(int)HotCounterSlot.BaseMaxEnergy] = 3;
        s.Counters[(int)HotCounterSlot.BaseHandDraw] = 5;
        s.MaxHandSize = 10;
        s.NextCardUid = 50;
        s.Player = new HotCreature
        {
            CombatId = 1,
            CurrentHp = 82,
            MaxHp = 82,
            Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster | HotCreatureFlags.IsPlayer,
            SlotIdx = 0,
        };
        s.EnemyCount = 1;
        s.RosterCount = 1;
        s.ActiveEnemyRoster[0] = 0;
        s.Enemies[0] = new HotEnemy
        {
            Vital = new HotCreature
            {
                CombatId = 10,
                CurrentHp = 200,
                MaxHp = 200,
                Flags = HotCreatureFlags.Alive | HotCreatureFlags.ActiveInRoster,
                SlotIdx = 3,
            },
            MonsterDefId = 1,
            CurrentMoveNode = 0,
            Flags = HotEnemyFlags.Awake,
        };

        // [Hand | Draw | Discard | Exhaust | Play]：手牌一张 0 费攻击牌（无配方，只负责触发钩子）。
        s.Cards[0] = new HotCard { CardDefId = InstCardDefId, BaseEnergyCost = 0, BaseStarCost = -1 };
        s.HandCount = 1;
        s.DrawCount = 0;
        s.DiscardCount = 0;
        s.ExhaustCount = 0;
        s.PlayCount = 0;

        s.Powers[0] = new HotPower
        {
            PowerDefId = powerDefId,
            OwnerSlot = 0,
            ApplierSlot = 0,
            TargetSlot = 0,
            Flags = HotPowerFlags.Instanced,
            Amount = firstAmount,
            Aux0 = powerDefId == InstLingYuDefId ? 10 : 2,
            Aux1 = 10,
        };
        s.Powers[1] = new HotPower
        {
            PowerDefId = powerDefId,
            OwnerSlot = 0,
            ApplierSlot = 0,
            TargetSlot = 0,
            Flags = HotPowerFlags.Instanced,
            Amount = secondAmount,
            Aux0 = powerDefId == InstLingYuDefId ? 10 : 2,
            Aux1 = 10,
        };
        s.PowerCount = 2;

        s.ActiveHookMask = HotCombatEngine.RecomputeActiveHookMask(in s, rules);
        return s;
    }

    // ------------------------------------------------------------------
    // 工具
    // ------------------------------------------------------------------

    private static Assembly LoadAssembly(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"找不到程序集：{path}");
        return AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(path));
    }

    private static readonly Dictionary<string, string> ResolvedPathCache = new(StringComparer.OrdinalIgnoreCase);

    private static Assembly? ResolveAssembly(AssemblyLoadContext context, AssemblyName name, string dataDir, string modsPath)
    {
        string? simple = name.Name;
        if (string.IsNullOrEmpty(simple))
            return null;

        lock (ResolvedPathCache)
        {
            if (!ResolvedPathCache.TryGetValue(simple, out string? path))
            {
                path = FindAssemblyFile(simple, dataDir, modsPath);
                ResolvedPathCache[simple] = path ?? string.Empty;
            }
            if (string.IsNullOrEmpty(path))
                return null;
            return context.LoadFromAssemblyPath(path);
        }
    }

    /// <summary>按名字在 游戏 data 目录 / mods 目录 / Steam 创意工坊 里查找依赖 dll（Harmony 解析 IL 操作数时需要）。</summary>
    private static string? FindAssemblyFile(string simpleName, string dataDir, string modsPath)
    {
        string fileName = simpleName + ".dll";
        string candidate = Path.Combine(dataDir, fileName);
        if (File.Exists(candidate))
            return candidate;
        if (Directory.Exists(modsPath))
        {
            string? local = Directory.EnumerateFiles(modsPath, fileName, SearchOption.AllDirectories).FirstOrDefault();
            if (local != null)
                return local;
        }
        string? workshop = FindWorkshopRoot(dataDir);
        if (workshop != null)
            return Directory.EnumerateFiles(workshop, fileName, SearchOption.AllDirectories).FirstOrDefault();
        return null;
    }

    private static string? FindWorkshopRoot(string dataDir)
    {
        string gameDir = Path.GetFullPath(Path.Combine(dataDir, ".."));
        string steamApps = Path.GetFullPath(Path.Combine(gameDir, "..", ".."));
        string workshop = Path.Combine(steamApps, "workshop", "content", "2868840");
        return Directory.Exists(workshop) ? workshop : null;
    }

    private static string? FindBaseLib(string modsPath, string dataDir)
    {
        // 1) 本地 mods 目录
        if (Directory.Exists(modsPath))
        {
            string? local = Directory.EnumerateFiles(modsPath, "BaseLib.dll", SearchOption.AllDirectories).FirstOrDefault();
            if (local != null)
                return local;
        }

        // 2) Steam 创意工坊：<steamapps>/workshop/content/2868840/<publishedId>/BaseLib/BaseLib.dll
        string gameDir = Path.GetFullPath(Path.Combine(dataDir, ".."));
        string steamApps = Path.GetFullPath(Path.Combine(gameDir, "..", ".."));
        string workshop = Path.Combine(steamApps, "workshop", "content", "2868840");
        if (Directory.Exists(workshop))
        {
            string? found = Directory.EnumerateFiles(workshop, "BaseLib.dll", SearchOption.AllDirectories).FirstOrDefault();
            if (found != null)
                return found;
        }
        return null;
    }

    private static void Record(string line)
    {
        Console.WriteLine(line);
        Transcript.Add(line);
    }

    private static void Check(bool condition, string message)
    {
        Record((condition ? "  PASS " : "  FAIL ") + message);
        if (!condition)
            _failures++;
    }
}



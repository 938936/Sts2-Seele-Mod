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

        Record("适配层：SeleeCard/Power/RelicRecipes.RegisterAll() + SolverCompatPatches.Apply() 完成");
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



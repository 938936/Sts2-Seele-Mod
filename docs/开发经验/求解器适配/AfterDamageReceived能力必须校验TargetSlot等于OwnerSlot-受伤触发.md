# AfterDamageReceived类能力必须校验TargetSlot等于自身拥有者

**用户需求：** 能力监听“受到伤害”类钩子（`AfterDamageReceived`）实现受伤触发效果（如愈合：受伤时治疗并消耗层数）。

**实现方案：** `AfterDamageReceived` 是全局广播钩子——任何单位受伤都会派发给所有挂该钩子的能力实例。处理函数开头必须校验 `args.TargetSlot` 等于能力实例的 `OwnerSlot`，否则“玩家攻击敌人”（敌人受伤）也会误触发玩家身上的该能力。同时按需校验 `args.ActorSlot`（伤害来源）与当前回合侧（`s.CurrentSide`）。错误后果实例：愈合能力缺少 TargetSlot 校验时，玩家每次攻击都会消耗层数并虚假治疗，导致求解器模拟状态与实机偏离（预测 HP 高于实机），触发“预测状态与实机不一致”暂停。

```csharp
if (hook != HotHookMask.AfterDamageReceived || s.Powers[powerIdx].OwnerSlot != 0)
    return;
if (args.TargetSlot != s.Powers[powerIdx].OwnerSlot)
    return; // 只响应自身受到的伤害
if (!IsPlayerSide(in s) || args.UnblockedDamage <= 0)
    return;
```

**方案来源：** 求解器日志 `SEARCH_REUSE_MISS` 的 `STATE_DIFF` 字段级差异（`field=P[1] expected=... actual={0:SELEE-YU_HE_POWER=2}`）定位到模拟缺少愈合实例，再对照真实实现 `YuHePower.cs` 的 `target == base.Owner` 校验

# 检测能力存在与减少能力层数

**用户需求：** 实现"叠加"效果——当玩家拥有量子叠加能力时触发额外效果，触发后减少一层量子叠加

**实现方案：**

**检测能力是否存在：** 使用 `Creature.HasPower<T>()` 返回 bool，或 `Creature.GetPower<T>()` 获取能力实例（不存在则返回 null）。

```csharp
if (base.Owner.Creature.HasPower<LiangZiDieJiaPower>())
{ ... }

var power = base.Owner.Creature.GetPower<LiangZiDieJiaPower>();
if (power != null)
{ ... }
```

**减少能力层数：** 使用 `PowerCmd.Decrement(power)` 将能力层数减1。若减至0且能力为 Counter 类型，会自动移除。也可使用 `PowerCmd.ModifyAmount()` 减少任意层数，或 `PowerCmd.Remove<T>(creature)` 直接移除整个能力。

```csharp
var dieJiaPower = base.Owner.Creature.GetPower<LiangZiDieJiaPower>();
if (dieJiaPower != null)
{
    // 触发叠加效果...
    await PowerCmd.Decrement(dieJiaPower);
}
```

**方案来源：** 查找杀戮尖塔2游戏代码（参考 `Dismantle.cs` 的 `HasPower` 用法、`BurstPower.cs` 和 `OneTwoPunchPower.cs` 的 `PowerCmd.Decrement` 用法、`Expose.cs` 的 `PowerCmd.Remove` 用法）

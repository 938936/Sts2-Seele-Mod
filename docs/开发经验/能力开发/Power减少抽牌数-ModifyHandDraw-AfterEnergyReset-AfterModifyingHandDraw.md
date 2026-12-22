# Power中实现"减少抽牌数"效果

**用户需求：** 实现如"少抽1张牌"的效果，在回合开始时根据条件减少抽牌数量

**实现方案：** 在Power中重载 `ModifyHandDraw` 方法，返回减少后的抽牌数。参考原版 `MindRotPower` 的实现模式。

```csharp
public class X10ShiYanPower() : SeleePower
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;

    private int drawReduction = 0;

    // 在回合开始时计算需要减少的抽牌数
    public override async Task AfterEnergyReset(Player player)
    {
        if (player == base.Owner.Player)
        {
            drawReduction = base.Amount;
            var dieJiaPower = base.Owner.GetPower<LiangZiDieJiaPower>();
            if (dieJiaPower != null && dieJiaPower.Amount > 0)
            {
                int consume = Math.Min(dieJiaPower.Amount, drawReduction);
                Flash();
                await PowerCmd.ModifyAmount(new ThrowingPlayerChoiceContext(), dieJiaPower, -consume, base.Owner, null);
                drawReduction -= consume;
            }
        }
    }

    // 修改抽牌数量
    public override decimal ModifyHandDraw(Player player, decimal count)
    {
        if (player != base.Owner.Player || drawReduction <= 0) return count;
        return Math.Max(0m, count - drawReduction);
    }

    // 抽牌数修改生效后重置并播放动画
    public override Task AfterModifyingHandDraw()
    {
        if (drawReduction > 0)
        {
            Flash();
            drawReduction = 0;
        }
        return Task.CompletedTask;
    }
}
```

关键点：
- `ModifyHandDraw` 在 `CombatManager` 回合开始抽牌时调用，原始抽牌数为5，所有Power的 `ModifyHandDraw` 会依次链式调用
- 需要用实例字段（如 `drawReduction`）记录本次要减少的数量，而非直接用 `base.Amount`，因为抽牌时机晚于回合开始，中间可能有能力层数变化
- `AfterModifyingHandDraw` 在抽牌数最终确定后调用，用于播放动画和重置字段
- 原版 `MindRotPower` 是最直接的参考，它无条件减少 `Amount` 张抽牌；如果需要在抽牌前先消耗其他能力（如量子叠加），则需在 `AfterEnergyReset` 中提前处理
- `ModifyHandDraw` 返回值需用 `Math.Max(0m, ...)` 防止负数

**方案来源：** 查找杀戮尖塔2游戏代码（参考 `MindRotPower.cs` 的 `ModifyHandDraw` 实现）

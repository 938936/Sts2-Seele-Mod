# "下回合获得能力"的实现方式

**用户需求：** 创建"下回合获得N层量子叠加"效果的卡牌，能力在下一回合开始时才施加给玩家

**实现方案：** 创建一个对应的"NextTurn"版本的能力类，继承 `SeleePower`，在 `AfterSideTurnStart` 钩子中施加实际能力并移除自身。参考原版 `EnergyNextTurnPower`、`DrawCardsNextTurnPower` 等的模式。

```csharp
public class LiangZiDieJiaNextTurnPower() : SeleePower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (participants.Contains(base.Owner) && base.AmountOnTurnStart != 0)
        {
            Flash();
            await PowerCmd.Apply<LiangZiDieJiaPower>(new ThrowingPlayerChoiceContext(), base.Owner, base.Amount, base.Owner, null);
            await PowerCmd.Remove(this);
        }
    }
}
```

关键点：
- 使用 `AfterSideTurnStart` 而非 `AfterSideTurnEnd`，确保在回合开始时触发
- 使用 `base.AmountOnTurnStart != 0` 防止重复触发
- 在 `PowerCmd.Apply` 中使用 `ThrowingPlayerChoiceContext` 作为上下文（因为在能力钩子中没有现成的 `PlayerChoiceContext`）
- 两个能力（NextTurn版和实际版）都需要在本地化中添加条目，且NextTurn版也需要 `smartDescription`

**方案来源：** 查找杀戮尖塔2游戏代码（参考 `EnergyNextTurnPower.cs`、`DrawCardsNextTurnPower.cs` 的实现模式）

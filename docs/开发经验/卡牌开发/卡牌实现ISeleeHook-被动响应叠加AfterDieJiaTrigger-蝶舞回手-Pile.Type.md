# 卡牌实现ISeleeHook被动响应叠加事件

**用户需求：** 创建如"蝶舞"这样的卡牌——当其他卡牌触发叠加效果时，被动地将自身加入手牌

**实现方案：** 卡牌可以实现 `ISeleeHook` 接口，通过 `AfterDieJiaTrigger` 方法被动响应叠加事件。游戏引擎的 `IterateHookListeners()` 会遍历战斗中所有对象（包括所有牌堆中的卡牌），因此卡牌在任何牌堆中都能接收到事件通知。

```csharp
public class DieWu() : SeleeCard(0, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy), ISeleeHook
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [SeleeCardKeyword.DieJia];

    public async Task AfterDieJiaTrigger(Player owner, CardModel? triggerCard)
    {
        if (Pile?.Type != PileType.Hand)
        {
            await CardPileCmd.Add(this, PileType.Hand);
        }
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 正常打出效果，不含叠加逻辑
    }
}
```

关键点：
- `ISeleeHook.AfterDieJiaTrigger` 返回 `Task`（异步方法），支持在回调中执行异步操作
- "将这张牌放入手牌"指的是将卡牌自身移入手牌，而非生成复制。使用 `CardPileCmd.Add(this, PileType.Hand)` 实现
- 需要判断卡牌当前不在手牌中时才移入，使用 `Pile?.Type != PileType.Hand` 检查
- 只要卡牌描述中提到叠加效果，就应当添加 `DieJia`（叠加）关键字，以便玩家在游玩时看到对应的说明文本提示
- 需要引入命名空间 `MegaCrit.Sts2.Core.Models`（`CardModel` 所在命名空间）和 `MegaCrit.Sts2.Core.Entities.Players`（`Player` 所在命名空间）

**方案来源：** 用户提示

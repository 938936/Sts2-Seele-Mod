# X耗能卡牌在OnPlay中获取X值

**用户需求：** 创建X耗能卡牌，在打出时需要根据消耗的能量数量（X值）产生效果

**实现方案：** 在 `OnPlay` 方法中调用 `ResolveEnergyXValue()` 获取X值。该方法返回玩家实际消耗的能量数，并会经过遗物（如化学X）的修正。不要尝试从 `CardPlay` 对象上获取X值，`CardPlay` 没有 `EnergyCostX` 属性。

```csharp
protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
{
    int xValue = ResolveEnergyXValue();
    // 使用 xValue ...
}
```

**方案来源：** 查找杀戮尖塔2游戏代码（参考原版X费卡牌如 `Tempest.cs`、`MultiCast.cs`、`Whirlwind.cs` 等），构建发现 `CardPlay.EnergyCostX` 不存在后定位到正确方法

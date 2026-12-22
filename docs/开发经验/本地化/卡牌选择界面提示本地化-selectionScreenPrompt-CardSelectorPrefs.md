# 卡牌选择界面需添加selectionScreenPrompt本地化

**用户需求：** 使用 `CardSelectCmd.FromCombatPile` 或 `CardSelectCmd.FromHand` 等方法让玩家选择卡牌时，需要显示选择界面的提示文本

**实现方案：** `CardSelectorPrefs` 的第一个参数为 `prompt`，通常传入 `base.SelectionScreenPrompt`。该属性会自动读取本地化中 `{KEY}.selectionScreenPrompt` 的值。因此需要在本地化JSON中添加对应的条目。

```json
"SELEE-X10_SHI_YAN.selectionScreenPrompt": "选择最多{Cards:diff()}张牌打出"
```

```csharp
var selection = await CardSelectCmd.FromCombatPile(
    prefs: new CardSelectorPrefs(base.SelectionScreenPrompt, 0, count),
    context: choiceContext,
    pile: PileType.Draw.GetPile(base.Owner),
    player: base.Owner);
```

关键点：
- 本地化key格式为 `{卡牌本地化KEY}.selectionScreenPrompt`，例如 `SELEE-X10_SHI_YAN.selectionScreenPrompt`
- 提示文本中可使用动态变量（如 `{Cards:diff()}`）显示选择数量
- 如果不添加此本地化条目，选择界面的提示文本会显示为空或原始key

**方案来源：** 用户提示

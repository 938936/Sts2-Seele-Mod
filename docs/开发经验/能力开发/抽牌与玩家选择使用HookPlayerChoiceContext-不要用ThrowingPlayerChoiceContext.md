# 抽牌效果必须使用HookPlayerChoiceContext

**用户需求：** 在Power或Hook等没有玩家操作上下文的地方实现抽牌效果（`CardPileCmd.Draw`）

**实现方案：** 实现抽牌效果时，如果没有现成的 `PlayerChoiceContext`（如能力钩子、遗物钩子等），**不能使用 `ThrowingPlayerChoiceContext` 作为上下文**，必须使用 `HookPlayerChoiceContext`。`ThrowingPlayerChoiceContext` 在遇到需要玩家选取的操作时会抛出异常，而 `HookPlayerChoiceContext` 能正确处理玩家选取流程。

```csharp
// 错误：使用ThrowingPlayerChoiceContext — 若抽到的牌触发玩家选取效果则会报错
await CardPileCmd.Draw(new ThrowingPlayerChoiceContext(), count, player);

// 正确：使用HookPlayerChoiceContext
await CardPileCmd.Draw(new HookPlayerChoiceContext(owner, LocalContext.NetId ?? 0, GameActionType.Combat), count, owner);
```

关键点：
- `HookPlayerChoiceContext` 构造参数为 `(Player owner, int netId, GameActionType actionType)`
- `netId` 通过 `LocalContext.NetId ?? 0` 获取，需引入命名空间 `MegaCrit.Sts2.Core.Context`
- `GameActionType.Combat` 需引入命名空间 `MegaCrit.Sts2.Core.Entities.Multiplayer`
- 此规则同样适用于Hook方法中作为默认值的 `choiceContext` 参数——当 `choiceContext` 为 null 时的回退值也应使用 `HookPlayerChoiceContext`
- `ThrowingPlayerChoiceContext` 仅适用于确定不会触发玩家选取的操作（如 `PowerCmd.Apply`、`CreatureCmd.Damage` 等）

**方案来源：** 用户提示

# 多人游戏限定卡牌

**用户需求：** 创建仅在多人游戏模式下可用的卡牌

**实现方案：** 重载 `MultiplayerConstraint` 属性，返回 `CardMultiplayerConstraint.MultiplayerOnly`。该属性在卡牌开发skill中未提及，但原版联机卡牌（如 `BelieveInYou`、`HuddleUp`、`EnergySurge` 等）均使用此属性。

```csharp
public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
```

需要引入命名空间 `MegaCrit.Sts2.Core.GameActions.Multiplayer`。

**方案来源：** 查找杀戮尖塔2游戏代码（参考原版联机卡牌 `BelieveInYou.cs`、`HuddleUp.cs` 等）

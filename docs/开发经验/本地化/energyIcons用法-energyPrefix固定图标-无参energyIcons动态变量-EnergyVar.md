# 本地化描述中energyIcons的正确用法

**用户需求：** 在卡牌/能力本地化描述中显示能量图标

**实现方案：** `energyIcons` 有两种用法：

1. **显示固定N个能量图标**：`{energyPrefix:energyIcons(N)}`，必须使用 `energyPrefix` 作为前缀（固定写法），N为显示的能量图标数量
2. **基于变量值动态显示**：`{VarName:energyIcons()}`，无参形式，根据变量值显示对应数量的能量图标。VarName可以是任意变量名（能力层数可使用 `Amount`），但 `energyIcons()` 不能包含参数。代码中需使用对应类型的变量（如 `EnergyVar`）

```
固定3个图标：{energyPrefix:energyIcons(3)}
基于变量值：{Energy:energyIcons()}  — 需搭配 new EnergyVar(2)
能力层数显示：{Amount:energyIcons()}  — 基于能力层数显示
```

常见错误：
- 在 `energyIcons()` 中传入固定参数如 `energyIcons(1)` —— 无法显示图标，固定数量图标请使用 `energyPrefix`
- 显示固定数量时使用变量名代替 `energyPrefix` —— 前缀必须为 `energyPrefix`

**方案来源：** 用户提示

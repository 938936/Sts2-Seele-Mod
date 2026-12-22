# 卡牌描述中使用换行符换行

**用户需求：** 卡牌效果描述中需要换行显示（如"造成6点伤害"和"叠加：额外造成10点伤害"分两行显示）

**实现方案：** 在本地化JSON的描述文本中使用 `\n` 换行符。卡牌开发skill的模板和示例中未提及换行的写法。

```json
"SELEE-TAN_SUO_GONG_JI.description": "造成{Damage:diff()}点伤害。\n[gold]叠加[/gold]：额外造成{DieJiaDamage:diff()}点伤害。"
```

**方案来源：** 用户提示

# 能力效果实现优先参考设计文档能力sheet的描述

**用户需求：** 实现能力效果时，确定效果的实现方式

**实现方案：** 实现能力效果时，**应优先查询设计文档能力sheet页的"说明"和"备注"列**。设计文档中通常会包含能力的具体行为描述、触发条件、实现提示等关键信息。仅当设计文档无相关描述时，再参考现有模组能力或游戏本体能力的实现方式。

查询设计文档能力sheet的方式：

```bash
python .opencode/scripts/read_design_doc.py 能力 {能力名称}
```

返回结果包含"名称"、"说明"、"叠加方式"、"类型"、"备注"等字段。其中：

- **说明**列：能力的核心效果描述，通常包含触发条件、效果逻辑等，是实现的主要依据
- **备注**列：补充的实现细节，如特殊实现方式（`通过ISeleeHook.ModifyDieJiaBlockAdd实现`）、参考对象（`可参考遗物"恶魔之舌"的实现`）、特殊属性（`重复获得时生成独立能力；public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;`）等

**示例：** 设计文档中"星环盈余"的说明为"进入星环爆发状态时，获得X层星环能级\n星环爆发状态下再次进入时不触发"，备注为空。据此可直接确定实现方式为监听 `AfterPowerAmountChanged` 检测 `XingHuanBaoFaPower` 的施加，并通过 `power.Amount == amount` 判断是否为首次进入。

**方案来源：** 用户提示

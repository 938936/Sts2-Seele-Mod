# 叠加效果必须通过SeleeHook.AfterDieJiaTrigger触发

**用户需求：** 具有"叠加"额外效果的卡牌，在触发叠加效果后需要减少量子叠加层数，同时通知其他监听者（如"蝶舞"卡牌）

**实现方案：** 所有含有叠加额外效果的卡牌，在叠加效果执行完毕后，必须调用 `SeleeHook.AfterDieJiaTrigger(Owner, this)` 而非直接调用 `PowerCmd.Decrement`。`SeleeHook.AfterDieJiaTrigger` 内部会遍历所有 `ISeleeHook` 监听者通知叠加事件，然后再自动执行 `PowerCmd.Decrement` 减少量子叠加层数。

```csharp
// 错误：直接调用PowerCmd.Decrement
if (dieJiaPower != null)
{
    // 执行叠加额外效果...
    await PowerCmd.Decrement(dieJiaPower);
}

// 正确：通过SeleeHook触发，让监听者响应后再减少层数
if (dieJiaPower != null)
{
    // 执行叠加额外效果...
    await SeleeHook.AfterDieJiaTrigger(Owner, this);
}
```

关键点：
- `SeleeHook.AfterDieJiaTrigger` 的参数为 `(Player owner, CardModel? triggerCard)`，在卡牌中传入 `Owner` 和 `this`
- 该方法会先通知所有实现 `ISeleeHook` 的监听者，最后自动执行 `PowerCmd.Decrement` 减少一层量子叠加
- 监听者可以通过 `triggerCard` 参数判断是哪张卡牌触发的叠加效果

**方案来源：** 用户提示

# 叠加效果中能力层数减少的时序

**用户需求：** 具有"叠加"效果的卡牌，在触发叠加额外效果后减少量子叠加层数，需要确保层数减少在效果结算完成后触发

**实现方案：** `PowerCmd.Decrement` 应放在效果执行之后，而非之前。如果先减少层数再执行效果，可能导致其他依赖该能力层数的效果计算不正确。

```csharp
// 错误：先减少层数再执行效果
var dieJiaPower = base.Owner.Creature.GetPower<LiangZiDieJiaPower>();
if (dieJiaPower != null)
{
    damage += DynamicVars["DieJiaDamage"].BaseValue;
    await PowerCmd.Decrement(dieJiaPower);  // 先减少
}
await DamageCmd.Attack(damage)...  // 后执行效果

// 正确：先执行效果再减少层数
var dieJiaPower = base.Owner.Creature.GetPower<LiangZiDieJiaPower>();
if (dieJiaPower != null)
{
    damage += DynamicVars["DieJiaDamage"].BaseValue;
}
await DamageCmd.Attack(damage)...  // 先执行效果

if (dieJiaPower != null)
{
    await PowerCmd.Decrement(dieJiaPower);  // 后减少
}
```

注意：需要在效果执行前先获取能力引用并判断是否存在，将结果保存到局部变量，效果执行后再根据该变量决定是否减少层数。

**方案来源：** 用户提示

# BaseLib会给自定义模型的Entry增加根命名空间前缀

**用户需求：** 在适配层/工具代码中根据模型类型反查其 ModelId.Entry 字符串（例如在求解器适配层按 Entry 查找卡牌/能力定义）。

**实现方案：** BaseLib 通过 `PrefixIdPatch`（`[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.GetEntry))]`）给所有 `ICustomModel` 的 Entry 加上 `GetPrefix()` = 根命名空间大写 + `-`。对 `Selee.SeleeCode.Cards.SeleeDaJi`，Entry 是 `SELEE-SELEE_DA_JI` 而非 `SELEE_DA_JI`（游戏内 `card.Id.Entry`、AI Agent 显示的 `card_id` 均带此前缀）。跨模组通用实现：

```csharp
public static string EntryOf(Type type)
{
    string ns = type.Namespace ?? string.Empty;
    int dot = ns.IndexOf('.');
    string prefix = (dot < 0 ? ns : ns[..dot]).ToUpperInvariant() + "-";
    return prefix + StringHelper.Slugify(type.Name);
}
```

注意：本地化 key（`SELEE-TONG_YAO` 格式）与该 Entry 规则一致，不要把本地化 key 与 Entry 混同 但二者此处恰好同形。

**方案来源：** 查找BaseLib库代码（`Patches/Content/PrefixIdPatch.cs`、`Extensions/TypePrefix.cs`），对照游戏日志中 AI Agent 显示的 `card_id`

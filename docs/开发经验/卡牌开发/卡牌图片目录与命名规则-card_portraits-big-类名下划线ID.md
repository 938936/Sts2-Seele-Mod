# 卡牌图片目录与命名规则

**用户需求：** 了解卡牌图片文件的存放目录和命名规则，确保图片路径与代码生成的ID匹配

**实现方案：** 卡牌的 `Id.Entry` 会自动将类名转换为下划线写法，例如 `SeleeDaJi` 的ID为 `selee_da_ji`，而非简单的 `ToLowerInvariant()` 结果 `seleedaji`。`SeleeCard.cs` 中的 `CustomPortraitPath` 和 `PortraitPath` 使用 `Id.Entry.RemovePrefix().ToLowerInvariant()` 生成路径，最终结果已包含下划线。

卡牌图片需要放置在两个目录中：

| 目录 | 对应属性 | 用途 |
|------|----------|------|
| `Selee/images/card_portraits/` | `PortraitPath`（`.CardImagePath()`） | 小尺寸卡牌图，用于卡牌列表等 |
| `Selee/images/card_portraits/big/` | `CustomPortraitPath`（`.BigCardImagePath()`） | 大尺寸卡牌图，用于卡牌详情查看 |

两个目录中的图片文件名必须一致，命名规则为类名转下划线写法再加 `.png`：

```
类名 LiangZiHua     → 图片 liang_zi_hua.png
类名 TanSuoGongJi   → 图片 tan_suo_gong_ji.png
类名 SeleeDaJi      → 图片 selee_da_ji.png
类名 SeleeFangYu    → 图片 selee_fang_yu.png
```

新增卡牌时，需将图片同时拷贝到以上两个目录并按规则命名。

**方案来源：** 用户提示

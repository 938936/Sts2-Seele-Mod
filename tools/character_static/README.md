# 商店 / 休息处 / 联机宝箱（手）角色模型素材流水线

生成源图在 `source/`（`.gdignore`，不进 PCK）：

| 文件 | 来源 | 用途 |
| --- | --- | --- |
| `rest_site.png` | Updream `qwen-image-3.0-pro` 1K 绿幕 | 休息处坐姿 |
| `merchant.png` | Updream `qwen-image-3.0-pro` 1K 绿幕 | 商店站姿 |
| `hands_a.png` | Meowa `image-2.5` detailed 1K 4:3 透明底 | 左 point / 右 rock |
| `hands_b.png` | Meowa `image-2.5` detailed 1K 4:3 透明底 | 左 paper / 右 scissors |

## 流程

```powershell
python tools/character_static/process_sprites.py
python tools/character_static/build_scenes.py
godot --headless --import --path .
godot --headless --path . --script res://tools/character_static/validate_scenes.gd
dotnet build
dotnet publish -c Debug
```

## 输出

- `Selee/images/scenes/rest_site/selee_rest_site.{png,tscn}`（900×900，锚点 y=870）
- `Selee/images/scenes/merchant/selee_merchant.{png,tscn}`（800×1000，锚点 y=970）
- `Selee/images/charui/multiplayer_hand_selee_{point,rock,paper,scissors}.png`（424×1200，底部 110px 渐隐）

## 约定

- 休息处：`ControlRoot` 下放 `Visuals`、`Hitbox`、`SelectionReticle`、`ThoughtBubbleLeft/Right`，视觉在 `ControlRoot` 下以支持 `FlipX`。
- 商店：`AnimationPlayer` 在 `Visuals/Anim`，`autoplay="idle"`，另含 `die`；`SeleeMerchantCharacterPatch` 跳过原版 Spine `_Ready` 并把 `PlayAnimation` 转给该 `AnimationPlayer`。
- 手部：point 指尖对齐 `(163,10)`，其余按前臂中心对齐 x=197。

# 商店 / 休息处 / 联机宝箱（手）角色模型

**用户需求：** 为商店、休息处、联机宝箱（手）添加希儿模型，替换占位的亡灵契约师素材，参考现有战斗模型和 mod 内角色图片。

## 实现要点

1. **配置入口（`SeleeCode/Character/Selee.cs`）**
   - `CustomRestSiteAnimPath` → `Selee/images/scenes/rest_site/selee_rest_site.tscn`
   - `CustomMerchantAnimPath` → `Selee/images/scenes/merchant/selee_merchant.tscn`
   - `CustomArmPointing/Rock/Paper/ScissorsTexturePath` → `Selee/images/charui/multiplayer_hand_selee_{point,rock,paper,scissors}.png`（`CharacterUiPath()`）
   - 均为 BaseLib `CustomCharacterModel` 的虚属性，替换后 `PreloadManager` 预加载与 `NRestSiteCharacter` / `NMerchantCharacter` / `NHandImage` 都会使用自定义资源。
2. **场景约定**
   - **休息处**（`NRestSiteCharacterFactory`）：根 `Node2D`（position `(-2,42)`、scale `0.760006`）→ `ControlRoot` → `Visuals`（Shadow / Glow / Pivot/Body / Fx/Ambient / Anim）、`Hitbox`、`SelectionReticle`、`ThoughtBubbleLeft/Right`。视觉放在 `ControlRoot` 下，`NRestSiteCharacter.FlipX()` 翻转 `ControlRoot.scale.x` 时角色、命中框、思考气泡一起镜像。`Hitbox` 决定点击区域，`SelectionReticle` 由工厂把 `Control` 转成 `NSelectionReticle`。
   - **商店**（`NMerchantCharacterFactory`，`FlexibleStructure=true`）：转换后场景根 `SeleeMerchant` 会作为子节点挂在 `NMerchantCharacter` 下，因此 `AnimationPlayer` 实际路径是 `SeleeMerchant/Visuals/Anim`（不能只查 `Visuals/Anim`）。`NMerchantCharacter._Ready` 只对 Spine 播放 `relaxed_loop`，非 Spine 场景靠 `AnimationPlayer.autoplay="idle"`；同时提供 `die` 片段供游戏结束界面 `PlayAnimation("die")` 使用。角色组（Shadow / Glow / Pivot）在 `Visuals` 内整体偏移 `(-55, -120)`，让希儿站在商店地毯中央并与上方蝴蝶粒子对齐（Ambient 仍留在 `(0,-250)`）。
   - **BaseLib 3.4.10 坑**：`MerchantCharacterAnimPatch` 只对 `NodeFactory.CreateFromScene` 创建的节点放行，而 `CustomMerchantAnimPath` 走的是 `PackedScene.Instantiate` 自动转换（`CreatedFromFactory=false`），原版 `_Ready`/`PlayAnimation` 仍会执行 `new MegaSprite(GetChild(0))`，对非 Spine 的 `Visuals` 子节点抛 `Expected BoundObject to be a SpineSprite`（RitsuLib 同时装时日志更明显）。解决：`SeleeCode/Patch/SeleeMerchantCharacterPatch.cs` 对含 `SeleeMerchant/Visuals/Anim`（或递归 `Anim`）的 `NMerchantCharacter` 跳过 `_Ready`，并把 `PlayAnimation` 路由到该 `AnimationPlayer`（`relaxed_loop → idle`、`die → die`）。补丁只作用于带 `Anim` 的节点，不影响原版/其它 mod。
3. **素材流水线（`tools/character_static/`）**
   - 源图在 `tools/character_static/source/`（`.gdignore`，不进 PCK）：`rest_site.png`、`merchant.png` 为 Updream `qwen-image-3.0-pro` 1K 纯绿底（#00FF00）生成（各 30 积分，带战斗 idle 与 `星希模型.png` 两张参考图）；`hands_a.png` / `hands_b.png` 为 Meowa `image-2.5` detailed 1K 4:3 原生透明底生成（各 7 积分，参考 `anim/idle.png`，一张图左右两条手臂）。
   - `process_sprites.py`：绿幕抠图（按 `G - max(R,B)`，去掉底部软阴影等扁平低连通域，再按绿色优势压掉头发缝隙里的绿色残边）、按脸部中心水平对齐、按脚/底边锚定到画布；手部图按左右半切分，A 图两条手臂共用同一缩放（保持 point 比 rock 高），B 图按宽度上限统一缩放（paper 展开较宽），point 用指尖对齐 `(163,10)` 指示轴心，其余按前臂中心对齐 `(197,*)` 战斗轴心，最后 110px 做底部渐隐，输出 424×1200。
   - `build_scenes.py`：生成两个 `.tscn`（`AnimationPlayer` 的 idle 呼吸/微摆、暖色/青色 Glow 脉动、`CPUParticles2D` 蝴蝶；商店额外 `die` 片段）。
   - `validate_scenes.gd`：`godot --headless --path . --script res://tools/character_static/validate_scenes.gd` 校验节点、动画名与 4 张手部贴图尺寸。
4. **构建**：`godot --headless --import --path .` → `dotnet build` → `dotnet publish -c Debug`（PCK 只由 publish 生成）。

## 踩过的坑

- `NMerchantCharacter` 的 `AnimationPlayer` 在转换后多了一层 `SeleeMerchant/` 根节点，补丁按 `Visuals/Anim` 找不到会导致 `_Ready` 仍执行并抛异常；用 `SeleeMerchant/Visuals/Anim` 或 `FindChild("Anim", recursive: true)`。
- 手部透明图缩放要用预乘 alpha 再 resize，避免半透明边缘出现黑/白描边；底部必须渐隐，否则手臂会在画面中突然截断。
- 休息处 `Hitbox` / `SelectionReticle` / `ThoughtBubble*` 必须是 `unique_name_in_owner=true`，否则 `NRestSiteCharacter._Ready` 的 `GetNode("%...")` 会失败。

## 验证与预算

- 实机（存档1，希儿）：控制台 `room RestSite` 与 `room Shop` 截图确认休息处坐姿、商店站姿、尺寸/落点/动画正常，`godot.log` 无 `SpineSprite` / 场景加载报错；`validate_scenes.gd` 通过；PCK 包含 2 个场景与 4 张手部贴图。
- 预算：Updream 实际 60/250 积分（休息处 30 + 商店 30）；Meowa 实际 14/25 积分（手部 A 7 + 手部 B 7）。

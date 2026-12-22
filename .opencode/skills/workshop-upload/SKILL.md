---
name: workshop-upload
description: 把希儿 mod（Selee）发布到 Steam 创意工坊的完整流程：同步版本号与更新日志、撰写 changeNote、publish 并把构建产物同步到上传工作区、执行 ModUploader 上传、上传后验证与失败排查。适用于发布新版本、更新工坊简介/封面、上传工作区损坏或 ModUploader 报错等情况。Triggers on keywords： 创意工坊, 工坊上传, 上传mod, 发布版本, workshop, changeNote.
---

# 创意工坊发布

## 何时使用

- 用户要求把当前改动发布/上传到 Steam 创意工坊。
- 需要为新版本写工坊更新日志（`changeNote`）或同步 `更新日志.md`。
- 更新工坊标题、简介、封面、可见性或依赖。
- `ModUploader` 上传失败、`mod_id.txt` 丢失、上传工作区需要重建。

本 skill 只负责“发布”，不替代游戏内验证。发布前应确认改动已经在游戏里正常运转（见 `zi-dong-hua-ce-shi`）。

## 关键路径

| 内容 | 路径 |
|------|------|
| 发布脚本 | `tools/upload_workshop.ps1`（先发本体，再发求解器兼容包） |
| 上传根目录 | `..\upload\`（即 `C:\Users\joyce\Documents\sts_mods\SeleeMod\upload`） |
| 上传工作区（本体） | `..\upload\SeeleMod\` |
| 实际上传内容（本体） | `..\upload\SeeleMod\content\`（`Selee.dll` + `Selee.json` + `Selee.pck` + `Selee.pdb` + `更新日志.md`） |
| 工坊配置（本体） | `..\upload\SeeleMod\workshop.json` |
| 工坊封面（本体） | `..\upload\SeeleMod\image.png`（497KB，须 < 1MB） |
| 上传工作区（求解器兼容包） | `..\upload\SeeleSolverCompat\`，内容 `Selee.SolverCompat.dll` + `.pdb` + `Selee.SolverCompat.json` |
| 兼容包工坊物品 ID | `..\upload\SeeleSolverCompat\mod_id.txt`（**首次上传才创建**，不要手改） |
| 上传器 | `..\upload\ModUploader.exe`，同目录必须有 `steam_api64.dll`、`steam_appid.txt`（内容 `2868840`） |
| 上传日志 | `..\upload\mod-uploader.log` |
| 工坊物品 ID | `..\upload\SeeleMod\mod_id.txt`（`3747690864`，**不要手改**） |
| 旧的手动上传入口 | `..\upload\上传希儿mod.bat`（仅 `ModUploader.exe upload -w SeeleMod`，不构建不校验） |
| 模组清单（版本号来源） | `Selee.json` 的 `"version"`（兼容包清单 `SolverCompat/Selee.SolverCompat.json` 的 `version` 与对 Selee 的 `min_version` 必须同版本） |
| 更新日志（玩家可见） | `更新日志\更新日志.md` |

> **2026-12 工坊规范**：`Selee.SolverCompat` 不能再放进本体目录由 `Selee.dll` 运行时加载（规则 3）。它现在是独立工坊条目，清单声明 `dependencies: [Selee, CombatSolver]`，由游戏门控加载。发布时必须**同时**更新兼容包，否则订阅了求解器的玩家会缺少适配。

上传器源码：`C:\Users\joyce\Documents\sts_mods\sts2-mod-uploader`（需要重建 `ModUploader.exe` 时用 `dotnet publish -c Release`）。

## 构建同步机制（本项目已配置）

`Selee.csproj` 里有 `WorkshopUploadDir` / `WorkshopContentDir` / `CompatWorkshopUploadDir` / `CompatWorkshopContentDir`，构建产物会**自动**同步到两个上传工作区，不需要手工拷贝：

| 触发 | 同步内容 |
|------|----------|
| `dotnet build` | `upload\SeeleMod\content\`：`Selee.dll`、`Selee.json`、`Selee.pdb`、`更新日志.md`；<br>`upload\SeeleSolverCompat\content\`：`Selee.SolverCompat.dll/.pdb/.json`（仅当找到 CombatSolver.dll）；<br>同时安装到 `mods\Selee\` 与 `mods\Selee.SolverCompat\` |
| `dotnet publish` | 上面全部 + **`Selee.pck`**（`GodotPublish` 导出后立刻复制），并运行 `tools/verify_release_rules.ps1` |

要点：

- **`.pck` 只有 `publish` 才会生成**。只 build 不 publish，工坊里资源仍是旧包；素材改动必须 publish。
- 工作区目录不存在时（例如换机器、清理过 `upload/`）同步会自动跳过并只打印一条提示，不会造出一个半成品工作区。
- 想换工作区位置：`dotnet build /p:WorkshopUploadDir=... /p:CompatWorkshopUploadDir=...`，或在 `Directory.Build.props` 里覆盖（该文件不进版本库）。
- `CopyToWorkshopOnBuild` 与 `CopyToModsFolderOnBuild` 是平行的两条目标，mods 目录的安装副本不受影响。
- 旧版本遗留的 `mods\Selee\Selee.SolverCompat.*` 会被 `RemoveLegacySatelliteFromSelee` 自动删掉。

## 发布前检查

1. **版本号**：改 `Selee.json` 的 `"version"`（如 `v1.1.13` → `v1.1.14`）。
   `Selee.csproj` **没有** `<Version>` 节点，不要凭空加一个；版本号只认 `Selee.json`。
   已上传过的版本号不要重复使用。
   **同时**改 `SolverCompat\Selee.SolverCompat.json` 的 `"version"` 与它对 `Selee` 的 `"min_version"`（脚本会校验三者一致，否则拒绝上传）。
2. **更新日志**：在 `更新日志\更新日志.md` 顶部加一节 `## vX.Y.Z` + 面向玩家的条目；
   该文件会被构建拷进 mods 目录与工坊 `content/`，是玩家能看到的更新说明。
3. **封面**：`..\upload\SeeleMod\image.png`，必须 < 1MB（当前 497KB）。改封面直接替换这个文件即可。
   注意它和游戏内模组图 `Selee\mod_image.png` 是两个不同文件。兼容包封面是 `..\upload\SeeleSolverCompat\image.png`（当前复用本体封面）。
4. **依赖**：`workshop.json` 的 `dependencies` 是数字形式的工坊物品 ID 数组（当前 `[3737335127]` = BaseLib），不要填 mod id 字符串；兼容包 `..\upload\SeeleSolverCompat\workshop.json` 的依赖是 `[3747690864 (Selee), 3790899961 (CombatSolver)]`。
5. **Steam**：客户端已启动并登录拥有《杀戮尖塔 2》（appid `2868840`）的账号。
6. **游戏**：构建前必须关闭游戏，否则 `Selee.dll` / `Selee.pck` 被占用（脚本默认会自动结束 `SlayTheSpire2`）。

### 工坊配置要点

本体配置文件：`..\upload\SeeleMod\workshop.json`
兼容包配置文件：`..\upload\SeeleSolverCompat\workshop.json`

| 字段 | 说明 |
|------|------|
| `title` | 工坊标题（当前「希儿mod」），可与 `Selee.json` 的 `name` 不同。 |
| `description` | 工坊简介；当前未设置（沿用网页上已填的内容），需要时再加，纯文本 `\n` 换行。 |
| `changeNote` | 本次更新说明，每次上传覆盖；Steam 只保留最新一条。 |
| `visibility` | 不传 `-Visibility` 时沿用此值；当前 `public`。 |
| `tags` | 整体覆盖工坊标签（当前 `Characters / Cards / Relics`）。 |
| `dependencies` | 数字工坊物品 ID；删掉或写空数组会**清空**工坊页面的 Required Items。 |
| `minBranch` / `maxBranch` | 当前都是 `public-beta`；改动前确认玩家实际使用的分支。 |
| `contentDescriptors` | 没有成人内容时保持空数组。 |

只有传 `-ChangeNote` 或 `-Visibility` 时脚本才重写该文件（JSON 往返会重排格式）；手动改的标题、标签、依赖会保留。

## 工作流

### 1. 确定版本号

- 修 bug / 小改动：`v1.1.x` +1。
- 新增功能：`v1.x.0` +1。
- 同步修改：`Selee.json` 的 `"version"`、`更新日志\更新日志.md` 顶部新一节。

### 2. 编写 changeNote

先确认本次改动范围：

```powershell
git status --short
git diff --stat
git log --oneline -10
```

写法要求：

- 参考`更新日志\更新日志.md`中最新版本的更新内容编写
- 中文、面向玩家，一条描述一个玩家可感知的变化。
- 不写文件名、类名、补丁点、RNG 实现等内部信息。
- 只需要简要说明更新的功能和修复的问题，不需要说明细节和实现方法。
- 用 `新增：` / `修复：` / `调整：` / `适配：` 开头；存读档、旧存档兼容等迁移问题单独一条。
- 纯文本即可（Steam 不渲染 Markdown），`\n` 分行，每条一行。
- 本体的更新内容包含全部更新内容，兼容包的更新内容仅填写与求解器有关的内容。
- 不确定哪些改动对玩家可见时，先向用户确认摘要。
- 将说明写入工坊配置的json，包括本体和兼容包。

示例：

```json
{
  "changeNote": "新增：希儿战斗动画与「诞生=终末」特效音效。\n修复：施放技能牌与能力牌时角色缺少施法动画。"
}
```

### 3. 构建并上传

> 上传是真实的外部操作，会立刻修改线上工坊物品。执行前确认用户确实要发布，不要拿上传做测试。

```powershell
# 完整流程：关游戏 -> dotnet publish -c Release -> 校验版本/封面 -> ModUploader 上传
powershell -ExecutionPolicy Bypass -File tools\upload_workshop.ps1
```

常用参数：

```powershell
# 本次上传附带更新说明（同时写回 workshop.json）
... -ChangeNote "修复：..."

# 只 publish + 校验 content，不调用 ModUploader
powershell -ExecutionPolicy Bypass -File tools\upload_workshop.ps1 -NoUpload

# 跳过构建，直接上传 content 现有文件（仅在确认过构建产物时使用）
... -SkipBuild

# 改变可见性：private / public / unlisted / friends_only
... -Visibility public

# 只发希儿本体，本次不校验/上传求解器兼容包
... -SkipCompat

# 首次发布求解器兼容包（工作区还没有 mod_id.txt，会新建工坊物品）
... -AllowNewCompatItem

# 调整"内容提交后等多久判定最终状态查询卡住"（默认 30 秒）
... -CommitGraceSeconds 60
```

脚本做的事，按顺序：

1. 检查上传工作区结构（工作区、`content/`、`workshop.json`、`ModUploader.exe` 是否齐全）。
2. 结束 `SlayTheSpire2` 进程（`-SkipBuild` 时跳过）。
3. `dotnet publish Selee.csproj -c Release`——构建 + 导出 `.pck` + 自动同步两个 `content/`。
   导出后 `VerifyReleaseRules` 会校验产物（`.pck` 文件索引 + `.dll` 是否为 .NET 程序集/含脚本资源 + 顶层脚本文件），命中工坊规范禁止的内容（Python/脚本/原生库/打进 pck 的 dll）时 publish 直接失败，脚本不会再上传。
4. 校验 `content/Selee.dll`、`content/Selee.pck` 存在，且 `content/Selee.json` 与仓库 `Selee.json` 版本号一致。
5. `.pck` 比 `Selee\` 下最新素材旧时给出警告（提醒忘记 publish）。
6. 校验封面存在且 < 1MB；`mod_id.txt` 缺失时默认拒绝上传（要新建物品需显式 `-AllowNewItem`）。
7. 校验求解器兼容包：`content/Selee.SolverCompat.dll/.json` 存在，`SolverCompat/Selee.SolverCompat.json` 的 `version` 与对 `Selee` 的 `min_version` 都等于本体版本（版本号忘记同步时直接报错）。
8. 在 `upload\` 目录运行 `ModUploader.exe upload -w SeeleMod`；成功后接着 `ModUploader upload -w SeeleSolverCompat`（工作区存在且未加 `-SkipCompat` 时；缺 `mod_id.txt` 需 `-AllowNewCompatItem`）。
   **不阻塞在 Uploader 的最后一步**：当前 Uploader 在内容 100%（`k_EItemUpdateStatusCommittingChanges`）之后等待 `SubmitItemUpdateResult_t` 会卡住，最终以 `k_EResultTimeout` 退出，但内容其实已提交成功。脚本因此改为启动进程后轮询 `mod-uploader.log`：
   - 见到 `Successfully uploaded` → 正常成功；
   - 见到 `Error occurred while uploading` → 失败；
   - 见到 `k_EItemUpdateStatusCommittingChanges` → 再等 `-CommitGraceSeconds`（默认 30s），仍无成功标记就结束进程，按「内容已提交、状态查询卡住」继续下一个 mod；
   - 超时路径下 Uploader 来不及写 `mod_id.txt`，脚本会从日志的 `with item ID <id>` 补写。
9. 输出两个工坊物品 ID 与链接。

### 4. 上传后验证

- 脚本退出码 `0`，终端打印「希儿本体上传成功，创意工坊物品 ID：3747690864」以及「求解器兼容包上传成功，创意工坊物品 ID：…」。
- 若终端出现「内容已提交成功，但 Steam 最终状态查询卡住/超时」：这是当前 Uploader 的已知现象，**不是失败**；以工坊页面是否更新为准。
- `..\upload\mod-uploader.log` 里没有 `Error`，末尾出现 `Successfully uploaded`（卡住路径下末尾是 `k_EItemUpdateStatusInvalid` + `k_EResultTimeout`，属正常）。
- 首次新建兼容包工坊条目时，Uploader 不会执行成功回调后的步骤，**Required Items 可能没写入**：到工坊页面手动确认 Selee(3747690864) 与 CombatSolver(3790899961)。（游戏内加载只看 manifest 的 `dependencies`，不影响功能。）
- `mod_id.txt` 仍是 `3747690864`（若变了说明误建了新物品，去工坊删掉多余物品并恢复原 ID）。
- 打开工坊页面检查：标题/简介/封面正确、更新说明是本次 `changeNote`（不是 `None`）、Required Items 仍在、可见性符合预期。
- 订阅并启动游戏，确认工坊下载的版本能在 `mods/` 中正常加载，版本号是新的。
- `mods/Selee/` 与 `mods/SeeleMod/content` 一致（`Selee.dll`、`Selee.json`、`Selee.pck`、`更新日志.md`），且**不含** `Selee.SolverCompat.*`；`mods/Selee.SolverCompat/` 里是兼容包的 dll/json/pdb。
- 兼容包依赖门控符合预期：未启用 `CombatSolver` 时日志出现 `Tried to load mod Selee.SolverCompat ... MISSING_DEPENDENCY`（正常），本体照常加载。

## 常见问题

| 现象 | 原因与处理 |
|------|------------|
| `Steam initialization failed` | Steam 未启动/未登录，或 `steam_api64.dll`、`steam_appid.txt` 不在 `upload\`。启动 Steam 后重试。 |
| `Tried to upload to workshop item ... but it doesn't exist` | `mod_id.txt` 指向已删除的物品。确认要新建物品后删除 `mod_id.txt`，再用 `-AllowNewItem` 上传。 |
| 误建了新工坊物品 | 上传前 `mod_id.txt` 丢失。到工坊页面删除多余物品，恢复正确的 `mod_id.txt` 后重新上传。 |
| `content 中没有 Selee.pck` | 只 `dotnet build` 没 publish，或 `GodotPath` 未配置导致导出跳过。检查 `Directory.Build.props` 的 `GodotPath`，去掉 `-SkipBuild` 重跑。 |
| 构建日志出现 `warning MSB3073 ... exit code -1` | Godot headless 导出结束时的既有怪现象，`.pck` 其实已写出（看文件时间戳）。只要脚本继续走完且 pck 时间戳变新即可。 |
| 版本号不一致报错 | `content\Selee.json` 是旧拷贝：重新 publish 覆盖；不要手改 `content/`。 |
| `封面 ... 超过 1MB` / 找不到 `image.png` | 把合格封面（16:9 或 1:1，宽 ≥ 512px，< 1MB）放到 `..\upload\SeeleMod\image.png`。 |
| 构建失败、DLL 被占用 | 关闭游戏；脚本会尝试结束进程，仍失败则手动结束 `SlayTheSpire2`。 |
| publish 报 `发布规范禁止把 Python 脚本打进 DLL` 或 `发布包校验失败` | 有新文件把脚本/原生库带进了产物：检查 `export_presets.cfg` 的 `exclude_filter`、`Directory.Build.targets` 的剔除规则，并确认没有 `<EmbeddedResource Include="...py"/>`；`[FAIL] ... 不是 .NET 程序集` 说明 `content/` 里混进了原生 dll。 |
| `求解器兼容包版本号未同步` / `对 Selee 的 min_version 未同步` | 只改了 `Selee.json`：同步改 `SolverCompat/Selee.SolverCompat.json` 的 `version` 和 `dependencies` 里 Selee 的 `min_version`。 |
| `求解器兼容包缺少 mod_id.txt` 警告 | 首次发布兼容包（新工坊物品）：确认要新建后加 `-AllowNewCompatItem`。 |
| 上传成功但工坊内容缺失 | 检查 `content\` 是否有 dll/json/pck；不要手动编辑 `content\`，让 publish 重新同步。 |
| 上传到最后一步卡住、日志停在 `k_EItemUpdateStatusCommittingChanges`，最后 `k_EResultTimeout` | ModUploader 等待 `SubmitItemUpdateResult_t` 的已知问题，**内容已提交成功**。脚本会等 `-CommitGraceSeconds` 后结束进程继续下一个 mod，并以工坊页面是否更新为准。 |
| 上传结束报「希儿本体上传失败」，兼容包完全没开始传 | 上传器把日志整块刷盘，一次读取里可能同时出现 `CommittingChanges` 与结尾的 `k_EResultTimeout`；旧脚本先因 `Error` 跳出，漏记 `CommittingChanges` 就误判失败。已在 `Invoke-WorkshopUpload` 中改为先记提交点、再判失败（内容 100% 也算已提交）。遇到时用 `-SkipBuild -CommitGraceSeconds 15` 重跑即可。 |
| 新建工坊条目后 Required Items 为空 | 超时路径下 Uploader 没执行到依赖写入：到工坊页面手动添加（兼容包：Selee 3747690864 / CombatSolver 3790899961）。游戏内加载只看 manifest 依赖，不影响功能。 |
| 兼容包工坊 ID 丢了 | 超时路径下 Uploader 不写 `mod_id.txt`：脚本会从 `mod-uploader.log` 的 `with item ID <id>` 自动补写；若仍缺失，去工坊「我的物品」找对应条目并手填。 |
| 工坊页面没有更新说明 | `workshop.json` 的 `changeNote` 为空或被覆盖；用 `-ChangeNote` 明确传入。 |
| 素材更新后玩家看不到 | `.pck` 未重新导出：只 build 没 publish。 |

## 重建上传工作区

`upload\` 不在版本库中（`.gitignore` 之外、物理位于仓库上级目录），换机器或清理后按下面步骤重建：

1. 建目录 `..\upload\SeeleMod\content\` 和 `..\upload\SeeleSolverCompat\content\`。
2. 准备上传器：从 `C:\Users\joyce\Documents\sts_mods\sts2-mod-uploader` 构建 `ModUploader.exe` 放到 `..\upload\`，
   同时确保 `steam_api64.dll` 与内容为 `2868840` 的 `steam_appid.txt` 在同目录。
3. 复制 `..\upload\template\`（或 `ModUploader.exe new -w ..\upload\SeeleMod`）得到 `workshop.json`、`README.md`、`image.png`；
   兼容包工作区同样处理（`-w ..\upload\SeeleSolverCompat`）。
4. 把 `workshop.json` 改成当前配置：`title=希儿mod`、`visibility=public`、`tags=[Characters,Cards,Relics]`、
   `dependencies=[3737335127]`、`minBranch/maxBranch=public-beta`；兼容包：`dependencies=[3747690864,3790899961]`。
5. **恢复 `mod_id.txt` 为 `3747690864`**（这是线上物品 ID，丢了会误建新物品）；兼容包的 `mod_id.txt` 首次上传时由 `-AllowNewCompatItem` 自动创建，之后不要删。
6. 直接 `dotnet publish -c Release`，产物会自动落进两个 `content\`；再跑 `tools\upload_workshop.ps1 -SkipBuild`。

## 禁止与反模式

- 不要删除或伪造 `mod_id.txt`（除非确实要新建工坊物品，且先与用户确认）。
- 不要修改 `Selee.json` 的 `"id"`（必须是 `Selee`），会导致玩家模组列表与存档匹配错乱。
- 不要只上传 DLL 而漏掉 `Selee.pck` 或 `更新日志.md`——都靠 publish 自动同步，别手工挑文件。
- 不要在游戏运行时构建。
- 不要把 `changeNote` 留空、留 `None` 或写成内部术语。
- 不要手动编辑 `..\upload\SeeleMod\content\`，每次 build/publish 都会覆盖。
- 不要在 `workshop.json` 里把 `dependencies` 写成空数组，会清空工坊页面的 Required Items。
- 不要在上传后才补版本号；版本号必须进入本次上传的 `Selee.json`。
- `..\upload\上传希儿mod.bat` 不构建、不校验，只适合应急；正式发布走 `tools\upload_workshop.ps1`。
- **不要**把 `Selee.SolverCompat.dll` 放回 `mods\Selee\` 或写成 `Selee.json` 的 `extra_dlls`（2026-12 工坊规范规则 3：运行时加载 DLL / 让游戏扫描到求解器类型都会出问题）；它只能作为独立工坊条目 `Selee.SolverCompat` 发布。

## 相关文档

- [项目协作约定](../../../AGENTS.md)
- [开发经验目录](../../../docs/开发经验/README.md)
- [用户说明](../../../README.md)
- [更新日志](../../../更新日志/更新日志.md)

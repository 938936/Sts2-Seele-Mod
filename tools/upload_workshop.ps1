#requires -Version 5.1
<#
.SYNOPSIS
    发布希儿 mod 到 Steam 创意工坊：publish -> 校验上传工作区 -> ModUploader 上传。

.DESCRIPTION
    - 默认先关闭游戏（否则 Selee.dll 被占用无法构建），再执行 dotnet publish -c Release。
    - publish 会导出 .pck，并通过 Selee.csproj 的 CopyToWorkshopOnBuild / GodotPublish
      把 Selee.dll、Selee.json、Selee.pdb、Selee.pck、更新日志.md
      自动同步到 upload/SeeleMod/content，脚本只做校验，不再手工拷贝。
    - 求解器兼容包（Selee.SolverCompat）自 2026-12 创意工坊规范起是**独立工坊条目**：
      构建把 Selee.SolverCompat.dll/.pdb/.json 同步到 upload/SeeleSolverCompat/content，
      本脚本在希儿本体上传成功后接着上传它（可用 -SkipCompat 跳过）。
    - 校验 Selee.json 与 content/Selee.json 的版本号一致（避免上传旧 DLL）。
    - 校验求解器兼容包清单版本 = 希儿本体版本，且它对 Selee 的 min_version 也是本体版本。
    - 可选写入 changeNote / visibility 到 workshop.json。
    - 上传两个工作区：upload/ModUploader.exe upload -w SeeleMod，成功后接着 -w SeeleSolverCompat。
    - **不阻塞在 ModUploader 的最后一步**：当前 Uploader 在内容 100% 之后等待
      SubmitItemUpdateResult_t 会卡住并以 k_EResultTimeout 退出（内容其实已提交）。
      脚本改为启动进程后轮询 mod-uploader.log，看到 k_EItemUpdateStatusCommittingChanges
      再等 -CommitGraceSeconds 秒就结束进程并继续下一个 mod；超时路径下还会从日志
      补写 mod_id.txt（新建条目时 Uploader 来不及写）。

.PARAMETER SkipBuild
    跳过 publish，直接上传 content 中已有的文件（仅确认过构建产物时使用）。

.PARAMETER Configuration
    构建配置，默认 Release。

.PARAMETER ChangeNote
    本次更新说明，写入 workshop.json 的 changeNote（Steam 只保留最新一条）。

.PARAMETER Visibility
    覆盖 workshop.json 的可见性：private / public / unlisted / friends_only。

.PARAMETER AllowNewItem
    允许在 mod_id.txt 缺失时新建工坊物品。默认拒绝，防止误建重复物品。

.PARAMETER SkipCompat
    只处理希儿本体，不校验/上传求解器兼容包（紧急只修本体时使用）。

.PARAMETER AllowNewCompatItem
    允许求解器兼容包工作区在 mod_id.txt 缺失时新建工坊物品（首次发布时使用一次）。

.PARAMETER NoUpload
    只 publish 并校验，不调用 ModUploader。

.PARAMETER CommitGraceSeconds
    ModUploader 把内容提交给 Steam 之后（日志出现 k_EItemUpdateStatusCommittingChanges）
    再等多久认为"最终状态查询卡住"并结束进程，默认 30 秒。上传内容不受影响。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\upload_workshop.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\upload_workshop.ps1 -ChangeNote "修复：..." -NoUpload
#>
[CmdletBinding()]
param(
    [switch]$SkipBuild,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$ChangeNote,
    [ValidateSet('private', 'public', 'unlisted', 'friends_only')]
    [string]$Visibility,
    [switch]$AllowNewItem,
    [switch]$SkipCompat,
    [switch]$AllowNewCompatItem,
    [switch]$NoUpload,
    [int]$CommitGraceSeconds = 30
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot                 # <...>\SeleeMod\Selee
$uploadRoot = Join-Path (Split-Path -Parent $repoRoot) 'upload'
$workspace = Join-Path $uploadRoot 'SeeleMod'
$contentDir = Join-Path $workspace 'content'
$workshopJsonPath = Join-Path $workspace 'workshop.json'
$previewImage = Join-Path $workspace 'image.png'
$modIdPath = Join-Path $workspace 'mod_id.txt'
$uploader = Join-Path $uploadRoot 'ModUploader.exe'

$projectPath = Join-Path $repoRoot 'Selee.csproj'
$manifestPath = Join-Path $repoRoot 'Selee.json'
$assetsDir = Join-Path $repoRoot 'Selee'
$contentManifest = Join-Path $contentDir 'Selee.json'
$contentDll = Join-Path $contentDir 'Selee.dll'
$contentPck = Join-Path $contentDir 'Selee.pck'

# 求解器兼容包：独立工坊条目（依赖 Selee + CombatSolver）
$compatWorkspace = Join-Path $uploadRoot 'SeeleSolverCompat'
$compatContentDir = Join-Path $compatWorkspace 'content'
$compatWorkshopJsonPath = Join-Path $compatWorkspace 'workshop.json'
$compatPreviewImage = Join-Path $compatWorkspace 'image.png'
$compatModIdPath = Join-Path $compatWorkspace 'mod_id.txt'
$compatManifestPath = Join-Path $repoRoot 'SolverCompat\Selee.SolverCompat.json'
$compatContentManifest = Join-Path $compatContentDir 'Selee.SolverCompat.json'
$compatContentDll = Join-Path $compatContentDir 'Selee.SolverCompat.dll'

function Write-Step([string]$message) {
    Write-Host "==> $message" -ForegroundColor Cyan
}

function Write-Warn([string]$message) {
    Write-Host "!!  $message" -ForegroundColor Yellow
}

function Read-ManifestVersion([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) {
        throw "找不到模组清单 $path。"
    }
    return (Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json).version
}

<#
.SYNOPSIS
    上传一个工作区，但不阻塞在 ModUploader 的最终状态查询上。

.DESCRIPTION
    当前 ModUploader.exe 在 SubmitItemUpdate 的最后一步（内容 100% +
    k_EItemUpdateStatusCommittingChanges 之后等待 SubmitItemUpdateResult_t）会卡住，
    最终以 k_EResultTimeout 退出——但**内容其实已经提交成功**（工坊页面会更新）。
    若直接 `& $uploader upload -w ...` 等待进程退出，脚本会卡在第一个 mod 上，
    第二个 mod（求解器兼容包）永远传不上去。

    所以在启动进程后轮询 upload\mod-uploader.log（上传器每次运行都会 FileMode.Create 重建）：
      - "Successfully uploaded"                  → 正常成功
      - "Error occurred while uploading"         → 失败
      - "k_EItemUpdateStatusCommittingChanges"   → 内容已交给 Steam，再等 CommitGraceSeconds 秒；
        仍无成功标记就结束进程，按“内容已提交、状态查询卡住”处理
    超时路径下 Uploader 不会执行后续步骤（写 mod_id.txt / 写 Required Items），
    因此这里从日志的 "with item ID <id>" 解析新条目 ID 并补写 mod_id.txt。

    返回：@{ Ok; Status = 'ok'|'timeout'|'failed'; ItemId; Message; LogPath }
#>
function Invoke-WorkshopUpload {
    param(
        [Parameter(Mandatory = $true)][string]$TargetWorkspace,
        [Parameter(Mandatory = $true)][string]$Label,
        [int]$CommitGraceSeconds = 30,
        [int]$TimeoutSeconds = 1800
    )

    $logPath = Join-Path $uploadRoot 'mod-uploader.log'
    if (Test-Path -LiteralPath $logPath) {
        Remove-Item -LiteralPath $logPath -Force -ErrorAction SilentlyContinue
    }

    $modIdFile = Join-Path $TargetWorkspace 'mod_id.txt'

    Write-Step "上传${Label}到创意工坊：$TargetWorkspace"
    $proc = Start-Process -FilePath $uploader `
        -ArgumentList @('upload', '-w', "`"$TargetWorkspace`"") `
        -WorkingDirectory $uploadRoot -NoNewWindow -PassThru

    $startedAt = Get-Date
    $commitAt = $null
    $timedOut = $false
    $text = ''

    while ($true) {
        $text = ''
        if (Test-Path -LiteralPath $logPath) {
            try { $text = [System.IO.File]::ReadAllText($logPath) } catch { $text = '' }
        }

        if ($text -match 'Successfully uploaded') { break }

        # 必须先判定“已进入 CommittingChanges”，再看失败标记：上传器的输出是缓冲整块刷盘的，
        # 一次读取里可能同时出现 CommittingChanges 与结尾的 Error/Timeout。若先因 Error 跳出，
        # $commitAt 仍是 $null，后面就会把“内容已提交但状态查询超时”误判为上传失败并中断后续 mod。
        if (-not $commitAt -and $text -match 'k_EItemUpdateStatusCommittingChanges') {
            $commitAt = Get-Date
            Write-Host "    （内容已提交，等待 Steam 返回最终状态；若卡住将在 ${CommitGraceSeconds}s 后结束进程）" -ForegroundColor DarkGray
        }
        if ($text -match 'Error occurred while uploading') { break }
        if ($commitAt -and ((Get-Date) - $commitAt).TotalSeconds -ge $CommitGraceSeconds) { break }

        if ($proc.HasExited) {
            if (Test-Path -LiteralPath $logPath) {
                try { $text = [System.IO.File]::ReadAllText($logPath) } catch { }
            }
            break
        }
        if (((Get-Date) - $startedAt).TotalSeconds -ge $TimeoutSeconds) { $timedOut = $true; break }

        Start-Sleep -Milliseconds 500
    }

    $successMarker = $text -match 'Successfully uploaded'
    if (-not $proc.HasExited) {
        if ($successMarker) {
            # 成功标记之后 Uploader 还要补写 mod_id.txt，给它一点时间自行退出。
            $proc.WaitForExit(5000) | Out-Null
        }
    }
    $killed = $false
    if (-not $proc.HasExited) {
        try { Stop-Process -Id $proc.Id -Force -ErrorAction Stop; $killed = $true } catch { }
        Start-Sleep -Milliseconds 500
    }

    if (Test-Path -LiteralPath $logPath) {
        try { $text = [System.IO.File]::ReadAllText($logPath) } catch { }
    }

    $itemId = $null
    if ($text -match 'with item ID (\d+)') {
        $itemId = [uint64]$Matches[1]
    }

    $ok = $false
    $status = 'failed'
    $message = ''
    if ($text -match 'Successfully uploaded') {
        $ok = $true
        $status = 'ok'
        $message = '上传完成（Steam 已确认）'
    }
    elseif ($commitAt -and ($killed -or $text -match 'k_EItemUpdateStatusInvalid' -or $text -match 'k_EResultTimeout' -or $text -match 'byte processed: \d+/\d+ \(100\.00%\)')) {
        # 内容已进入 CommittingChanges（上传器把 100% 的内容交给 Steam 后才走到这一步），
        # 结尾的 Error/Timeout 只是最终状态查询失败，不代表内容没提交。
        $ok = $true
        $status = 'timeout'
        $message = '内容已提交成功，但 Steam 最终状态查询卡住/超时（上传内容不受影响）'
    }
    elseif ($timedOut) {
        $message = "上传超时（${TimeoutSeconds}s 内没有完成内容提交）"
    }
    else {
        $message = '上传失败（详见 mod-uploader.log）'
    }

    # 超时/被杀路径不会写 mod_id.txt：从日志的 "with item ID <id>" 补写。
    if ($ok -and -not (Test-Path -LiteralPath $modIdFile) -and $itemId) {
        [System.IO.File]::WriteAllText($modIdFile, "$itemId`n", [System.Text.UTF8Encoding]::new($false))
        Write-Host "    （Uploader 未写 mod_id.txt，已从日志补写：$itemId）" -ForegroundColor Yellow
    }

    return [pscustomobject]@{
        Ok      = $ok
        Status  = $status
        ItemId  = $itemId
        Message = $message
        LogPath = $logPath
    }
}

# 1. 上传工作区结构
foreach ($required in @($workspace, $contentDir, $workshopJsonPath, $uploader)) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "上传工作区不完整，缺少 $required。见 .opencode\skills\workshop-upload\SKILL.md 的【重建上传工作区】一节。"
    }
}

# 2. 构建（publish 同时导出 .pck 并同步 content）
if ($SkipBuild) {
    Write-Step '跳过构建（-SkipBuild），直接校验 content 现有文件'
}
else {
    Write-Step '关闭正在运行的游戏'
    Get-Process SlayTheSpire2 -ErrorAction SilentlyContinue | Stop-Process -Force

    Write-Step "发布 Selee（$Configuration）"
    Push-Location $repoRoot
    try {
        dotnet publish $projectPath -c $Configuration
        $exitCode = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    if ($exitCode -ne 0) {
        throw "dotnet publish 失败（exit code $exitCode），未执行上传。"
    }
}

# 3. 校验 content 与仓库清单一致
if (-not (Test-Path -LiteralPath $contentDll)) {
    throw "content 中没有 Selee.dll：$contentDll。请去掉 -SkipBuild 重新 publish。"
}
if (-not (Test-Path -LiteralPath $contentPck)) {
    throw "content 中没有 Selee.pck：$contentPck。.pck 只有 dotnet publish 才会生成。"
}

$repoVersion = Read-ManifestVersion $manifestPath
$contentVersion = Read-ManifestVersion $contentManifest
if ($repoVersion -ne $contentVersion) {
    throw "版本号不一致：Selee.json=$repoVersion，content\Selee.json=$contentVersion，请重新 publish。"
}
Write-Step "版本号：$repoVersion"

# .pck 是资源包，只有 publish 会重新导出；素材改动后忘记 publish 时给出提醒
if (Test-Path -LiteralPath $assetsDir) {
    $newestAsset = Get-ChildItem -LiteralPath $assetsDir -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Extension -ne '.import' } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
    if ($newestAsset -and $newestAsset.LastWriteTime -gt (Get-Item -LiteralPath $contentPck).LastWriteTime) {
        Write-Warn "Selee.pck 比素材 $($newestAsset.FullName) 旧，资源改动可能没有导出。"
    }
}

# 4. 封面与工坊配置
if (-not (Test-Path -LiteralPath $previewImage)) {
    throw "找不到工坊封面 $previewImage（必须存在且小于 1MB）。"
}
if ((Get-Item -LiteralPath $previewImage).Length -ge 1MB) {
    throw "封面 $previewImage 超过 1MB，Steam 会拒绝上传。"
}

if ($ChangeNote -or $Visibility) {
    Write-Step '更新 workshop.json'
    $config = Get-Content -LiteralPath $workshopJsonPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($ChangeNote) { $config.changeNote = $ChangeNote }
    if ($Visibility) { $config.visibility = $Visibility }
    $json = $config | ConvertTo-Json -Depth 10
    [System.IO.File]::WriteAllText($workshopJsonPath, $json, [System.Text.UTF8Encoding]::new($false))
}

# 4b. 求解器兼容包（独立工坊条目）校验：版本必须与希儿本体一致
$compatReady = $false
if ($SkipCompat) {
    Write-Step '（-SkipCompat）本次不校验/上传求解器兼容包'
}
elseif (-not (Test-Path -LiteralPath $compatWorkspace)) {
    Write-Warn "找不到求解器兼容包工作区 $compatWorkspace，本次只上传希儿本体。"
}
else {
    foreach ($required in @($compatWorkshopJsonPath, $compatPreviewImage)) {
        if (-not (Test-Path -LiteralPath $required)) {
            throw "求解器兼容包工作区缺少 $required。"
        }
    }
    if (-not (Test-Path -LiteralPath $compatContentDll)) {
        throw "求解器兼容包 content 中没有 Selee.SolverCompat.dll：$compatContentDll。构建时未找到 CombatSolver.dll 时不会产出该包。"
    }
    if (-not (Test-Path -LiteralPath $compatContentManifest)) {
        throw "求解器兼容包 content 中没有 Selee.SolverCompat.json：$compatContentManifest。请重新 publish。"
    }
    if ((Get-Item -LiteralPath $compatPreviewImage).Length -ge 1MB) {
        throw "求解器兼容包封面 $compatPreviewImage 超过 1MB，Steam 会拒绝上传。"
    }

    $compatManifest = Get-Content -LiteralPath $compatManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($compatManifest.version -ne $repoVersion) {
        throw "求解器兼容包版本号未同步：SolverCompat\Selee.SolverCompat.json=$($compatManifest.version)，Selee.json=$repoVersion。"
    }
    $compatSeleeDep = $compatManifest.dependencies | Where-Object { $_.id -eq 'Selee' }
    if (-not $compatSeleeDep -or $compatSeleeDep.min_version -ne $repoVersion) {
        throw "求解器兼容包对 Selee 的 min_version 未同步：$(if ($compatSeleeDep) { $compatSeleeDep.min_version } else { '<缺失>' })，Selee.json=$repoVersion。"
    }
    $compatContentVersion = Read-ManifestVersion $compatContentManifest
    if ($compatContentVersion -ne $repoVersion) {
        throw "求解器兼容包 content 版本不一致：$compatContentVersion，Selee.json=$repoVersion，请重新 publish。"
    }
    Write-Step "求解器兼容包版本号：$compatContentVersion"
    $compatReady = $true
}

Get-ChildItem -LiteralPath $contentDir |
    Select-Object Name, Length, LastWriteTime |
    Format-Table -AutoSize |
    Out-String |
    Write-Host

if (-not (Test-Path -LiteralPath $modIdPath) -and -not $AllowNewItem) {
    throw "mod_id.txt 缺失：继续上传会新建一个工坊物品。确认要新建时加 -AllowNewItem。"
}

if ($NoUpload) {
    Write-Step '已指定 -NoUpload，跳过上传'
    Write-Host "工作区已就绪：$workspace" -ForegroundColor Green
    exit 0
}

# 5. 上传希儿本体（不阻塞在 ModUploader 的最终状态查询上，见 Invoke-WorkshopUpload）
$mainHadModId = Test-Path -LiteralPath $modIdPath
$mainResult = Invoke-WorkshopUpload -TargetWorkspace $workspace -Label '希儿本体' -CommitGraceSeconds $CommitGraceSeconds

if (-not $mainResult.Ok) {
    Write-Host "希儿本体上传失败：$($mainResult.Message)" -ForegroundColor Red
    Write-Host "详情见 $($mainResult.LogPath)"
    exit 1
}
if ($mainResult.Status -eq 'timeout') {
    Write-Warn "希儿本体：$($mainResult.Message)"
    if (-not $mainHadModId) {
        Write-Warn '新建条目的 Required Items 由 Uploader 在成功回调后写入；本次状态查询卡住，可能未写入，请到工坊页面确认依赖（BaseLib 3737335127）。'
    }
}

if (Test-Path -LiteralPath $modIdPath) {
    $modId = (Get-Content -LiteralPath $modIdPath -Raw).Trim()
    Write-Host "希儿本体上传成功，创意工坊物品 ID：$modId" -ForegroundColor Green
    Write-Host "https://steamcommunity.com/sharedfiles/filedetails/?id=$modId"
}
else {
    Write-Host '希儿本体上传成功。' -ForegroundColor Green
}

# 6. 求解器兼容包（独立工坊条目）：依赖 Selee + CombatSolver，只在双方都在时才被游戏加载
if (-not $compatReady) {
    exit 0
}

if (-not (Test-Path -LiteralPath $compatModIdPath) -and -not $AllowNewCompatItem) {
    Write-Warn "求解器兼容包工作区缺少 mod_id.txt（尚未创建工坊条目）。确认要新建时加 -AllowNewCompatItem；本次跳过兼容包上传。"
    exit 0
}

$compatHadModId = Test-Path -LiteralPath $compatModIdPath
$compatResult = Invoke-WorkshopUpload -TargetWorkspace $compatWorkspace -Label '求解器兼容包' -CommitGraceSeconds $CommitGraceSeconds

if (-not $compatResult.Ok) {
    Write-Host "求解器兼容包上传失败：$($compatResult.Message)" -ForegroundColor Red
    Write-Host "详情见 $($compatResult.LogPath)"
    exit 1
}
if ($compatResult.Status -eq 'timeout') {
    Write-Warn "求解器兼容包：$($compatResult.Message)"
    if (-not $compatHadModId) {
        Write-Warn '新建条目的 Required Items 由 Uploader 在成功回调后写入；本次状态查询卡住，可能未写入，请到工坊页面确认依赖（Selee 3747690864 / CombatSolver 3790899961）。'
    }
}

if (Test-Path -LiteralPath $compatModIdPath) {
    $compatModId = (Get-Content -LiteralPath $compatModIdPath -Raw).Trim()
    Write-Host "求解器兼容包上传成功，创意工坊物品 ID：$compatModId" -ForegroundColor Green
    Write-Host "https://steamcommunity.com/sharedfiles/filedetails/?id=$compatModId"
}
else {
    Write-Host '求解器兼容包上传成功。' -ForegroundColor Green
}

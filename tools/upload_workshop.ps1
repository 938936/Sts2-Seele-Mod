#requires -Version 5.1
<#
.SYNOPSIS
    发布希儿 mod 到 Steam 创意工坊：publish -> 校验上传工作区 -> ModUploader 上传。

.DESCRIPTION
    - 默认先关闭游戏（否则 Selee.dll 被占用无法构建），再执行 dotnet publish -c Release。
    - publish 会导出 .pck，并通过 Selee.csproj 的 CopyToWorkshopOnBuild / GodotPublish
      把 Selee.dll、Selee.json、Selee.pdb、Selee.pck、Selee.SolverCompat.*、更新日志.md
      自动同步到 upload/SeeleMod/content，脚本只做校验，不再手工拷贝。
    - 校验 Selee.json 与 content/Selee.json 的版本号一致（避免上传旧 DLL）。
    - 可选写入 changeNote / visibility 到 workshop.json。
    - 调用 upload/ModUploader.exe upload -w SeeleMod 上传工作区。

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

.PARAMETER NoUpload
    只 publish 并校验，不调用 ModUploader。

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
    [switch]$NoUpload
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

# 5. 上传（在 upload 目录运行，让 ModUploader 找到 steam_api64.dll 并写入 mod-uploader.log）
Write-Step "上传到创意工坊：$workspace"
Push-Location $uploadRoot
try {
    & $uploader upload -w $workspace
    $exitCode = $LASTEXITCODE
}
finally {
    Pop-Location
}

if ($exitCode -ne 0) {
    Write-Host "上传失败（exit code $exitCode），详情见 $uploadRoot\mod-uploader.log" -ForegroundColor Red
    exit $exitCode
}

if (Test-Path -LiteralPath $modIdPath) {
    $modId = (Get-Content -LiteralPath $modIdPath -Raw).Trim()
    Write-Host "上传成功，创意工坊物品 ID：$modId" -ForegroundColor Green
    Write-Host "https://steamcommunity.com/sharedfiles/filedetails/?id=$modId"
}
else {
    Write-Host '上传成功。' -ForegroundColor Green
}

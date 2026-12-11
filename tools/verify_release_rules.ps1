#requires -Version 5.1
<#
.SYNOPSIS
    校验发布包是否符合官方 Mod 开发规范（https://www.megacrit.com/sts2-mod-rules/）。

.DESCRIPTION
    官方规则要点：
      1. 代码只能是 C# 或 GDScript；不得有原生可执行文件/库（.exe/.so/.dylib/非 .NET 的 .dll），
         不能有 Python / PowerShell / 批处理等其它语言的脚本。
      2. 不得启动其它程序（运行时代码层面，本脚本不检查）。
      3. 不得在运行时按路径加载 DLL/PCK（.dll/.pck 只能通过清单的 has_dll/has_pck/
         extra_dlls/extra_pcks 交给游戏加载）。
      4. 不得混淆/加密代码或数据。

    本脚本由 Selee.csproj 的 VerifyReleaseRules target 在 `dotnet publish` 导出 .pck 之后
    自动调用，也可以手动执行：

        powershell -ExecutionPolicy Bypass -File tools\verify_release_rules.ps1 `
            -ContentDir "C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2\mods\Selee"

    检查内容：
      1. 每个 .pck：按 Godot PCK v3 索引读出全部条目名（导出的是 v3，索引位于
         文件尾，偏移存在文件头第 32 字节）。禁止 Python 脚本、其它语言的脚本、
         原生库/可执行文件，以及打进包里的 .dll（代码必须走清单加载）。
      2. 发布目录下的每个 .dll：必须能被 .NET 读取为程序集（否则是原生库），且程序集
         资源里不得有 Python 脚本。
      3. 发布目录下不得出现脚本类文件（.py/.ps1/.bat/.cmd/.sh）。

    退出码：0 = 干净；1 = 发现违规；其它 = 参数/读取错误。

.PARAMETER ContentDir
    要校验的发布目录（mods\Selee 或 upload\SeleeMod\content）。目录下的所有
    .pck 和 .dll 都会被检查。

.PARAMETER Pck
    可选，显式指定一个或多个 .pck 路径；提供时不再从 ContentDir 查找 .pck。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\verify_release_rules.ps1 -ContentDir ..\..\upload\SeeleMod\content
#>
[CmdletBinding()]
param(
    [string]$ContentDir,
    [string[]]$Pck
)

$ErrorActionPreference = 'Stop'
$script:Failures = New-Object 'System.Collections.Generic.List[string]'
$script:Checked = 0

# 规则 1：不允许出现在发布包里的文件（按扩展名 / 目录名）
$script:ForbiddenExtensions = @(
    '.py', '.pyw', '.pyc', '.pyo',      # Python
    '.ps1', '.psm1', '.bat', '.cmd', '.sh', '.bash',   # 其它语言的脚本
    '.exe', '.so', '.dylib', '.dll'     # 原生代码；.dll 打进 pck 也禁止（必须走清单）
)

function Test-ForbiddenName {
    param([string]$Name)
    $lower = $Name.ToLowerInvariant()
    if ($lower -match '(^|[/\\])__pycache__([/\\]|$)') { return $true }
    foreach ($ext in $script:ForbiddenExtensions) {
        if ($lower.EndsWith($ext)) { return $true }
    }
    return $false
}

# 读取 Godot PCK v3 的全部条目名。
function Get-PckEntryNames {
    param([string]$Path)

    $entries = New-Object 'System.Collections.Generic.List[string]'
    $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    try {
        $reader = New-Object System.IO.BinaryReader($stream)
        $fileLength = [int64]$stream.Length

        $magic = $reader.ReadUInt32()
        if ($magic -ne 0x43504447) {
            throw "不是 Godot PCK 文件（magic=0x$('{0:X8}' -f $magic)）"
        }
        $version = $reader.ReadUInt32()
        if ($version -lt 3) {
            Write-Warning "  ${Path}: PCK v$version 的索引位置未知，跳过索引校验（Godot 4.4+ 导出的是 v3）。"
            return $entries
        }

        # 文件头布局：magic(4) version(4) major(4) minor(4) patch(4) flags(4)
        #              file_base(8) dir_offset(8) ...
        $stream.Position = 32
        $dirOffset = [int64]$reader.ReadUInt64()
        if ($dirOffset -lt 40 -or $dirOffset -ge $fileLength) {
            throw "PCK 目录偏移异常（dir_offset=$dirOffset，文件长度=$fileLength）"
        }

        $stream.Position = $dirOffset
        $count = $reader.ReadUInt32()
        # 每条记录：path_len(4) path(pad 到 4) offset(8) size(8) md5(16) flags(4)
        $tailBytes = 36
        for ($i = 0; $i -lt $count; $i++) {
            $pathLength = $reader.ReadUInt32()
            if ($pathLength -lt 1 -or $pathLength -gt 65535) {
                throw "PCK 索引第 $i 条记录损坏（path_len=$pathLength）"
            }
            $raw = $reader.ReadBytes([int]$pathLength)
            $name = [System.Text.Encoding]::UTF8.GetString($raw).TrimEnd([char]0)
            $entries.Add($name)
            $stream.Position = $stream.Position + $tailBytes
        }

        if ($stream.Position -ne $fileLength) {
            Write-Warning "  ${Path}: 索引结束位置 $($stream.Position) 与文件长度 $fileLength 不一致，索引可能不完整。"
        }
    }
    finally {
        $stream.Dispose()
    }

    return $entries
}

function Assert-Clean {
    param([string]$Label, [string[]]$Names)

    $script:Checked++
    $hits = @($Names | Where-Object { Test-ForbiddenName $_ })
    if ($hits.Count -eq 0) {
        Write-Host ("[OK]   {0}: {1} 个条目，无违规文件" -f $Label, $Names.Count) -ForegroundColor Green
        return
    }
    foreach ($hit in $hits) {
        $script:Failures.Add("$Label -> $hit")
    }
    Write-Host ("[FAIL] {0}: 发现 {1} 个违规条目" -f $Label, $hits.Count) -ForegroundColor Red
}

# ---- 收集要检查的 pck ----
if (-not $Pck -or $Pck.Count -eq 0) {
    if (-not $ContentDir) {
        throw '需要 -ContentDir 或 -Pck。'
    }
    if (-not (Test-Path -LiteralPath $ContentDir)) {
        throw "发布目录不存在：$ContentDir"
    }
    $Pck = @(Get-ChildItem -LiteralPath $ContentDir -Filter '*.pck' | ForEach-Object { $_.FullName })
}

foreach ($pckPath in $Pck) {
    if (-not (Test-Path -LiteralPath $pckPath)) {
        throw "找不到 .pck：$pckPath"
    }
    Assert-Clean -Label $pckPath -Names @(Get-PckEntryNames -Path $pckPath)
}

# ---- 发布目录：脚本文件一律不合格；.dll 必须是 .NET 程序集且不含 Python 资源 ----
if ($ContentDir) {
    $files = @(Get-ChildItem -LiteralPath $ContentDir -File)
    $scriptFiles = @($files | Where-Object { $_.Extension -in @('.py', '.pyw', '.ps1', '.psm1', '.bat', '.cmd', '.sh', '.exe', '.so', '.dylib') })
    $script:Checked++
    if ($scriptFiles.Count -eq 0) {
        Write-Host ("[OK]   {0}: 顶层无脚本/原生文件" -f $ContentDir) -ForegroundColor Green
    }
    else {
        foreach ($file in $scriptFiles) {
            $script:Failures.Add("$ContentDir -> $($file.Name)")
        }
        Write-Host ("[FAIL] {0}: 顶层有 {1} 个脚本/原生文件" -f $ContentDir, $scriptFiles.Count) -ForegroundColor Red
    }

    $dlls = @($files | Where-Object { $_.Extension -eq '.dll' })
    foreach ($file in $dlls) {
        $dllPath = $file.FullName
        try {
            $assembly = [System.Reflection.Assembly]::LoadFile($dllPath)
            $resourceNames = @($assembly.GetManifestResourceNames())
            Assert-Clean -Label $dllPath -Names $resourceNames
        }
        catch {
            $script:Failures.Add("$dllPath -> 不是 .NET 程序集（原生库不允许）")
            Write-Host ("[FAIL] {0}: 无法作为 .NET 程序集读取" -f $dllPath) -ForegroundColor Red
        }
    }
}

Write-Host ''
if ($script:Failures.Count -gt 0) {
    Write-Host '发布包校验失败：以下内容违反 Mod 开发规范' -ForegroundColor Red
    foreach ($failure in $script:Failures) {
        Write-Host "  - $failure" -ForegroundColor Red
    }
    Write-Host '请检查 export_presets.cfg 的 exclude_filter 与 Directory.Build.targets 的剔除规则。' -ForegroundColor Yellow
    exit 1
}

Write-Host ("发布包校验通过：{0} 个产物，未发现违规文件" -f $script:Checked) -ForegroundColor Green
exit 0

#!/usr/bin/env python3
"""仓库文本文件编码检查：UTF-8 可解码性、.ps1 的 UTF-8 BOM、CRLF 统计。

为什么需要
----------
本仓库的发布脚本（tools/*.ps1）由 Windows PowerShell 5.1 执行。PS 5.1 在没有 UTF-8
BOM 时会按系统 ANSI 代码页（中文 Windows 为 GBK）读取 .ps1，中文注释/字符串会被拆成
乱码字节，最终报 `missing '}'`、`unexpected token` 这类看不出根因的解析错误。
2026-12 已经踩过两次：
  - tools/verify_release_rules.ps1（dotnet publish 的发布门禁直接失败）
  - 一个临时测试脚本（同样表现为乱码 + 解析错误）
因此规则是：**含非 ASCII 字符的 .ps1 必须带 UTF-8 BOM**；其余文本文件用 UTF-8
（有无 BOM 均可）；.json 建议不加 BOM。

用法
----
    python tools/check_encoding.py             # 检查 git 跟踪的所有文本文件
    python tools/check_encoding.py --all       # 连未跟踪文件一起检查（跳过 .git/.godot/bin/obj）
    python tools/check_encoding.py a.ps1 b.md  # 只检查指定文件
    python tools/check_encoding.py --verbose   # 额外打印每个文件的行数/CRLF

退出码
------
    0 = 全部通过；1 = 有不合规文件；2 = 参数/环境错误。

说明：本脚本只读，不修改任何文件；发现 .ps1 缺 BOM 时请用编辑器另存为
「UTF-8 with BOM」（PowerShell 5.1 才能正确读取中文）。
"""

from __future__ import annotations

import argparse
import subprocess
import sys
from pathlib import Path

# 需要检查的文本文件扩展名（大小写不敏感）
TEXT_SUFFIXES = {
    ".cs", ".md", ".json", ".ps1", ".psm1", ".py", ".csproj", ".props", ".targets",
    ".cfg", ".godot", ".tscn", ".tres", ".gd", ".sh", ".bat", ".cmd", ".txt",
    ".yml", ".yaml", ".xml", ".html", ".css", ".js", ".editorconfig",
}

# 目录遍历时跳过的目录（--all 模式）
SKIP_DIRS = {".git", ".godot", "bin", "obj", ".idea", ".vs", "__pycache__"}

BOM = b"\xef\xbb\xbf"


def repo_root() -> Path:
    """以本脚本所在目录的上一级作为仓库根目录。"""
    return Path(__file__).resolve().parent.parent


def git_tracked_files(root: Path) -> list[Path]:
    """返回 git 跟踪的文件；没有 git 时回退为全目录遍历。"""
    try:
        out = subprocess.run(
            ["git", "-C", str(root), "ls-files", "-z"],
            check=True, capture_output=True,
        ).stdout
    except (OSError, subprocess.CalledProcessError):
        return walk_all(root)
    names = [n for n in out.decode("utf-8", "replace").split("\0") if n]
    return [root / n for n in names]


def walk_all(root: Path) -> list[Path]:
    files: list[Path] = []
    for path in root.rglob("*"):
        if not path.is_file():
            continue
        if any(part in SKIP_DIRS for part in path.relative_to(root).parts):
            continue
        files.append(path)
    return files


def is_text(path: Path) -> bool:
    name = path.name.lower()
    if name in ("dockerfile", "makefile", ".gitignore", ".gitattributes"):
        return True
    return path.suffix.lower() in TEXT_SUFFIXES


def has_non_ascii(text: str) -> bool:
    return any(ord(ch) > 127 for ch in text)


def check_file(path: Path, root: Path) -> list[str]:
    """返回该文件的问题列表（空列表 = 通过）。"""
    problems: list[str] = []
    try:
        raw = path.read_bytes()
    except OSError as exc:
        return [f"无法读取：{exc}"]

    try:
        text = raw.decode("utf-8-sig")
    except UnicodeDecodeError as exc:
        return [f"不是合法 UTF-8：{exc}"]

    has_bom = raw.startswith(BOM)

    # PowerShell 5.1 + 中文 = 必须带 BOM，否则按 ANSI 读取后乱码/解析失败
    if path.suffix.lower() in (".ps1", ".psm1") and has_non_ascii(text) and not has_bom:
        problems.append("含非 ASCII 但缺少 UTF-8 BOM（Windows PowerShell 5.1 会按 ANSI 读取）")

    # JSON 带 BOM 容易被部分解析器拒绝，这里只提示
    if path.suffix.lower() == ".json" and has_bom:
        problems.append("JSON 带 BOM（多数解析器可用，但建议去掉）")

    if "\r\n" in text and path.suffix.lower() in (".py", ".gd", ".sh"):
        problems.append("使用了 CRLF（该类文件建议 LF，可避免脚本在 Linux 下出现 \\r 问题）")

    return problems


def main() -> int:
    # 中文输出在 Windows 上默认按 GBK 写 stdout，调用方按 UTF-8 读取会乱码（见 docs/开发经验/工程与排错/Python脚本中文输出乱码-stdout.reconfigure-encoding-utf-8-PowerShell-GBK.md）
    try:
        sys.stdout.reconfigure(encoding="utf-8")
    except (AttributeError, OSError):
        pass

    parser = argparse.ArgumentParser(
        description="检查仓库文本文件编码（UTF-8 / .ps1 BOM / CRLF）",
    )
    parser.add_argument("paths", nargs="*", help="只检查指定文件（默认检查全部）")
    parser.add_argument("--all", action="store_true", help="包含未跟踪文件")
    parser.add_argument("--verbose", action="store_true", help="打印每个文件的行数与 CRLF 数")
    args = parser.parse_args()

    root = repo_root()
    if args.paths:
        files = [Path(p) if Path(p).is_absolute() else (root / p) for p in args.paths]
    elif args.all:
        files = walk_all(root)
    else:
        files = git_tracked_files(root)

    files = sorted({f.resolve() for f in files if f.is_file() and is_text(f)})
    if not files:
        print("没有找到可检查的文本文件。")
        return 2

    failures = 0
    for path in files:
        problems = check_file(path, root)
        if problems:
            failures += 1
            rel = path.relative_to(root) if path.is_relative_to(root) else path
            for problem in problems:
                print(f"FAIL  {rel}: {problem}")
        elif args.verbose:
            rel = path.relative_to(root) if path.is_relative_to(root) else path
            raw = path.read_bytes()
            text = raw.decode("utf-8-sig")
            print(f"OK    {rel}  lines={text.count(chr(10)) + 1}  crlf={text.count(chr(13) + chr(10))}  bom={raw.startswith(BOM)}")

    print()
    if failures:
        print(f"检查失败：{failures}/{len(files)} 个文件有问题。")
        print("修复方式：.ps1 用编辑器另存为「UTF-8 with BOM」；其它文件统一存为 UTF-8。")
        return 1
    print(f"检查通过：{len(files)} 个文本文件。")
    return 0


if __name__ == "__main__":
    sys.exit(main())

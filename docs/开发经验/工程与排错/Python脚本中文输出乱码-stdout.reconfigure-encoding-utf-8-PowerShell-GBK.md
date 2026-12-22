# Python脚本中文输出乱码问题

**用户需求：** 通过Bash工具执行Python脚本（如设计文档读取脚本）时，输出中的中文字符显示为乱码

**实现方案：** Windows PowerShell 5.1 的标准输出编码默认为系统ANSI代码页（中文Windows为GBK/GB2312），而非UTF-8。Bash工具捕获输出后按UTF-8解读，导致乱码。在Python脚本开头添加 `sys.stdout.reconfigure(encoding='utf-8')` 强制stdout使用UTF-8编码即可解决。

```python
import sys
sys.stdout.reconfigure(encoding='utf-8')
```

其他无效的尝试（均已验证无法解决）：
- `chcp 65001` — 改变控制台代码页，不影响Python进程的stdout编码
- `[Console]::OutputEncoding = [System.Text.Encoding]::UTF8` — 改变PowerShell的输出编码，但Python的stdout编码在进程启动时已确定
- 将输出重定向到UTF-8文件再用Read工具读取 — 可行但繁琐，每次需额外步骤

**方案来源：** 构建发现问题（执行 `read_design_doc.py` 输出乱码，尝试多种方案后定位到Python stdout编码问题）

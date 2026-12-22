# 本地化描述中的变量名必须与代码中DynamicVar的键名一致

> 原文档目录中保留了此条目，但正文缺失。核心规则：本地化 JSON 描述中引用的变量名必须与代码中 `DynamicVars` 的键名完全一致（`PowerVar<T>` 自动使用能力类名、`DamageVar` → `"Damage"`、`BlockVar` → `"Block"`、`EnergyVar` → `"Energy"`、`CardsVar` → `"Cards"`、`DynamicVar("Name", ...)` → `"Name"`），否则描述中的数值无法正确替换。

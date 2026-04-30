# Checklist - Claude 进程自动关闭功能验收清单

## 代码质量检查
- [ ] `AlertRegions` 数组已扩充，包含所有中英文地区名称变体
- [ ] 新增的 `using System.Diagnostics;` 已添加到文件顶部
- [ ] `_claudeKillAttempted` 标志位已正确声明
- [ ] `IsRestrictedRegion()` 方法使用不区分大小写的包含匹配
- [ ] `KillClaudeProcesses()` 方法正确处理异常（进程已退出、权限不足）
- [ ] `WriteKillLog()` 方法使用现有 `LogDir` 和 `BeijingTz` 常量
- [ ] `CheckAlert()` 方法正确集成新逻辑，不影响原有弹窗功能
- [ ] 代码风格与现有代码一致（缩进、命名、大括号风格）

## 功能逻辑检查
- [ ] 软件启动后首次检测到受限地区 IP 时，自动终止 claude 相关进程
- [ ] 后续 IP 刷新检测到受限地区时，不重复终止进程（`_claudeKillAttempted` 生效）
- [ ] 非受限地区 IP 不会触发任何进程终止
- [ ] IP 查询失败时不会触发进程终止
- [ ] 终止的进程名称包含 "claude"（不区分大小写）
- [ ] 弹窗警告功能 (`AlertWindow`) 仍然正常工作

## 地区名称匹配检查
- [ ] "中国" → 匹配
- [ ] "中国香港" → 匹配
- [ ] "香港" → 匹配
- [ ] "中国澳门" → 匹配
- [ ] "澳门" → 匹配
- [ ] "中国台湾" → 匹配
- [ ] "台湾" → 匹配
- [ ] "China" → 匹配
- [ ] "Hong Kong" → 匹配
- [ ] "Macau" → 匹配
- [ ] "Macao" → 匹配
- [ ] "Hong Kong SAR" → 匹配
- [ ] "Macao SAR" → 匹配
- [ ] "Taiwan" → 匹配
- [ ] "Taiwan, Province of China" → 匹配
- [ ] "United States" → 不匹配
- [ ] "Japan" → 不匹配

## 日志检查
- [ ] 终止 claude 进程后，日志文件中出现 `KillClaude` 记录
- [ ] 日志格式为 `{时间}/KillClaude/{进程名 (PID: xxx)};.../{国家}/{IP}/`
- [ ] 日志写入失败不影响程序运行

## 编译与构建
- [ ] `dotnet build` 无错误
- [ ] `dotnet build` 无新增警告
- [ ] 无新增 NuGet 依赖

## 安全性检查
- [ ] 进程终止操作有完整的异常处理
- [ ] 不会终止自身进程
- [ ] 权限不足时静默跳过，不崩溃

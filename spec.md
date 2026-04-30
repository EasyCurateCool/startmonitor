# IpMonitor - Claude 进程自动关闭功能规格书

## 1. 功能概述

在 IpMonitor 客户端软件启动时，新增自动检测当前 IP 归属地的功能。当检测到 IP 归属地为大中华区（中国、中国香港、中国澳门、中国台湾及其英文名称变体）时，自动扫描 Windows 任务管理器中所有包含 "claude" 关键字的进程，并在第一时间强制关闭这些进程。

## 2. 现有系统分析

### 2.1 技术栈
- **框架**: Avalonia UI 11.3.12 (.NET 8)
- **语言**: C#
- **项目类型**: WinExe 桌面应用
- **UI**: XAML (AXAML)
- **命名空间**: `IpMonitor`

### 2.2 现有核心文件
| 文件 | 职责 |
|------|------|
| `Program.cs` | 入口点，构建 Avalonia 应用 |
| `App.axaml.cs` | 应用初始化，创建 MainWindow |
| `MainWindow.axaml.cs` | 主窗口逻辑：IP 检测、时钟、停靠、拖拽 |
| `MainWindow.axaml` | 主窗口 UI 布局 |
| `AlertWindow.axaml.cs` | IP 地区警告弹窗 |
| `AlertWindow.axaml` | 警告弹窗 UI 布局 |
| `IpMonitor.csproj` | 项目配置文件 |

### 2.3 现有 IP 检测机制
- 使用 4 个并发的 IP 查询 API（ip-api.com、ipwho.is、ipapi.co、ipinfo.io）
- 每 30 秒自动刷新一次
- 已有 `AlertRegions` 数组定义受限制地区列表
- 已有 `CheckAlert()` 方法在检测到受限地区时弹出 `AlertWindow`

### 2.4 现有受限制地区列表
```csharp
private static readonly string[] AlertRegions =
{
    "中国", "中国香港", "中国澳门", "台湾", "中国台湾",
    "China", "Hong Kong", "Macao", "Taiwan"
};
```

> **注意**: 现有列表缺少 "香港"、"澳门" 的独立中文表述，以及英文名 "Macau"、"Hong Kong SAR"、"Macao SAR"、"Taiwan, Province of China" 等变体。需要补充。

## 3. 新增功能详细设计

### 3.1 功能流程

```
软件启动 (Program.Main)
    ↓
构建 Avalonia App (App.OnFrameworkInitializationCompleted)
    ↓
创建 MainWindow
    ↓
MainWindow.Loaded 事件触发
    ↓
执行首次 IP 查询 (FetchIpAsync)
    ↓
获得 IP + 国家/地区名称
    ↓
判断是否为大中华区 (IsRestrictedRegion)
    ↓ 是
扫描并终止所有 claude 相关进程 (KillClaudeProcesses)
    ↓
同时执行原有的 CheckAlert 弹窗警告
```

### 3.2 地区判断逻辑

#### 3.2.1 扩充受限制地区列表
需要在现有 `AlertRegions` 数组中补充以下条目：

**中文表述补充**:
- "香港"（独立表述）
- "澳门"（独立表述）

**英文表述补充**:
- "Macau"（Macao 的另一种拼写）
- "Hong Kong SAR"（香港特别行政区）
- "Macao SAR"（澳门特别行政区）
- "Taiwan, Province of China"（某些 API 返回的格式）

完整列表：
```csharp
private static readonly string[] AlertRegions =
{
    "中国", "中国香港", "香港", "中国澳门", "澳门", "中国台湾", "台湾",
    "China",
    "Hong Kong", "Macau", "Macao",
    "Hong Kong SAR", "Macao SAR",
    "Taiwan", "Taiwan, Province of China"
};
```

#### 3.2.2 模糊匹配策略
采用**不区分大小写的包含匹配**（case-insensitive `Contains`），而非精确匹配。原因：
- 不同 API 返回的国家名称格式可能不一致
- "Hong Kong SAR China" 等复合名称应被 "Hong Kong" 子串匹配到
- "Macao" 应能匹配 "Macao SAR"

### 3.3 Claude 进程终止逻辑

#### 3.3.1 进程检测范围
使用 `System.Diagnostics.Process` 类扫描所有正在运行的进程，筛选条件：
- 进程名称（`Process.ProcessName`）包含 "claude"（不区分大小写）
- 包括但不限于：`claude.exe`、`claude-code.exe`、`claude-desktop.exe` 等任何包含 "claude" 的进程

#### 3.3.2 进程终止策略
1. 使用 `Process.GetProcesses()` 获取所有进程
2. 筛选出 `ProcessName` 包含 "claude"（忽略大小写）的进程
3. 对每个匹配的进程调用 `Process.Kill()` 强制终止
4. 忽略已经退出的进程（`InvalidOperationException`）
5. 仅在软件启动后**首次检测到受限地区**时执行（避免每次 IP 刷新都终止进程）

#### 3.3.3 日志记录
将终止 claude 进程的操作记录到现有日志文件中，格式：
```
2026-04-17 11:30:00/KillClaude/claude (PID: 12345)/中国/1.2.3.4/
```

### 3.4 执行时机

- **首次 IP 查询返回受限地区时**：执行 claude 进程终止
- **后续定时刷新 IP 时**：如果之前已经执行过终止操作，不再重复终止
- 使用标志位 `_claudeKillAttempted` 记录是否已经尝试过终止

### 3.5 错误处理
- 进程终止失败不应影响主程序运行
- 权限不足时静默跳过（某些进程可能需要管理员权限才能终止）
- 网络异常导致 IP 查询失败时，不执行进程终止（宁可漏杀不可错杀）

## 4. 修改文件清单

| 文件 | 修改内容 |
|------|----------|
| `MainWindow.axaml.cs` | 1) 扩充 `AlertRegions` 数组；2) 添加 `_claudeKillAttempted` 标志位；3) 添加 `KillClaudeProcesses()` 方法；4) 添加 `IsRestrictedRegion()` 辅助方法；5) 修改 `CheckAlert()` 或 `ShowSuccess()` 调用链以集成新逻辑 |

## 5. 约束与注意事项

1. **仅影响 Windows 平台**：项目当前仅针对 Windows，`Process.Kill()` 在 .NET 8 上完全兼容
2. **不需要新增 NuGet 包**：`System.Diagnostics.Process` 是 .NET 运行时内置功能
3. **不修改 UI 布局**：此功能为后台静默执行，不涉及 UI 变更
4. **保持现有功能不变**：IP 检测、时钟、停靠、拖拽、弹窗警告等功能保持原样

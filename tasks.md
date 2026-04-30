# Tasks - Claude 进程自动关闭功能

## 任务 1: 扩充受限制地区列表
- **文件**: `src/MainWindow.axaml.cs`
- **位置**: 第 44-48 行 `AlertRegions` 数组
- **操作**: 将现有数组替换为扩充后的完整列表
- **详细变更**:
  ```csharp
  // 旧代码:
  private static readonly string[] AlertRegions =
  {
      "中国", "中国香港", "中国澳门", "台湾", "中国台湾",
      "China", "Hong Kong", "Macao", "Taiwan"
  };

  // 新代码:
  private static readonly string[] AlertRegions =
  {
      "中国", "中国香港", "香港", "中国澳门", "澳门", "中国台湾", "台湾",
      "China",
      "Hong Kong", "Macau", "Macao",
      "Hong Kong SAR", "Macao SAR",
      "Taiwan", "Taiwan, Province of China"
  };
  ```

## 任务 2: 添加 `_claudeKillAttempted` 标志位
- **文件**: `src/MainWindow.axaml.cs`
- **位置**: 在字段区域（第 84 行 `_lastKnownCountry` 之后）添加
- **详细变更**:
  ```csharp
  private bool _claudeKillAttempted;
  ```

## 任务 3: 添加 `using System.Diagnostics;` 引用
- **文件**: `src/MainWindow.axaml.cs`
- **位置**: 文件顶部 using 区域
- **操作**: 添加 `using System.Diagnostics;`（用于 `Process` 类）
- **注意**: 检查现有 using 中是否已包含（当前代码未包含）

## 任务 4: 添加 `IsRestrictedRegion()` 辅助方法
- **文件**: `src/MainWindow.axaml.cs`
- **位置**: 在 `CheckAlert()` 方法之后
- **详细变更**:
  ```csharp
  private bool IsRestrictedRegion(string country)
  {
      foreach (string region in AlertRegions)
      {
          if (country.Contains(region, StringComparison.OrdinalIgnoreCase))
              return true;
      }
      return false;
  }
  ```

## 任务 5: 添加 `KillClaudeProcesses()` 方法
- **文件**: `src/MainWindow.axaml.cs`
- **位置**: 在 `IsRestrictedRegion()` 方法之后
- **详细变更**:
  ```csharp
  private void KillClaudeProcesses(string ip, string country)
  {
      try
      {
          var killed = new List<string>();
          foreach (var proc in Process.GetProcesses())
          {
              try
              {
                  if (proc.ProcessName.Contains("claude", StringComparison.OrdinalIgnoreCase))
                  {
                      string info = $"{proc.ProcessName} (PID: {proc.Id})";
                      proc.Kill();
                      killed.Add(info);
                  }
              }
              catch (InvalidOperationException) { }
              catch (System.ComponentModel.Win32Exception) { }
          }
          if (killed.Count > 0)
              WriteKillLog(ip, country, killed);
      }
      catch { }
  }
  ```

## 任务 6: 添加 `WriteKillLog()` 日志方法
- **文件**: `src/MainWindow.axaml.cs`
- **位置**: 在 `WriteLog()` 方法之后
- **详细变更**:
  ```csharp
  private static void WriteKillLog(string ip, string country, List<string> killed)
  {
      try
      {
          Directory.CreateDirectory(LogDir);
          var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, BeijingTz);
          string ts = now.ToString("yyyy-MM-dd HH:mm:ss");
          string procs = string.Join("; ", killed);
          string line = $"{ts}/KillClaude/{procs}/{country}/{ip}/";
          string file = Path.Combine(LogDir, $"log_{now:yyyy-MM-dd}.txt");
          File.AppendAllText(file, line + Environment.NewLine);
      }
      catch { }
  }
  ```

## 任务 7: 修改 `CheckAlert()` 方法集成新逻辑
- **文件**: `src/MainWindow.axaml.cs`
- **位置**: 第 319-333 行 `CheckAlert()` 方法
- **操作**: 在现有弹窗逻辑之前，添加 claude 进程终止逻辑
- **详细变更**:
  ```csharp
  private void CheckAlert(string ip, string country)
  {
      bool isRestricted  = IsRestrictedRegion(country);
      bool wasRestricted = IsRestrictedRegion(_lastKnownCountry);

      if (isRestricted && country != _lastKnownCountry)
      {
          if (!_claudeKillAttempted)
          {
              KillClaudeProcesses(ip, country);
              _claudeKillAttempted = true;
          }

          var alert = new AlertWindow(ip, country);
          alert.Show();
      }

      _lastKnownCountry = country;
  }
  ```

## 任务 8: 编译验证
- **操作**: 执行 `dotnet build` 确保项目编译通过
- **验证点**: 无编译错误、无警告

## 任务依赖关系
```
任务 1 (扩充地区列表)
  ↓
任务 2 (添加标志位) + 任务 3 (添加 using)
  ↓
任务 4 (IsRestrictedRegion) + 任务 5 (KillClaudeProcesses) + 任务 6 (WriteKillLog)
  ↓
任务 7 (修改 CheckAlert 集成)
  ↓
任务 8 (编译验证)
```

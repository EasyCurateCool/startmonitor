# IpMonitor

一款检测 IP 地址并展示北京时间的桌面悬浮窗软件，支持贴边停靠隐藏，方便使用 VPN 的用户实时明确当前 IP 归属地。

## 功能特性

- 🌐 **IP 归属地检测** - 使用多个 API 并发查询，确保准确性
- ⏰ **北京时间显示** - 实时显示中国标准时间
- 📌 **贴边停靠** - 支持贴顶隐藏/展开，不占用桌面空间
- 🖱️ **自由拖拽** - 可拖动到屏幕任意位置
- ⚠️ **地区警告** - 检测到敏感地区时弹出警告
- 🛡️ **Claude 进程保护** - 在敏感地区或网络异常时自动关闭 Claude 相关进程

## 技术栈

- **框架**: Avalonia UI 11.3.12
- **语言**: C# (.NET 8)
- **平台**: Windows

## 项目结构

```
src/
├── Program.cs              # 程序入口
├── App.axaml/.cs           # 应用初始化
├── MainWindow.axaml/.cs    # 主窗口（IP检测、时钟、停靠逻辑）
├── AlertWindow.axaml/.cs   # 地区警告弹窗
├── IpMonitor.csproj        # 项目文件
└── ...
```

## 安全特性

当满足以下任一条件时，软件会自动扫描并终止所有包含 "claude" 关键字的进程：
- IP 归属地为大中华区（中国、香港、澳门、台湾及其英文变体）
- 网络不可用或 IP 查询失败

终止结果会通过弹窗提示（成功/失败）。

## 编译运行

```bash
dotnet build src/IpMonitor.csproj
dotnet run --project src/IpMonitor.csproj
```

## 发布

```bash
dotnet publish src/IpMonitor.csproj -c Release -r win-x64 --self-contained true
```

## 许可证

MIT License

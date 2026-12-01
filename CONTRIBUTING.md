# 贡献指南

欢迎通过 Issue 和 Pull Request 参与改进。

## 开发环境

- Windows 10/11 x64
- .NET 10 SDK（含 Desktop Runtime）
- 可选：NSIS 3.x（用于生成安装包，需将 `makensis.exe` 加入 PATH）

## 本地验证

```powershell
dotnet restore KeyDisplay.slnx
dotnet build KeyDisplay.slnx -c Release
dotnet test tests/KeyDisplay.Core.Tests -c Release
```

## 提交 PR

1. 从 `main` 建分支，改动尽量聚焦单一问题。
2. 保持 Core 层零 WPF/Win32 依赖；平台相关代码放 Infrastructure，UI 放 App。
3. 新功能或行为变更请补充对应单元测试或说明。
4. 按 PR 模板填写变更说明与验证结果。

## 报告问题

用 Issue 模板提供版本、环境、复现步骤；安全相关问题按 [SECURITY.md](SECURITY.md) 的方式处理，不要公开披露。

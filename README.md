# 键显 KeyDisplay

![CI](../../actions/workflows/ci.yml/badge.svg)
![Release](../../actions/workflows/release.yml/badge.svg)
![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6)

实时键鼠输入可视化工具：全局捕获键盘与鼠标动作，以透明置顶、鼠标穿透的覆盖层即时展示组合键，适合录教程、直播演示和远程协作。

**隐私优先**：只读取虚拟键码用于即时显示，不记录、不存储、不发送输入内容；系统或远程注入的模拟按键默认过滤。详见 [SECURITY.md](SECURITY.md)。

## 功能

- **键帽徽章流**：组合键合并展示，固定修饰键排序（Ctrl → Alt → Shift → Win），修饰键独立配色，入场/滞留/淡出动画，历史上限，支持修饰键单按与长按重复开关。
- **鼠标动作**：点击徽章与光标处涟漪可独立开关；滚轮方向箭头动画与「滚轮↑/↓」徽章可独立开关；按住拖拽显示拖拽徽章。
- **全键盘视图**：完整/紧凑两种布局，物理按键实时高亮，左右 Shift 独立成格；锚点、边距、缩放、不透明度可独立于徽章配置。
- **显示模式**：徽章 / 键盘视图 / 两者同开；九宫格固定锚点或跟随光标。
- **过滤策略**：仅组合键（默认）/ 全部按键；忽略清单；前台应用排除；全屏自动暂停。
- **打字辅助**：可选「强制英文标点」开关——中文输入法下拦截主键盘标点键并输出英文标点（默认关闭，仅本机处理，不记录输入内容；支持排除应用与组词兼容开关）。
- **外观**：12 套预设，支持自定义颜色、字号、圆角、边框、间距、透明度和字体。
- **系统集成**：托盘菜单（状态、暂停/恢复、强制英文标点、设置、新手引导、预览、退出）、开机自启、全局暂停热键（被占用自动降级）、多显示器与 PerMonitorV2 DPI、JSON 配置持久化、SelfLog 诊断日志。
- **键名显示**：方向键使用 ↑↓←→，小键盘数字显示 0–9。

文档：[项目介绍](项目介绍.html) · [完整使用说明](使用说明.html) · [代码总览](代码总览.md)。

## 快速开始

1. 到 **GitHub Releases** 下载最新 `KeyDisplay-<版本>.0-setup.exe` 安装包。
2. 安装后从开始菜单或桌面快捷方式启动；首次启动会弹出五步新手引导。
3. 托盘图标可打开设置、暂停/恢复、预览效果或退出；默认暂停热键为 `Ctrl+Alt+B`。

程序需要 Windows 10/11 x64 与 .NET 10 Desktop Runtime；安装包会在缺失运行时给出下载指引并中止。

## 从源码构建

```powershell
git clone <your-repository-url>
cd KeyDisplay
dotnet restore KeyDisplay.slnx
dotnet build KeyDisplay.slnx -c Release
dotnet run --project src/KeyDisplay.App
```

生成免发布包：

```powershell
pwsh -File build/publish.ps1                   # 框架依赖发布
pwsh -File build/publish.ps1 -SelfContained    # 自包含发布
```

生成安装包：需要 NSIS 3.x（将 `makensis.exe` 加入 PATH），然后运行：

```powershell
pwsh -File build/publish-release.ps1
```

产物输出到 `publish/` 与 `发布版/`。

## 测试

```powershell
dotnet test tests/KeyDisplay.Core.Tests -c Release
```

CI 在 Windows 上执行 restore、Release 构建、全部单元测试，并上传免安装构建产物（Actions 页面 Artifacts），见 [CI 工作流](../../actions/workflows/ci.yml)。

打上 `v<版本号>` 标签会触发 [Release 工作流](../../actions/workflows/release.yml)：自动安装 NSIS、生成安装包与 zip、上传 Artifacts，并创建 GitHub Release。标签版本需与 `KeyDisplay.App.csproj` 中的 `<Version>` 一致。

## 项目结构

```
src/
  KeyDisplay.Core           # 纯业务逻辑：ComboEngine、ComboFilter、键名目录、配置模型、布局模型
  KeyDisplay.Infrastructure # 平台层：低级输入钩子、前台探测、显示器枚举、JSON 持久化、托盘、热键、自启
  KeyDisplay.App            # WPF UI：透明覆盖层、设置窗、新手引导、托盘菜单、AppController 编排
tests/KeyDisplay.Core.Tests # xunit 单元测试
tools/IconGen               # GDI+ 代码绘制 app.ico
build/                      # 发布脚本、NSIS 安装包脚本、品牌素材、验证脚本
```

依赖方向：`App → Infrastructure → Core`。Core 不引用任何 WPF/Win32 类型。

## 排障

| 现象 | 说明 |
|------|------|
| 托盘图标不显示 | 检查 Explorer 托盘缓存；程序使用 WinForms NotifyIcon，幽灵条目可清理 TrayNotify 缓存后重启 explorer |
| 热键无效 | 可能被其他软件占用；启动与设置页会显示实际生效的降级热键 |
| 游戏全屏不显示 | 独占全屏不受 DWM 合成支持；可使用无边框/窗口化全屏 |
| 杀毒报键盘记录器 | 程序使用全局低级钩子 API，但不存储或发送输入；源码可审计 |
| 查看日志 | `%LOCALAPPDATA%\KeyDisplay\logs\selflog.txt` |

## 贡献

欢迎提交 Issue 与 PR。请先阅读 [CONTRIBUTING.md](CONTRIBUTING.md) 与 [行为准则](CODE_OF_CONDUCT.md)。安全问题请按 [SECURITY.md](SECURITY.md) 私下报告。

## 许可

[MIT](LICENSE) © 2026 okazaki

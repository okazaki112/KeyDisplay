; 请以 UTF-8 with BOM 格式保存
Unicode true
; 压缩器必须在 MUI2 页宏之前，否则 makensis 报 can't change compressor
SetCompressor /SOLID lzma

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "StrFunc.nsh"
${StrStr} ; 启用字符串查找（用于识别注册表中残留的用户临时目录）

; ── 品牌资源（1.0.5 安装界面美化）──
!define MUI_ICON "..\src\KeyDisplay.App\app.ico"
!define MUI_UNICON "..\src\KeyDisplay.App\app.ico"
!define MUI_ABORTWARNING
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_BITMAP "branding\header.bmp"
!define MUI_HEADERIMAGE_RIGHT
!define MUI_WELCOMEFINISHPAGE_BITMAP "branding\welcome.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "branding\welcome.bmp"
!define MUI_WELCOMEPAGE_TITLE_EXTRA "实时键击可视化 · 录教程不剧透"
!define MUI_FINISHPAGE_NOAUTOCLOSE
!define MUI_FINISHPAGE_RUN "$INSTDIR\KeyDisplay.exe"
; v1.0.7 I06：静默驻留并弹托盘气泡，用户能立刻确认「已启动」，而不是被引导/设置窗再打断
!define MUI_FINISHPAGE_RUN_PARAMETERS "/quiet"
!define MUI_FINISHPAGE_RUN_TEXT "立即启动 键显 KeyDisplay"
; 随包文档：使用说明.html（v1.0.6 用户验收形态，浏览器打开；txt 版已废弃并入卸载清理）
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\使用说明.html"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "查看使用说明"
; v1.0.7 I09：默认只启动程序，不同时弹浏览器打断用户
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION ShowReadme
!define MUI_BGCOLOR "FFFFFF"
!define MUI_TEXTCOLOR "1C1F29"
!define MUI_LINKCOLOR "E8590C"
!define MUI_INSTFILESPAGE_COLORS "1C1F29 F3F5FF"

; ── ASCII 编译期常量（禁止中文硬编码）──
!define PRODUCT_NAME "KeyDisplay"
!define PRODUCT_VERSION "VERSION_PLACEHOLDER" ; 由 publish-release.ps1 从 csproj 版本派生替换
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\KeyDisplay"

; ── 页序列（MUI_LANGUAGE 之前）──
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!define MUI_COMPONENTSPAGE_SMALLDESC
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "SimpChinese"

; ── 中文文案（全部 LangString）──
LangString APP_NAME ${LANG_SIMPCHINESE} "键显 KeyDisplay"
LangString STR_SEC_MAIN ${LANG_SIMPCHINESE} "主程序（必选）"
LangString STR_DONE ${LANG_SIMPCHINESE} "主程序文件已就位，正在创建快捷方式与卸载入口…"
LangString STR_SEC_DESKTOP ${LANG_SIMPCHINESE} "桌面快捷方式"
LangString STR_SEC_START ${LANG_SIMPCHINESE} "开始菜单快捷方式"
LangString STR_UNINST ${LANG_SIMPCHINESE} "卸载 键显 KeyDisplay"
LangString STR_NO_RT ${LANG_SIMPCHINESE} "安装需要 .NET 10 桌面运行时（Desktop Runtime x64）。$\r$\n请先到 https://dotnet.microsoft.com/download/dotnet/10.0 安装后重新运行本安装包。"
LangString STR_KILL_ASK ${LANG_SIMPCHINESE} "键显 KeyDisplay 正在运行。$\r$\n$\r$\n安装新版本需要先终止它；若有未保存的设置改动，请先取消并保存。$\r$\n$\r$\n现在终止键显并继续安装？"
LangString STR_KILL_ASK_UN ${LANG_SIMPCHINESE} "键显 KeyDisplay 正在运行。$\r$\n$\r$\n卸载需要先终止它。$\r$\n$\r$\n现在终止键显并继续卸载？"
LangString STR_KILL_FAIL ${LANG_SIMPCHINESE} "无法终止键显 KeyDisplay。$\r$\n请从任务栏托盘菜单手动退出后，重新运行本程序。"
LangString DESC_SEC_MAIN ${LANG_SIMPCHINESE} "程序文件、卸载入口与系统注册信息（必选）。"
LangString DESC_SEC_DESKTOP ${LANG_SIMPCHINESE} "在桌面创建 键显 KeyDisplay 快捷方式。"
LangString DESC_SEC_START ${LANG_SIMPCHINESE} "在「开始」菜单程序列表创建启动与卸载快捷方式。"

Name $(APP_NAME)
OutFile "VERSION_PLACEHOLDER" ; 由发布脚本替换
InstallDir "$PROGRAMFILES64\${PRODUCT_NAME}"
; 1.0.5：注册表残留的旧/测试路径不应成为推荐安装位置。
; InstallDirRegKey 只认「该目录下确实存在 KeyDisplay.exe」的有效安装，否则保留默认 Program Files。
!define DEFAULT_INSTDIR "$PROGRAMFILES64\${PRODUCT_NAME}"
InstallDirRegKey HKLM "${UNINST_KEY}" "InstallLocation"
RequestExecutionLevel admin
VIProductVersion "${PRODUCT_VERSION}"
VIAddVersionKey "ProductName" "${PRODUCT_NAME}"
VIAddVersionKey "FileVersion" "${PRODUCT_VERSION}"
VIAddVersionKey "FileDescription" "KeyDisplay Installer"
VIAddVersionKey "LegalCopyright" "okazaki"

; ── 前置检测：.NET 10 Desktop Runtime（框架依赖包硬前提，缺失即中止）──
Function .onInit
  SetRegView 64 ; NSIS 是 32 位进程，显式走 64 位注册表视图，卸载显示与路径回读同一视图
  ; 注册表残留路径校验：只识别 Windows 用户临时目录（AppData\Local\Temp），
  ; 不误伤路径中含 \Temp\ 的自定义安装位置（如 D:\Temp\KeyDisplay）。
  ; 真实安装路径（Program Files 或用户自定义）且确有主程序则沿用。
  ; v1.0.6 修复：$INSTDIR 不等于注册表残留值时说明是 /D 显式指定，必须尊重，不得重置
  ReadRegStr $0 HKLM "${UNINST_KEY}" "InstallLocation"
  ${If} $INSTDIR == $0
    IfFileExists "$0\KeyDisplay.exe" check_temp_path 0
      StrCpy $INSTDIR "${DEFAULT_INSTDIR}"
      Goto path_ready
    check_temp_path:
      ${StrStr} $1 "$0" "AppData\Local\Temp"
      StrCmp $1 "" path_ready 0
        StrCpy $INSTDIR "${DEFAULT_INSTDIR}"
  ${EndIf}
  path_ready:
  IfFileExists "$PROGRAMFILES64\dotnet\shared\Microsoft.WindowsDesktop.App\10.*" rt_ok 0
  MessageBox MB_OK|MB_ICONEXCLAMATION $(STR_NO_RT) /SD IDOK
  Abort
  rt_ok:
  ; 主程序在跑会锁死文件：先检测进程，GUI 模式询问终止，静默模式直接终止
  Call EnsureClosed
FunctionEnd

; ── 终止运行中的主程序（nsExec 官方自带插件，零新增依赖）──
Function EnsureClosed
  IfSilent do_kill check_running
 check_running:
  nsExec::ExecToStack 'tasklist /FI "IMAGENAME eq KeyDisplay.exe" /NH'
  Pop $1
  Pop $2
  ${StrStr} $0 $2 "KeyDisplay.exe"
  StrCmp $0 "" skip_kill 0
  MessageBox MB_YESNO|MB_ICONEXCLAMATION $(STR_KILL_ASK) IDYES do_kill
    Abort
 do_kill:
  nsExec::ExecToStack 'taskkill /IM KeyDisplay.exe /F'
  Pop $1
  Pop $2
  IntCmp $1 0 wait_gone
  IntCmp $1 128 skip_kill ; 128=本无此进程，静默模式下的正常路径
  ${IfNot} ${Silent}
    MessageBox MB_OK|MB_ICONSTOP $(STR_KILL_FAIL)
  ${EndIf}
  Abort
 wait_gone:
  Sleep 1500 ; 等 WPF 进程退出、文件句柄释放
 skip_kill:
FunctionEnd

Function un.onInit
  ; v1.0.7 I05：与安装路径对称——先检测进程再询问，程序没跑时不弹「正在运行」的错误信息。
  ; 用 nsExec + findstr 退出码判断，不依赖卸载段不可用的 StrFunc 宏。
  nsExec::ExecToStack 'cmd /C tasklist /FI "IMAGENAME eq KeyDisplay.exe" /NH | findstr /I "KeyDisplay.exe"'
  Pop $1
  Pop $2
  IntCmp $1 0 un_running un_done un_done
 un_running:
  ${IfNot} ${Silent}
    MessageBox MB_YESNO|MB_ICONEXCLAMATION $(STR_KILL_ASK_UN) IDYES un_kill
      Abort
  ${EndIf}
 un_kill:
  nsExec::ExecToStack 'taskkill /IM KeyDisplay.exe /F'
  Pop $1
  Pop $2
  IntCmp $1 0 un_wait
  IntCmp $1 128 un_done
  MessageBox MB_OK|MB_ICONSTOP $(STR_KILL_FAIL) /SD IDOK
  Abort
 un_wait:
  Sleep 1500
 un_done:
FunctionEnd

; ── 安装节区：主程序（必选）+ 快捷方式（可勾） ──
Section "$(STR_SEC_MAIN)" SecMain
  SectionIn RO
  SetOutPath "$INSTDIR"
  File /r "VERSION_PLACEHOLDER" ; 由发布脚本替换
  File /oname=使用说明.html "..\使用说明.html" ; 完成页"查看使用说明"目标
  WriteUninstaller "$INSTDIR\uninst.exe"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayName" "$(APP_NAME)"
  WriteRegStr HKLM "${UNINST_KEY}" "UninstallString" '"$INSTDIR\uninst.exe"'
  WriteRegStr HKLM "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayVersion" "${PRODUCT_VERSION}"
  WriteRegStr HKLM "${UNINST_KEY}" "Publisher" "okazaki"
  WriteRegDWORD HKLM "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINST_KEY}" "NoRepair" 1
  DetailPrint $(STR_DONE)
SectionEnd

Section "$(STR_SEC_DESKTOP)" SecDesktop
  CreateShortcut "$DESKTOP\$(APP_NAME).lnk" "$INSTDIR\KeyDisplay.exe" "" "$INSTDIR\app.ico" 0
SectionEnd

Section "$(STR_SEC_START)" SecStartMenu
  ; NSIS CreateShortcut 不会自动建父目录，必须先创建程序组文件夹
  CreateDirectory "$COMMONSTARTMENU\Programs\$(APP_NAME)"
  CreateShortcut "$COMMONSTARTMENU\Programs\$(APP_NAME)\$(APP_NAME).lnk" "$INSTDIR\KeyDisplay.exe" "" "$INSTDIR\app.ico" 0
  CreateShortcut "$COMMONSTARTMENU\Programs\$(APP_NAME)\$(STR_UNINST).lnk" "$INSTDIR\uninst.exe" "" "$INSTDIR\app.ico" 0
SectionEnd

; ── 组件页说明文案（必须在节区声明之后）──
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} $(DESC_SEC_MAIN)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} $(DESC_SEC_DESKTOP)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecStartMenu} $(DESC_SEC_START)
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; ── 完成页查看使用说明：HTML 走系统默认浏览器关联 ──
; 立即启动完全由完成页复选框控制（MUI 内置：勾选才启动、静默安装不启动），
; 原 .onInstSuccess 的"是否立即启动？"二次询问已按用户反馈移除
Function ShowReadme
  ExecShell open "$INSTDIR\使用说明.html"
FunctionEnd

; ── 卸载节区：删程序文件，保留用户配置（%APPDATA%\KeyDisplay）──
Section "Uninstall"
  SetRegView 64 ; 与安装节区同一注册表视图，DeleteRegKey 才能删到 HKLM 64 位视图的项
  Delete "$INSTDIR\KeyDisplay.exe"
  Delete "$INSTDIR\KeyDisplay.dll"
  Delete "$INSTDIR\KeyDisplay.Core.dll"
  Delete "$INSTDIR\KeyDisplay.Infrastructure.dll"
  Delete "$INSTDIR\KeyDisplay.deps.json"
  Delete "$INSTDIR\KeyDisplay.runtimeconfig.json"
  Delete "$INSTDIR\app.ico"
  Delete "$INSTDIR\使用说明.html"
  Delete "$INSTDIR\使用说明.txt" ; 清理 1.0.5 升级残留的 txt 旧版
  Delete "$INSTDIR\uninst.exe"
  ; 快捷方式与开始菜单目录：不论安装时是否勾选，卸载一律清理
  Delete "$DESKTOP\$(APP_NAME).lnk"
  Delete "$COMMONSTARTMENU\Programs\$(APP_NAME)\$(APP_NAME).lnk"
  Delete "$COMMONSTARTMENU\Programs\$(APP_NAME)\$(STR_UNINST).lnk"
  RMDir "$COMMONSTARTMENU\Programs\$(APP_NAME)"
  RMDir "$INSTDIR"
  DeleteRegKey HKLM "${UNINST_KEY}"
  ; v1.0.10 F09：自启写在 HKCU Run，卸载必须同步清理，否则每次开机弹「找不到文件」
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "KeyDisplay"
SectionEnd
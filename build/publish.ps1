# 键显 KeyDisplay 发布脚本
# 用法:
#   pwsh -File build/publish.ps1                 # 框架依赖 win-x64（用户机需 .NET 10 Desktop Runtime）
#   pwsh -File build/publish.ps1 -SelfContained  # 自包含（免运行时，体积大）
# 版本号单一事实源 = KeyDisplay.App.csproj <Version>
param(
    [switch]$SelfContained
)
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# 1) 门禁：Release 构建 + 单测必须过
Write-Host "[1/4] 测试门禁…"
dotnet test tests/KeyDisplay.Core.Tests -c Release --nologo -v minimal | Select-Object -Last 1
if ($LASTEXITCODE -ne 0) { throw "单测未通过，禁止发布" }

# 2) 版本号取自 csproj（单一事实源）
$ver = (dotnet msbuild src/KeyDisplay.App/KeyDisplay.App.csproj -getProperty:Version).Trim()
if (-not $ver) { throw "无法读取版本号" }
$rid = "win-x64"
$mode = if ($SelfContained) { "self-contained" } else { "framework-dependent" }
$out = Join-Path $root "publish\KeyDisplay_v${ver}_${rid}_$mode"
Write-Host "[2/4] 发布 v$ver ($mode, $rid) → $out"

# 3) 发布（WPF 不支持 PublishSingleFile+trim，交付目录 + zip）
dotnet publish src/KeyDisplay.App -c Release -r $rid --self-contained:$SelfContained `
    -p:Version=$ver -p:DebugType=none -o $out --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw "publish 失败" }

# 4) 打包 zip + 指纹
$zip = Join-Path $root "publish\KeyDisplay_v${ver}_${rid}_$mode.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $out "*") -DestinationPath $zip
$exe = Join-Path $out "KeyDisplay.exe"
if (-not (Test-Path $exe)) { throw "产物 exe 缺失" }
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash.Substring(0,16)
Write-Host "[3/4] 产物核对: exe SHA256前16=$hash size=$((Get-Item $exe).Length) bytes"
Write-Host "[4/4] zip: $zip ($([Math]::Round((Get-Item $zip).Length/1MB,1)) MB)"
Write-Host "DONE v$ver"

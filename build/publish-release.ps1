# 键显 KeyDisplay 发布版构建脚本（Windows PowerShell 5.1+，无参数）
# 构建 → 复制产物到 ./发布版/<版本号>/
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# 版本号：从项目配置单一事实源读取
$csproj = Join-Path $root "src\KeyDisplay.App\KeyDisplay.App.csproj"
if (-not (Test-Path $csproj)) { throw "找不到项目配置: $csproj" }
if ((Get-Content $csproj -Raw) -notmatch '<Version>([^<]+)</Version>') { throw "无法从 csproj 读取版本号" }
$ver = $Matches[1].Trim()
if (-not $ver) { throw "版本号为空" }

$ver4 = "$ver.0"
$stage = Join-Path $root "publish\_stage_$ver"
$dest = Join-Path $root "发布版\KeyDisplay-$ver"
$setupDir = Join-Path $root "发布版\KeyDisplay-$ver4-setup"

Write-Host "[1/8] 开始构建 v$ver …"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
$buildLog = & dotnet publish src/KeyDisplay.App -c Release -r win-x64 --self-contained false `
    -p:Version=$ver -p:DebugType=none -o $stage --nologo -v quiet 2>&1
if ($LASTEXITCODE -ne 0) {
    Write-Host ($buildLog | Out-String)
    throw "构建失败，退出码 $LASTEXITCODE"
}
Write-Host "[2/8] 构建成功"

if (-not (Test-Path (Join-Path $stage "KeyDisplay.exe"))) { throw "产物 KeyDisplay.exe 缺失" }
if (-not (Test-Path $dest)) { New-Item -ItemType Directory -Path $dest -Force | Out-Null }
if (-not (Test-Path $setupDir)) { New-Item -ItemType Directory -Path $setupDir -Force | Out-Null }
Copy-Item -Path (Join-Path $stage "*") -Destination $dest -Recurse -Force
Write-Host "[3/8] 复制完成 → $dest"

$count = (Get-ChildItem $dest -File).Count
Write-Host "[4/8] 发布版产物 $count 个文件"

# 安装包：基于 setup.nsi 生成临时脚本（替换硬编码版本/路径），不改原脚本
# 优先用 PATH 中的 makensis（开源检出不含 .nsis-toolchain），本地工具链作为回退
$cmd = Get-Command makensis -ErrorAction SilentlyContinue
$makensis = if ($cmd) { $cmd.Source } else { Join-Path $root ".nsis-toolchain\nsis-3.13\makensis.exe" }
$nsiSrc = Join-Path $root "build\setup.nsi"
if (-not (Test-Path $makensis)) {
    throw "找不到 makensis：请安装 NSIS 3.x 并将 makensis.exe 加入 PATH，或在本地放置 .nsis-toolchain/nsis-3.13/makensis.exe"
}
if (-not (Test-Path $nsiSrc)) { throw "找不到 NSIS 脚本: $nsiSrc" }
$nsiText = Get-Content $nsiSrc -Raw -Encoding UTF8
$nsiText = $nsiText -replace '!define PRODUCT_VERSION "[^"]+"', "!define PRODUCT_VERSION `"$ver4`""
$nsiText = $nsiText -replace 'OutFile "[^"]+"', "OutFile `"..\\发布版\\KeyDisplay-$ver4-setup\\KeyDisplay-$ver4-setup.exe`""
$nsiText = $nsiText -replace 'File /r "[^"]+"', "File /r `"..\\publish\\_stage_$ver\\*.*`""
$nsiTmp = Join-Path $root "build\setup.generated.nsi"
[System.IO.File]::WriteAllText($nsiTmp, $nsiText, [System.Text.UTF8Encoding]::new($true))

Write-Host "[5/8] 生成安装包 v$ver4 …"
$nsiLog = & $makensis $nsiTmp 2>&1
if ($LASTEXITCODE -ne 0) {
    Write-Host ($nsiLog | Out-String)
    throw "安装包生成失败，退出码 $LASTEXITCODE"
}
$setup = Join-Path $setupDir "KeyDisplay-$ver4-setup.exe"
if (-not (Test-Path $setup)) { throw "安装包产物缺失: $setup" }
Write-Host "[6/8] 安装包完成 → $setup ($([Math]::Round((Get-Item $setup).Length/1MB,1)) MB)"

# 发布完成后清理构建产物：publish/ + 全部 obj/bin + 临时 NSI。
# 发布版/ 是交付物，.nsis-toolchain 的 Bin 是工具自带目录——两者绝不删。
Write-Host "[7/8] 清理构建产物 …"
$cleanFail = 0
$publishRoot = Join-Path $root "publish"
if (Test-Path $publishRoot) {
    try { Remove-Item -LiteralPath $publishRoot -Recurse -Force -ErrorAction Stop }
    catch { Write-Host "  ! 清理失败: publish/ — $($_.Exception.Message)"; $cleanFail++ }
}
$buildDirs = Get-ChildItem -Path $root -Directory -Recurse -Force -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -cin @('obj', 'bin') -and $_.FullName -notlike '*\发布版\*' -and $_.FullName -notlike '*\.nsis-toolchain\*' }
foreach ($d in $buildDirs) {
    try { Remove-Item -LiteralPath $d.FullName -Recurse -Force -ErrorAction Stop }
    catch { Write-Host "  ! 清理失败: $($d.FullName) — $($_.Exception.Message)"; $cleanFail++ }
}
if (Test-Path $nsiTmp) { Remove-Item -LiteralPath $nsiTmp -Force -ErrorAction SilentlyContinue }
$removed = @($buildDirs).Count
Write-Host "[8/8] 已清理 publish/ + $removed 个 obj/bin 目录 + 临时 NSI（失败 $cleanFail）"
Write-Host "DONE v$ver → $dest"

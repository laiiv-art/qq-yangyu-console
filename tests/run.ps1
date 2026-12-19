# QQ养鱼一体化控制台 · 自动化测试（Windows / PowerShell 5.1+）
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File tests\run.ps1 [-SkipBuild]
# 说明：全部测试数据放在 tests\.work（已忽略），不会碰本机真实设置与数据目录。

param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
Set-Location -LiteralPath $Root
$Exe = Join-Path $Root 'SnowLumaConsole.exe'
$Work = Join-Path $PSScriptRoot '.work'
if (Test-Path -LiteralPath $Work) { Remove-Item -LiteralPath $Work -Recurse -Force }
New-Item -ItemType Directory -Path $Work | Out-Null
$script:Failures = 0
$script:Fixture = $null
$nodeCmd = (Get-Command node -ErrorAction Stop).Source

function Assert-True {
    param($Cond, [string]$Message)
    if (-not $Cond) { throw $Message }
}
function Assert-Contains {
    param([string]$Text, [string]$Needle, [string]$Label)
    if ($Text.IndexOf($Needle, [System.StringComparison]::Ordinal) -lt 0) { throw "$Label 缺少 '$Needle'" }
}
function Get-TextFile {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { throw "文件不存在：$Path" }
    return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8)
}
function Step {
    param([string]$Name, [scriptblock]$Body)
    Write-Host "== $Name"
    try {
        & $Body
        Write-Host '   通过' -ForegroundColor Green
    } catch {
        Write-Host ('   失败：' + $_.Exception.Message) -ForegroundColor Red
        $script:Failures++
    }
}
function Invoke-App {
    param([string[]]$AppArgs, [hashtable]$EnvVars)
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $Exe
    $quoted = @()
    foreach ($a in $AppArgs) {
        if ($a -match '[\s"]') { $quoted += ('"' + ($a -replace '"', '\"') + '"') } else { $quoted += $a }
    }
    $psi.Arguments = ($quoted -join ' ')
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    if ($EnvVars) {
        foreach ($k in $EnvVars.Keys) { $psi.EnvironmentVariables[[string]$k] = [string]$EnvVars[$k] }
    }
    $p = [System.Diagnostics.Process]::Start($psi)
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit(120000)) {
        try { $p.Kill() } catch { }
        throw ('进程超时（120 秒）：' + ($AppArgs -join ' '))
    }
    $p.WaitForExit()
    return [pscustomobject]@{ ExitCode = $p.ExitCode; Stdout = $outTask.Result; Stderr = $errTask.Result }
}
function New-TestTemp {
    param([string]$Name)
    $p = Join-Path $Work $Name
    New-Item -ItemType Directory -Path $p -Force | Out-Null
    return $p
}
function Assert-TempClean {
    param([string]$TempDir, [string]$Label)
    $left = @(Get-ChildItem -LiteralPath $TempDir -Recurse -File -ErrorAction SilentlyContinue)
    if ($left.Count -gt 0) { throw ($Label + ' 临时目录残留文件：' + ($left[0].FullName)) }
}

try {
    Step '构建（build.bat）' {
        if (-not $SkipBuild) {
            $env:CI = '1'
            & cmd.exe /c build.bat
            if ($LASTEXITCODE -ne 0) { throw ('build.bat 退出码 ' + $LASTEXITCODE) }
        }
        Assert-True (Test-Path -LiteralPath $Exe) '找不到 SnowLumaConsole.exe'
    }

    # 启动本地 HTTP 夹具
    $fixtureScript = Join-Path $PSScriptRoot 'http-fixture.mjs'
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $nodeCmd
    $psi.Arguments = '"' + $fixtureScript + '" --work-dir "' + $Work + '"'
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $script:Fixture = [System.Diagnostics.Process]::Start($psi)
    $script:FixtureOut = $script:Fixture.StandardOutput.ReadToEndAsync()
    $script:FixtureErr = $script:Fixture.StandardError.ReadToEndAsync()
    $portFile = Join-Path $Work 'port.txt'
    for ($i = 0; $i -lt 100 -and -not (Test-Path -LiteralPath $portFile); $i++) { Start-Sleep -Milliseconds 100 }
    if (-not (Test-Path -LiteralPath $portFile)) {
        $errText = ''
        try { if ($script:FixtureErr.Wait(2000)) { $errText = $script:FixtureErr.Result } } catch { }
        throw ('HTTP 夹具未启动：' + $errText)
    }
    $port = [int](Get-Content -LiteralPath $portFile -Raw).Trim()
    $base = "http://127.0.0.1:$port"

    Step 'CLI --selftest' {
        $d = Join-Path $Work 'data-selftest'
        $r = Invoke-App -AppArgs @('--selftest') -EnvVars @{ SNOWLUMA_DATA_DIR = $d }
        Assert-True ($r.ExitCode -eq 0) ('退出码 ' + $r.ExitCode)
        $t = Get-TextFile (Join-Path $d 'logs\selftest.txt')
        Assert-Contains $t '服务端口状态：' 'selftest.txt'
        Assert-Contains $t 'DSH 自动发现：' 'selftest.txt'
    }

    Step 'CLI --probe-dsh 身份分级' {
        $d = Join-Path $Work 'data-probe'
        $cases = @(
            @{ Url = "$base"; Level = 'Strong'; Code = 0 },
            @{ Url = "$base/weak"; Level = 'Weak'; Code = 0 },
            @{ Url = "$base/root-only"; Level = 'Weak'; Code = 0 },
            @{ Url = "$base/plain"; Level = 'None'; Code = 2 }
        )
        foreach ($c in $cases) {
            $log = Join-Path $d 'logs\probe-dsh.log'
            if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log -Force }
            $r = Invoke-App -AppArgs @('--probe-dsh', $c.Url) -EnvVars @{ SNOWLUMA_DATA_DIR = $d }
            Assert-True ($r.ExitCode -eq $c.Code) ("probe " + $c.Url + " 退出码 " + $r.ExitCode + "，期望 " + $c.Code)
            $t = Get-TextFile $log
            Assert-Contains $t ('level=' + $c.Level) ("probe " + $c.Url)
        }
    }

    Step 'CLI 组件下载（成功 / 校验失败 / 磁盘不足 / 已就绪跳过）' {
        $data = Join-Path $Work 'data-comp'
        $tmp = New-TestTemp 'tmp-comp'
        $envs = @{
            SNOWLUMA_DATA_DIR = $data
            SNOWLUMA_COMPONENTS_JSON = (Join-Path $Work 'manifest.json')
            TEMP = $tmp
            TMP = $tmp
        }
        $out1 = Join-Path $Work 'comp1.txt'
        $r = Invoke-App -AppArgs @('--components-run', 'only:demo-ok', '--components-out', $out1) -EnvVars $envs
        Assert-True ($r.ExitCode -eq 0) ('components-run only:demo-ok 退出码 ' + $r.ExitCode)
        $t = Get-TextFile $out1
        Assert-Contains $t 'result=完成：1 成功 · 0 跳过 · 0 失败' 'comp1.txt'
        Assert-Contains $t 'row=demo-ok|已就绪' 'comp1.txt'
        Assert-True (Test-Path -LiteralPath (Join-Path $Work 'out\demo-ok\app.txt')) 'demo-ok 未安装成功'
        Assert-TempClean $tmp '正常安装后'

        Remove-Item -LiteralPath (Join-Path $Work 'out\demo-ok') -Recurse -Force
        $out2 = Join-Path $Work 'comp2.txt'
        $r = Invoke-App -AppArgs @('--components-run', 'all', '--components-out', $out2) -EnvVars $envs
        Assert-True ($r.ExitCode -eq 0) ('components-run all 退出码 ' + $r.ExitCode)
        $t = Get-TextFile $out2
        Assert-Contains $t 'result=完成：1 成功 · 0 跳过 · 2 失败' 'comp2.txt'
        Assert-Contains $t 'SHA-256 不匹配' 'comp2.txt'
        Assert-Contains $t '磁盘空间不足' 'comp2.txt'
        Assert-Contains $t 'row=demo-skip|已就绪' 'comp2.txt'
        Assert-Contains $t 'row=demo-manual|需手动' 'comp2.txt'
        Assert-True (Test-Path -LiteralPath (Join-Path $Work 'out\demo-ok\app.txt')) 'demo-ok 未安装成功（all）'
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $Work 'out\demo-bad'))) 'demo-bad 不应落盘'
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $Work 'out\demo-huge'))) 'demo-huge 不应落盘'
        Assert-TempClean $tmp '失败隔离后'
    }

    Step 'CLI 组件下载（慢速取消）' {
        $data = Join-Path $Work 'data-cancel'
        $tmp = New-TestTemp 'tmp-cancel'
        $envs = @{
            SNOWLUMA_DATA_DIR = $data
            SNOWLUMA_COMPONENTS_JSON = (Join-Path $Work 'manifest-slow.json')
            TEMP = $tmp
            TMP = $tmp
            SABER_TEST_CANCEL_MS = '500'
        }
        $out = Join-Path $Work 'cancel.txt'
        $r = Invoke-App -AppArgs @('--components-run', 'only:demo-slow', '--components-out', $out) -EnvVars $envs
        Assert-True ($r.ExitCode -eq 0) ('取消测试退出码 ' + $r.ExitCode)
        $t = Get-TextFile $out
        Assert-Contains $t 'result=完成：0 成功 · 1 跳过 · 0 失败' 'cancel.txt'
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $Work 'out\demo-slow'))) '取消后不应落盘'
        Assert-TempClean $tmp '取消后'
    }

    Step 'CLI 清单刷新（更新 / 降级保护）与检查更新' {
        $data = Join-Path $Work 'data-catalog'
        $r = Invoke-App -AppArgs @('--refresh-catalog') -EnvVars @{
            SNOWLUMA_DATA_DIR = $data
            SNOWLUMA_COMPONENTS_JSON = (Join-Path $Work 'manifest.json')
        }
        Assert-True ($r.ExitCode -eq 0) ('refresh-catalog 退出码 ' + $r.ExitCode)
        $log = Get-TextFile (Join-Path $data 'logs\catalog-refresh.log')
        Assert-Contains $log 'ok=True' 'catalog-refresh.log'
        Assert-Contains $log 'updated=2026-12-21' 'catalog-refresh.log'
        Assert-Contains $log '清单已更新' 'catalog-refresh.log'
        $cacheText = Get-TextFile (Join-Path $data 'cache\components.json')
        Assert-Contains $cacheText '2026-12-21' 'cache/components.json'

        $r = Invoke-App -AppArgs @('--catalog-info') -EnvVars @{ SNOWLUMA_DATA_DIR = $data }
        Assert-True ($r.ExitCode -eq 0) ('catalog-info 退出码 ' + $r.ExitCode)
        $info = Get-TextFile (Join-Path $data 'logs\catalog-info.log')
        Assert-Contains $info 'fromCache=True' 'catalog-info.log'
        Assert-Contains $info 'updated=2026-12-21' 'catalog-info.log'
        Assert-Contains $info 'count=1' 'catalog-info.log'

        $d2 = Join-Path $Work 'data-catalog-downgrade'
        $r = Invoke-App -AppArgs @('--refresh-catalog') -EnvVars @{
            SNOWLUMA_DATA_DIR = $d2
            SNOWLUMA_COMPONENTS_JSON = (Join-Path $Work 'manifest-downgrade.json')
        }
        Assert-True ($r.ExitCode -eq 2) ('降级测试退出码 ' + $r.ExitCode + '，期望 2')
        $log = Get-TextFile (Join-Path $d2 'logs\catalog-refresh.log')
        Assert-Contains $log 'ok=False' 'catalog-refresh.log（降级）'
        Assert-Contains $log '拒绝降级' 'catalog-refresh.log（降级）'
        Assert-True (-not (Test-Path -LiteralPath (Join-Path $d2 'cache\components.json'))) '降级清单不应写入缓存'

        $d3 = Join-Path $Work 'data-update'
        $r = Invoke-App -AppArgs @('--update-check') -EnvVars @{
            SNOWLUMA_DATA_DIR = $d3
            SNOWLUMA_UPDATE_API = "$base/latest.json"
        }
        Assert-True ($r.ExitCode -eq 0) ('update-check 新版本退出码 ' + $r.ExitCode)
        $log = Get-TextFile (Join-Path $d3 'logs\update-check.log')
        Assert-Contains $log 'ok=True' 'update-check.log'
        Assert-Contains $log 'hasUpdate=True' 'update-check.log'
        Assert-Contains $log 'tag=v9.9.9' 'update-check.log'
        Assert-Contains $log 'version=9.9.9' 'update-check.log'

        $r = Invoke-App -AppArgs @('--update-check') -EnvVars @{
            SNOWLUMA_DATA_DIR = $d3
            SNOWLUMA_UPDATE_API = "$base/latest-old.json"
        }
        Assert-True ($r.ExitCode -eq 0) ('update-check 旧版本退出码 ' + $r.ExitCode)
        $log = Get-TextFile (Join-Path $d3 'logs\update-check.log')
        Assert-Contains $log 'hasUpdate=False' 'update-check.log（旧版本）'
        Assert-Contains $log '已是最新版本' 'update-check.log（旧版本）'

        $r = Invoke-App -AppArgs @('--update-check') -EnvVars @{
            SNOWLUMA_DATA_DIR = $d3
            SNOWLUMA_UPDATE_API = "$base/latest-bad.json"
        }
        Assert-True ($r.ExitCode -eq 2) ('update-check 坏响应退出码 ' + $r.ExitCode + '，期望 2')
        $log = Get-TextFile (Join-Path $d3 'logs\update-check.log')
        Assert-Contains $log 'ok=False' 'update-check.log（坏响应）'
    }

    Step '链接检查脚本（本地夹具）' {
        $report = Join-Path $Work 'link-report.md'
        & $nodeCmd (Join-Path $Root 'scripts\check-links.mjs') --manifest (Join-Path $Work 'links.json') --out $report --timeout 5000
        Assert-True ($LASTEXITCODE -eq 0) ('check-links.mjs 退出码 ' + $LASTEXITCODE)
        $t = Get-TextFile $report
        Assert-Contains $t '失效 0' 'link-report.md'
        Assert-Contains $t '异常 0' 'link-report.md'
    }

    Step '仓库一致性检查' {
        & $nodeCmd (Join-Path $Root 'tests\check-consistency.mjs')
        Assert-True ($LASTEXITCODE -eq 0) ('check-consistency.mjs 退出码 ' + $LASTEXITCODE)
    }
}
finally {
    if ($script:Fixture -and -not $script:Fixture.HasExited) {
        try { Stop-Process -Id $script:Fixture.Id -Force -ErrorAction SilentlyContinue } catch { }
    }
}

if ($script:Failures -gt 0) {
    Write-Host ("测试失败：" + $script:Failures + " 项") -ForegroundColor Red
    exit 1
}
Write-Host '全部测试通过' -ForegroundColor Green
exit 0

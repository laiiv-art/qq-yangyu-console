<#
QQ养鱼一体化控制台 · 外部组件获取脚本
纯文本脚本，读取 components.json，只从清单里的官方地址下载，并做 SHA-256 / SHA-512 校验。
不修改 SnowLumaConsole 的 settings.json；如需自定义目录，用 -InstallDir 或先改清单里的 installDir。
#>
param(
    [switch]$All,
    [string[]]$Only,
    [switch]$WhatIf,
    [switch]$SkipLarge,
    [string]$InstallDir,
    [string]$Manifest,
    [switch]$RefreshManifest,
    [switch]$Info,
    [switch]$Help
)
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ParentDir = Split-Path -Parent $ScriptDir

function Get-DataDir {
    if ($env:SNOWLUMA_DATA_DIR) { return $env:SNOWLUMA_DATA_DIR }
    $portable = $false
    if ($Portable) { $portable = $true }
    foreach ($d in @($ScriptDir, $ParentDir)) {
        if ($d -and (Test-Path -LiteralPath (Join-Path $d 'portable.txt'))) { $portable = $true; break }
    }
    if ($portable) {
        foreach ($d in @($ScriptDir, $ParentDir)) {
            if ($d -and (Test-Path -LiteralPath (Join-Path $d 'portable.txt'))) { return $d }
        }
        return $ParentDir
    }
    if ($env:LOCALAPPDATA) { return (Join-Path $env:LOCALAPPDATA 'SnowLumaConsole') }
    return (Join-Path $ParentDir 'data')
}
$script:DataDir = Get-DataDir

function Get-SettingsPath {
    if ($env:SNOWLUMA_SETTINGS -and (Test-Path -LiteralPath $env:SNOWLUMA_SETTINGS)) { return $env:SNOWLUMA_SETTINGS }
    $cands = @()
    foreach ($d in @($ScriptDir, $ParentDir)) {
        if ($d -and (Test-Path -LiteralPath (Join-Path $d 'portable.txt'))) { $cands += (Join-Path $d 'settings.json') }
    }
    $cands += (Join-Path $script:DataDir 'settings.json')
    $cands += (Join-Path $ScriptDir 'settings.json')
    $cands += (Join-Path $ParentDir 'settings.json')
    foreach ($p in $cands) { if (Test-Path -LiteralPath $p) { return $p } }
    return $null
}

function Test-ManifestJson([string]$path) {
    try {
        $r = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($r.components -and @($r.components).Count -gt 0) { return $r }
    } catch { }
    return $null
}

$script:ManifestSource = ''
if (-not $Manifest) {
    if ($env:SNOWLUMA_COMPONENTS_JSON) {
        $Manifest = $env:SNOWLUMA_COMPONENTS_JSON
        $script:ManifestSource = '环境变量'
    } else {
        $local = $null
        foreach ($p in @((Join-Path $ScriptDir 'components.json'), (Join-Path $ParentDir 'components.json'))) {
            if (-not $local -and (Test-Path -LiteralPath $p)) { $local = $p }
        }
        $cache = Join-Path $script:DataDir 'cache\components.json'
        $cacheObj = $null
        if (Test-Path -LiteralPath $cache) { $cacheObj = Test-ManifestJson $cache }
        if ($cacheObj) {
            $localObj = $null
            if ($local) { $localObj = Test-ManifestJson $local }
            $useCache = $false
            if (-not $localObj) { $useCache = $true }
            else {
                try {
                    if ([DateTime]::Parse([string]$cacheObj.updated) -ge [DateTime]::Parse([string]$localObj.updated)) { $useCache = $true }
                } catch { $useCache = $false }
            }
            if ($useCache) { $Manifest = $cache; $script:ManifestSource = '缓存清单' }
        }
        if (-not $Manifest -and $local) { $Manifest = $local; $script:ManifestSource = '本地清单' }
    }
} else {
    $script:ManifestSource = '指定参数'
}

function Show-Help {
    Write-Host @'
用法：
  获取外部组件.cmd                       进入交互菜单
  获取外部组件.cmd -All                  下载安装所有缺失的自动组件
  获取外部组件.cmd -Only node,snowluma  只处理指定组件（id 见清单）
  获取外部组件.cmd -All -WhatIf          只输出下载计划，不下载
  获取外部组件.cmd -All -SkipLarge       跳过体积大于 200 MB 的自动组件
  获取外部组件.cmd -All -InstallDir D:\components  覆盖安装根目录（每个组件用其 id 作为子目录）
  获取外部组件.cmd -Manifest path\to\components.json
  获取外部组件.cmd -RefreshManifest         从清单 catalogUrl 下载最新清单到数据目录缓存
  获取外部组件.cmd -Info                   显示解析到的数据目录、清单和设置文件

数据目录顺序：环境变量 SNOWLUMA_DATA_DIR → 便携模式（程序目录有 portable.txt）→ %LOCALAPPDATA%\SnowLumaConsole

组件 id 与名称见 components.json 或交互菜单表格。
语音包（voice-pack）默认需手动获取，脚本会提示发布页，不会自动下载。
'@
}

if ($Help) { Show-Help; exit 0 }
if (-not $Manifest -or -not (Test-Path -LiteralPath $Manifest)) {
    Write-Host '[错误] 找不到 components.json。请把它放在本脚本同级，或使用 -Manifest 指定路径。' -ForegroundColor Red
    exit 1
}
$Manifest = (Resolve-Path -LiteralPath $Manifest).Path
try {
    $root = Get-Content -LiteralPath $Manifest -Raw -Encoding UTF8 | ConvertFrom-Json
    $comps = @($root.components)
} catch {
    Write-Host ('[错误] 清单解析失败：' + $_.Exception.Message) -ForegroundColor Red
    exit 1
}
if ($comps.Count -eq 0) { Write-Host '[错误] 清单里没有组件。' -ForegroundColor Red; exit 1 }

if ($RefreshManifest) {
    $url = [string]$root.catalogUrl
    if (-not $url -or ($url -notmatch '^https://' -and $url -notmatch '^http://(127\.0\.0\.1|localhost)(:|/|$)')) {
        Write-Host '[错误] 清单 catalogUrl 缺失或不安全（必须为 https，本机测试除外）。' -ForegroundColor Red
        exit 1
    }
    $tmp = Join-Path $env:TEMP ('snowluma-manifest-' + [Guid]::NewGuid().ToString('N') + '.json')
    try {
        try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }
        $wc = New-Object Net.WebClient
        $wc.Headers.Add('User-Agent', 'SnowLumaConsole-Setup/1.5')
        $wc.DownloadFile($url, $tmp)
        if ((Get-Item -LiteralPath $tmp).Length -gt 524288) { throw '清单超过 512 KB 上限' }
        $new = Get-Content -LiteralPath $tmp -Raw -Encoding UTF8 | ConvertFrom-Json
        if (-not $new.updated) { throw '清单缺少 updated' }
        if ([DateTime]::Parse([string]$new.updated) -lt [DateTime]::Parse([string]$root.updated)) {
            throw ('拒绝降级：服务器 updated=' + [string]$new.updated + ' 早于本地 ' + [string]$root.updated)
        }
        $cnt = 0
        foreach ($c in @($new.components)) {
            if (-not $c.id -or -not $c.name) { throw '清单组件缺少 id/name' }
            if ($c.kind -ne 'manual') {
                $okHash = (([string]$c.sha256) -match '^[0-9a-fA-F]{64}$') -or (([string]$c.sha512) -match '^[0-9a-fA-F]{128}$') -or (([string]$c.sha512) -match '^[A-Za-z0-9+/]{86}==$')
                if (-not $okHash) { throw ('组件 ' + $c.id + ' 缺少有效的校验值') }
            }
            $cnt++
        }
        if ($cnt -eq 0) { throw '清单没有组件' }
        $cacheDir = Join-Path $script:DataDir 'cache'
        New-Item -ItemType Directory -Force -Path $cacheDir | Out-Null
        $dest = Join-Path $cacheDir 'components.json'
        Copy-Item -LiteralPath $tmp -Destination ($dest + '.new') -Force
        Move-Item -LiteralPath ($dest + '.new') -Destination $dest -Force
        Write-Host ('清单已刷新：updated=' + [string]$new.updated + '，组件 ' + $cnt + ' 项 → ' + $dest) -ForegroundColor Green
        exit 0
    } catch {
        Write-Host ('[错误] 刷新清单失败：' + $_.Exception.Message) -ForegroundColor Red
        exit 1
    } finally {
        try { if (Test-Path -LiteralPath $tmp) { Remove-Item -Force -LiteralPath $tmp } } catch { }
    }
}

$script:SettingsPath = Get-SettingsPath
$script:SettingsPaths = @{}
$script:IdToSettingsKey = @{ dsh = 'DshDesktop'; node = 'Node'; snowluma = 'SnowLuma'; surfcore = 'SurfCore'; 'voice-pack' = 'VoicePack' }
if ($script:SettingsPath) {
    try {
        $s = Get-Content -LiteralPath $script:SettingsPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($s.Paths) {
            foreach ($p in $s.Paths.PSObject.Properties) { $script:SettingsPaths[$p.Name] = [string]$p.Value }
        }
    } catch { }
}

if ($Info) {
    Write-Host ('数据目录：' + $script:DataDir)
    Write-Host ('清单：' + $Manifest + '（' + $script:ManifestSource + '，updated=' + [string]$root.updated + '）')
    if ($script:SettingsPath) { Write-Host ('设置文件：' + $script:SettingsPath) } else { Write-Host '设置文件：（未找到，将使用清单默认路径）' }
    exit 0
}

function Get-DisplayName($c) {
    if ([string]::IsNullOrEmpty([string]$c.short)) { return [string]$c.name }
    return ([string]$c.name + '（' + [string]$c.short + '）')
}

function Get-CheckDirs($c) {
    $dirs = @()
    $key = $script:IdToSettingsKey[$c.id]
    if ($key -and $script:SettingsPaths.ContainsKey($key)) {
        $p = [Environment]::ExpandEnvironmentVariables([string]$script:SettingsPaths[$key]).Trim('"')
        if ($p) {
            if ($c.id -eq 'node') {
                if (Test-Path -LiteralPath $p -PathType Leaf) { $dirs += (Split-Path -Parent $p) }
            } else { $dirs += $p }
        }
    }
    $dirs += (Get-Target $c)
    return $dirs
}

function Format-Size([double]$b) {
    if ($b -le 0) { return '—' }
    if ($b -ge 1GB) { return ('{0:N1} GB' -f ($b / 1GB)) }
    if ($b -ge 1MB) { return ('{0:N1} MB' -f ($b / 1MB)) }
    if ($b -ge 1KB) { return ('{0:N0} KB' -f ($b / 1KB)) }
    return ('{0:N0} B' -f $b)
}

function Get-Target($c) {
    if ($script:InstallDir) { return (Join-Path ([Environment]::ExpandEnvironmentVariables($script:InstallDir)) $c.id) }
    return [Environment]::ExpandEnvironmentVariables([string]$c.installDir)
}

function Test-Component($c) {
    $list = @($c.expectFiles | Where-Object { $_ })
    if ($list.Count -eq 0) { return $false }
    foreach ($dir in (Get-CheckDirs $c)) {
        $ok = $true
        foreach ($f in $list) {
            $p = Join-Path $dir ([Environment]::ExpandEnvironmentVariables([string]$f))
            if (-not (Test-Path -LiteralPath $p)) { $ok = $false; break }
        }
        if ($ok) { return $true }
    }
    return $false
}

function Test-HashMatch([string]$hex, [string]$expected) {
    $e = $expected.Trim()
    if ($e -match '^[0-9a-fA-F]+$' -and $e.Length -eq $hex.Length) { return ($hex.ToLowerInvariant() -eq $e.ToLowerInvariant()) }
    try {
        $bytes = [Convert]::FromBase64String($e)
        $b64hex = -join ($bytes | ForEach-Object { $_.ToString('x2') })
        return ($hex.ToLowerInvariant() -eq $b64hex.ToLowerInvariant())
    } catch { return $false }
}

function Get-Status($c) {
    if (Test-Component $c) { return 'OK' }
    if ($c.kind -eq 'manual') { return 'MANUAL' }
    return 'MISSING'
}

function Show-Table {
    Write-Host ''
    Write-Host '  编号  id          组件                     状态      大小      说明'
    Write-Host '  ' + ('-' * 86)
    for ($i = 0; $i -lt $comps.Count; $i++) {
        $c = $comps[$i]
        $st = Get-Status $c
        $tag = switch ($st) {
            'OK' { '[已就绪]' }
            'MANUAL' { '[需手动]' }
            default { '[未安装]' }
        }
        $color = switch ($st) {
            'OK' { 'Green' }
            'MANUAL' { 'Yellow' }
            default { 'Red' }
        }
        $size = if ($c.sizeBytes -gt 0) { Format-Size $c.sizeBytes } else { '—' }
        $note = [string]$c.role
        if ([string]::IsNullOrEmpty($note)) { $note = [string]$c.downloadPage }
        Write-Host ('  {0,-4} {1,-11} {2,-23} {3,-10} {4,-9} {5}' -f ($i + 1), $c.id, (Get-DisplayName $c), $tag, $size, $note) -ForegroundColor $color
    }
    Write-Host ''
}

function Show-ComponentDetail($c) {
    Write-Host ''
    Write-Host ('  ' + (Get-DisplayName $c) + '  id=' + $c.id)
    Write-Host ('  作用：' + [string]$c.role)
    Write-Host ('  版本：' + [string]$c.version)
    Write-Host ('  大小：' + (Format-Size $c.sizeBytes))
    Write-Host ('  许可：' + [string]$c.license)
    Write-Host ('  页面：' + [string]$c.downloadPage)
    Write-Host ('  安装到：' + (Get-Target $c))
    if ($c.notes) { Write-Host ('  说明：' + [string]$c.notes) }
    Write-Host ''
}

function Show-Docs {
    $candidates = @(
        (Join-Path $ScriptDir 'docs\首次使用.md'),
        (Join-Path (Split-Path -Parent $ScriptDir) 'docs\首次使用.md')
    )
    foreach ($p in $candidates) {
        if (Test-Path -LiteralPath $p) { Start-Process -FilePath $p; return }
    }
    Write-Host '未找到 docs\首次使用.md，正在打开项目主页…' -ForegroundColor Yellow
    Start-Process 'https://github.com/laiiv-art/qq-yangyu-console#首次使用'
}

function Get-InstallList([string[]]$ids) {
    $result = @()
    foreach ($c in $comps) {
        if ($ids -and $ids.Count -gt 0) {
            if ($ids -notcontains $c.id) { continue }
        }
        if (Test-Component $c) { continue }
        if ($c.kind -eq 'manual') { continue }
        if ([string]::IsNullOrEmpty([string]$c.assetUrl)) { continue }
        if ($SkipLarge -and $c.sizeBytes -gt 209715200) {
            Write-Host ('  [跳过] ' + $c.name + '：超过 200 MB（-SkipLarge）') -ForegroundColor Yellow
            continue
        }
        $result += $c
    }
    return $result
}

function Invoke-Batch([string[]]$ids) {
    $list = @(Get-InstallList $ids)
    if ($list.Count -eq 0) {
        Write-Host '没有需要下载安装的自动组件。' -ForegroundColor Green
        return
    }
    $total = 0.0
    Write-Host ''
    Write-Host '  即将处理：'
    foreach ($c in $list) {
        $total += [double]$c.sizeBytes
        Write-Host ('    - {0}（{1}，{2}） -> {3}' -f $c.name, $c.short, (Format-Size $c.sizeBytes), (Get-Target $c))
        if ($WhatIf) {
            Write-Host ('      下载：' + [string]$c.assetUrl)
        }
    }
    Write-Host ('  合计约 ' + (Format-Size ($total * 2)) + '（按需要 2 倍磁盘空间估算，含解压临时文件）')
    if ($WhatIf) {
        Write-Host '  （-WhatIf：仅输出计划，未下载任何文件）' -ForegroundColor Yellow
        return
    }
    $ans = Read-Host '  开始下载安装？[Y/n]'
    if ($ans -and $ans -notmatch '^[Yy]') { Write-Host '已取消。'; return }

    $ok = 0; $fail = 0; $skip = 0
    $n = 0
    foreach ($c in $list) {
        $n++
        Write-Host ''
        Write-Host ('[{0}/{1}] {2}（{3}）' -f $n, $list.Count, $c.name, $c.short) -ForegroundColor Cyan
        $r = Install-One $c
        if ($r -eq 'ok') { $ok++ } elseif ($r -eq 'fail') { $fail++ } else { $skip++ }
    }
    Write-Host ''
    Write-Host ('完成：' + $ok + ' 成功 · ' + $skip + ' 跳过 · ' + $fail + ' 失败')
    if ($fail -gt 0) { Write-Host '有组件失败。可查看上面的错误信息，重新运行脚本重试；仍失败时打开安装说明手动下载。' -ForegroundColor Yellow }
}

function Install-One($c) {
    $target = Get-Target $c
    $tempRoot = Join-Path $env:TEMP 'snowluma-setup'
    $file = [string]$c.fileName
    if ([string]::IsNullOrEmpty($file)) {
        try { $file = [IO.Path]::GetFileName(([Uri]$c.assetUrl).AbsolutePath) } catch { $file = ($c.id + '.download') }
    }
    $part = Join-Path $tempRoot ($file + '.part')
    $extractDir = Join-Path $tempRoot ($c.id + '-extract')

    if ($c.sizeBytes -gt 0) {
        try {
            $rootPath = [IO.Path]::GetPathRoot($target)
            $free = (New-Object IO.DriveInfo($rootPath)).AvailableFreeSpace
            $need = [double]$c.sizeBytes * 2
            if ($free -lt $need) {
                Write-Host ('  [失败] 磁盘空间不足：' + $rootPath + ' 仅剩 ' + (Format-Size $free) + '，至少需要 ' + (Format-Size $need)) -ForegroundColor Red
                return 'fail'
            }
        } catch { }
    }

    New-Item -ItemType Directory -Force -Path $tempRoot | Out-Null
    try {
        try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }
        Write-Host ('  下载：' + [string]$c.assetUrl)
        $wc = New-Object Net.WebClient
        $wc.Headers.Add('User-Agent', 'SnowLumaConsole-Setup/1.5')
        $wc.DownloadFile([string]$c.assetUrl, $part)

        if ($c.sha256) {
            $h = (Get-FileHash -Algorithm SHA256 -LiteralPath $part).Hash.ToLowerInvariant()
            if (-not (Test-HashMatch $h ([string]$c.sha256))) { throw '校验失败：SHA-256 不匹配（文件可能损坏，请重试）' }
            Write-Host '  校验：SHA-256 通过'
        } elseif ($c.sha512) {
            $h = (Get-FileHash -Algorithm SHA512 -LiteralPath $part).Hash.ToLowerInvariant()
            if (-not (Test-HashMatch $h ([string]$c.sha512))) { throw '校验失败：SHA-512 不匹配（文件可能损坏，请重试）' }
            Write-Host '  校验：SHA-512 通过'
        } else {
            throw '清单缺少校验值，拒绝安装（请刷新清单或联系维护者）'
        }

        if ($c.kind -eq 'installer') {
            New-Item -ItemType Directory -Force -Path $target | Out-Null
            $dest = Join-Path $target $file
            Copy-Item -LiteralPath $part -Destination $dest -Force
            Write-Host ('  [成功] 安装包已下载：' + $dest)
            Write-Host '  请双击安装包完成安装，然后回到控制台点「重启后端」或重新运行本脚本检查。'
            return 'ok'
        }

        if (Test-Path -LiteralPath $extractDir) { Remove-Item -Recurse -Force -LiteralPath $extractDir }
        New-Item -ItemType Directory -Force -Path $extractDir | Out-Null
        try {
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            [IO.Compression.ZipFile]::ExtractToDirectory($part, $extractDir)
        } catch {
            throw ('解压失败：' + $_.Exception.Message)
        }
        $src = $extractDir
        $dirs = @(Get-ChildItem -LiteralPath $extractDir -Directory -Force)
        $files = @(Get-ChildItem -LiteralPath $extractDir -File -Force)
        if ($dirs.Count -eq 1 -and $files.Count -eq 0) { $src = $dirs[0].FullName }

        New-Item -ItemType Directory -Force -Path $target | Out-Null
        foreach ($item in Get-ChildItem -LiteralPath $src -Force) {
            $dest = Join-Path $target $item.Name
            if (($item.Name -eq 'config.json' -or $item.Name -eq 'config.toml') -and (Test-Path -LiteralPath $dest)) {
                Write-Host ('  保留已有配置：' + $dest) -ForegroundColor Yellow
                continue
            }
            Copy-Item -LiteralPath $item.FullName -Destination $dest -Recurse -Force
        }

        if ($c.id -eq 'surfcore') {
            $cfgEx = Join-Path $target 'config.example.json'
            $cfg = Join-Path $target 'config.json'
            if ((Test-Path -LiteralPath $cfgEx) -and -not (Test-Path -LiteralPath $cfg)) {
                Copy-Item -LiteralPath $cfgEx -Destination $cfg -Force
                Write-Host '  已生成 config.json（来自 config.example.json），请按需修改'
            }
            $nodeCmd = Get-Command node.exe -ErrorAction SilentlyContinue
            if ($nodeCmd) {
                Push-Location -LiteralPath $target
                try {
                    Write-Host '  正在安装 SurfCore 依赖（npm install，可能需要几分钟）…'
                    & cmd.exe /c "npm install --no-audit --no-fund"
                    if ($LASTEXITCODE -ne 0) { Write-Host '  [提醒] npm install 未成功，请在 SurfCore 目录手动运行 npm install。' -ForegroundColor Yellow }
                    $setup = Join-Path $target 'scripts\setup-dsh.mjs'
                    if (Test-Path -LiteralPath $setup) {
                        Write-Host '  正在执行 scripts\setup-dsh.mjs …'
                        & $nodeCmd.Source $setup
                    }
                } finally { Pop-Location }
            } else {
                Write-Host '  [提醒] 未找到 node，安装 Node.js 后再到 SurfCore 目录运行 npm install。' -ForegroundColor Yellow
            }
        }

        if (-not (Test-Component $c)) { throw '安装后仍缺少清单要求的文件' }
        Write-Host ('  [成功] 已安装到：' + $target) -ForegroundColor Green
        return 'ok'
    } catch {
        Write-Host ('  [失败] ' + $c.name + '：' + $_.Exception.Message) -ForegroundColor Red
        return 'fail'
    } finally {
        try { if (Test-Path -LiteralPath $part) { Remove-Item -Force -LiteralPath $part } } catch { }
        try { if (Test-Path -LiteralPath $extractDir) { Remove-Item -Recurse -Force -LiteralPath $extractDir } } catch { }
    }
}

# ---- 入口 ----
if ($All) {
    Invoke-Batch @()
    exit 0
}
if ($Only -and $Only.Count -gt 0) {
    $ids = @()
    foreach ($raw in $Only) { foreach ($x in ($raw -split ',')) { if ($x.Trim()) { $ids += $x.Trim() } } }
    $unknown = @($ids | Where-Object { $id = $_; -not ($comps | Where-Object { $_.id -eq $id }) })
    if ($unknown.Count -gt 0) {
        Write-Host ('[错误] 未知组件 id：' + ($unknown -join ', ')) -ForegroundColor Red
        Write-Host ('可用 id：' + (($comps | ForEach-Object { $_.id }) -join ', '))
        exit 1
    }
    Invoke-Batch $ids
    exit 0
}
if ($WhatIf) {
    Invoke-Batch @()
    exit 0
}

while ($true) {
    Clear-Host
    Write-Host ''
    Write-Host '  QQ养鱼一体化控制台 · 外部组件获取' -ForegroundColor Cyan
    Write-Host ('  清单：' + $Manifest + '（' + $script:ManifestSource + '）')
    Show-Table
    Write-Host '  1) 下载安装所有缺失的自动组件'
    Write-Host '  2) 选择组件下载（按编号）'
    Write-Host '  3) 查看某个组件详情'
    Write-Host '  4) 查看需手动组件（语音包）的获取方式'
    Write-Host '  5) 打开安装说明'
    Write-Host '  0) 退出'
    Write-Host ''
    $sel = Read-Host '  请选择 [1/2/3/4/5/0]'
    switch ($sel) {
        '1' { Invoke-Batch @() }
        '2' {
            $raw = Read-Host '  输入编号（逗号分隔，如 1,3）'
            $ids = @()
            foreach ($x in ($raw -split '[,，\s]+')) {
                $n = 0
                if ([int]::TryParse($x, [ref]$n) -and $n -ge 1 -and $n -le $comps.Count) { $ids += $comps[$n - 1].id }
            }
            if ($ids.Count -eq 0) { Write-Host '  没有有效编号。' -ForegroundColor Yellow }
            else { Invoke-Batch $ids }
        }
        '3' {
            $raw = Read-Host '  输入编号'
            $n = 0
            if ([int]::TryParse($raw, [ref]$n) -and $n -ge 1 -and $n -le $comps.Count) { Show-ComponentDetail $comps[$n - 1] }
            else { Write-Host '  编号无效。' -ForegroundColor Yellow }
        }
        '4' {
            $manuals = @($comps | Where-Object { $_.kind -eq 'manual' })
            if ($manuals.Count -eq 0) { Write-Host '  当前清单没有需手动获取的组件。' }
            foreach ($m in $manuals) {
                Show-ComponentDetail $m
                Write-Host ('  发布页：' + [string]$m.downloadPage) -ForegroundColor Cyan
            }
        }
        '5' { Show-Docs }
        '0' { exit 0 }
        default { }
    }
    Write-Host ''
    [void](Read-Host '  按回车返回菜单')
}

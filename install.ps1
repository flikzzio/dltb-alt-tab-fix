<#
  Installs (or removes) the Alt+Tab mouse fix for Dying Light: The Beast.

  -Uninstall   remove the launch option and the installed files
  -NoSteam     build only; do not touch Steam (prints the launch option to paste)
#>
param(
    [switch]$Uninstall,
    [switch]$NoSteam
)

$ErrorActionPreference = 'Stop'

$AppId = '3008130'
$GameProcess = 'DyingLightGame_TheBeast_x64_rwdi'
$RawUrl = 'https://raw.githubusercontent.com/flikzzio/dltb-alt-tab-fix/main'
$Dir = Join-Path $env:LOCALAPPDATA 'DLTBAltTabFix'
$Exe = Join-Path $Dir 'DLTBAltTabFix.exe'
$Wrapper = '"' + $Exe + '"'

function Get-NewOptions([string]$Current) {
    # Remove any earlier copy of the fix first, so running twice changes nothing.
    $clean = ($Current -replace '"[^"]*DLTBAltTabFix\.exe"\s*', '').Trim()
    if ($Uninstall) {
        if ($clean -eq '%command%') { return '' }
        return ($clean -replace '^%command%\s+', '')
    }
    if ($clean.Contains('%command%')) { return $clean.Replace('%command%', "$Wrapper %command%") }
    return "$Wrapper %command% $clean".Trim()
}

# Edits only UserLocalConfigStore > Software > Valve > Steam > apps > <AppId> > LaunchOptions.
function Update-LocalConfig([string]$Path) {
    $target = "userlocalconfigstore/software/valve/steam/apps/$AppId"
    $lines = [System.Collections.Generic.List[string]]([IO.File]::ReadAllText($Path) -split "`n")
    $stack = New-Object System.Collections.Generic.List[string]
    $key = ''
    $optionLine = -1
    $closeLine = -1
    $current = ''

    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i].Trim()
        if ($line -eq '{') { $stack.Add($key.ToLowerInvariant()) }
        elseif ($line -eq '}') {
            if (($stack -join '/') -eq $target) { $closeLine = $i; break }
            $stack.RemoveAt($stack.Count - 1)
        }
        elseif ($line -match '^"((?:\\.|[^"\\])*)"$') { $key = $Matches[1] }
        elseif ($line -match '^"LaunchOptions"\s+"((?:\\.|[^"\\])*)"$' -and ($stack -join '/') -eq $target) {
            $optionLine = $i
            $current = $Matches[1] -replace '\\(["\\])', '$1'
        }
    }
    if ($closeLine -lt 0) { return $false }

    $new = Get-NewOptions $current
    if ($new -ceq $current) { return $true }

    $escaped = $new.Replace('\', '\\').Replace('"', '\"')
    $indent = [regex]::Match($lines[$closeLine], '^\s*').Value + "`t"
    $entry = $indent + '"LaunchOptions"' + "`t`t" + '"' + $escaped + '"'
    if ($optionLine -ge 0) { $lines[$optionLine] = $entry }
    else { $lines.Insert($closeLine, $entry) }

    Copy-Item $Path "$Path.dltbfix.bak" -Force
    [IO.File]::WriteAllText($Path, ($lines -join "`n"), (New-Object Text.UTF8Encoding $false))
    return $true
}

function Set-SteamLaunchOption {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if (-not $steam) { return $false }
    $steam = $steam.Replace('/', '\')
    $configs = @(Get-ChildItem "$steam\userdata\*\config\localconfig.vdf" -ErrorAction SilentlyContinue)
    if (-not $configs) { return $false }

    # Steam rewrites this file when it exits, so it has to be closed while we edit.
    $wasRunning = [bool](Get-Process steam -ErrorAction SilentlyContinue)
    if ($wasRunning) {
        Write-Host 'Closing Steam to save the launch option...'
        Start-Process "$steam\steam.exe" -ArgumentList '-shutdown'
        $deadline = (Get-Date).AddSeconds(60)
        while (Get-Process steam -ErrorAction SilentlyContinue) {
            if ((Get-Date) -gt $deadline) { throw 'Steam did not close. Exit Steam yourself, then run this again.' }
            Start-Sleep -Milliseconds 500
        }
    }

    $done = 0
    try {
        foreach ($config in $configs) {
            if (Update-LocalConfig $config.FullName) { $done++ }
        }
    }
    finally {
        if ($wasRunning) {
            Write-Host 'Starting Steam again...'
            Start-Process explorer.exe -ArgumentList "`"$steam\steam.exe`""
        }
    }
    return ($done -gt 0)
}

if (Get-Process $GameProcess, DLTBAltTabFix -ErrorAction SilentlyContinue) {
    throw 'Close Dying Light: The Beast first, then run this again.'
}

if ($Uninstall) {
    if (-not $NoSteam) { $null = Set-SteamLaunchOption }
    if (Test-Path $Dir) { Remove-Item $Dir -Recurse -Force }
    Write-Host 'Removed. The game starts as it did before.' -ForegroundColor Green
    return
}

New-Item -ItemType Directory -Force $Dir | Out-Null

# Use the source next to this script, or download it when run as a one-liner.
$source = Join-Path $Dir 'AltTabFix.cs'
$local = if ($PSScriptRoot) { Join-Path $PSScriptRoot 'src\AltTabFix.cs' }
if ($local -and (Test-Path $local)) {
    Copy-Item $local $source -Force
}
else {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest "$RawUrl/src/AltTabFix.cs" -OutFile $source -UseBasicParsing
}

# Built on your PC with the C# compiler that ships with Windows.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "C# compiler not found: $csc" }
& $csc /nologo /target:winexe /optimize+ "/out:$Exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll $source
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

if (-not $NoSteam -and (Set-SteamLaunchOption)) {
    Write-Host 'Installed. Start the game from Steam as usual.' -ForegroundColor Green
}
else {
    Write-Host 'Built. In Steam: right-click the game > Properties > Launch Options, and paste:' -ForegroundColor Yellow
    Write-Host "$Wrapper %command%"
}

#requires -Version 7.0
<#
.SYNOPSIS
    Exercise setup and removal using the real published payload on Windows 11 x64.
.EXAMPLE
    .\tests\Installer\Smoke.ps1 -MakeNSIS 'C:\Program Files (x86)\NSIS\makensis.exe' -ReleaseDir .\artifacts\release
.DESCRIPTION
    Run after build.ps1 -Installer. Recompile the same NSIS logic with disposable
    locations, a private manager event and no compression. Never launch the app.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$MakeNSIS,
    [Parameter(Mandatory)][string]$ReleaseDir
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (!$IsWindows -or ![Environment]::Is64BitProcess) { throw 'Use 64-bit PowerShell on Windows.' }
$MakeNSIS = (Resolve-Path -LiteralPath $MakeNSIS).ProviderPath
$ReleaseDir = (Resolve-Path -LiteralPath $ReleaseDir).ProviderPath
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot\..\..").ProviderPath
$payload = Join-Path $ReleaseDir 'RightKit-win-x64'
$version = (Get-Item -LiteralPath "$payload\RightKit.exe").VersionInfo.ProductVersion.Split('+')[0]
if ($version -notmatch '^(\d+\.\d+\.\d+)(?:-preview\.(\d+))?$') { throw "Unexpected version: $version" }
$fileVersion = $Matches[1] + '.' + [int]$Matches[2]
$files = Get-ChildItem -LiteralPath $payload -Recurse -File -Force
$size = [math]::Ceiling(($files | Measure-Object Length -Sum).Sum / 1KB)
$token = 'RightKitSmoke-' + [guid]::NewGuid().ToString('N')
$root = Join-Path $repo "tmp\$token"
$registration = "Software\$token"
$arp = "HKCU:\$registration\Uninstall"
$run = "HKCU:\$registration\Run"
$approved = "HKCU:\$registration\StartupApproved\Run"
$eventName = "Local\$token"
$shortcut = "$root\RightKit.lnk"
$default = "$root\Default"
$custom = "$root\自定义 Ứng dụng\RightKit"
$nested = "$root\New\Deep\RightKit"
$data = "$root\Profile"
$setup = "$root\RightKit-Setup-win-x64.exe"
$limitLine = Get-Content -LiteralPath "$ReleaseDir\check-files.nsh" -First 1
if ($limitLine -notmatch '^!define MaxInstallPath (\d+)$') { throw 'Missing path limit in the installer manifest.' }
$limit = [int]$Matches[1]
if ($custom.Length -gt $limit) { throw 'Use a shorter repository path to run installer tests.' }
$long = "$root\Long".PadRight($limit + 1, 'x')

function Assert-InstallerResult([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
}

function Invoke-SmokeProcess([string]$Exe, [string]$Arguments, [switch]$Reject) {
    # NSIS requires /D=... last, without quotes, including when the path has spaces.
    $p = Start-Process -FilePath $Exe -WorkingDirectory $root -ArgumentList $Arguments -WindowStyle Hidden -PassThru -Wait
    if (($p.ExitCode -ne 0) -ne $Reject.IsPresent) {
        throw "Unexpected exit $($p.ExitCode) from $Exe $Arguments"
    }
}

function Test-SmokeInstall([string]$Path) {
    $entry = Get-ItemProperty -LiteralPath $arp
    Assert-InstallerResult ($entry.InstallLocation -eq $Path -and $entry.DisplayVersion -eq $version) 'Bad upgrade registration'
    Assert-InstallerResult ($entry.QuietUninstallString -eq ('"' + $Path + '\Uninstall.exe" /S')) 'Bad uninstall path'
    $link = (New-Object -ComObject Shell.Application).Namespace($root).ParseName('RightKit.lnk').GetLink
    Assert-InstallerResult ($link.Path -eq "$Path\RightKit.exe") "Bad shortcut target '$($link.Path)' for $Path"
    foreach ($file in $files) {
        $dest = Join-Path $Path ([IO.Path]::GetRelativePath($payload, $file.FullName))
        Assert-InstallerResult ((Get-Item -LiteralPath $dest).Length -eq $file.Length) "Bad payload: $dest"
    }
}

function Test-SmokeRemoval([string]$Path) {
    Invoke-SmokeProcess "$Path\Uninstall.exe" '/S'
    foreach ($item in @($arp, $shortcut, "$Path\RightKit.exe", "$Path\Uninstall.exe")) {
        Assert-InstallerResult (!(Test-Path -LiteralPath $item)) "Uninstall left $item"
    }
}

# Refuse to compile if a future installer changes the known integration points.
# Redirect ReleaseDir as well, so no compiler output can overwrite the real setup.
$source = [IO.File]::ReadAllText("$repo\installer\RightKit.nsi")
if (($root + $payload).Contains('$')) { throw 'Choose paths without $ for this NSIS test.' }
$replace = @{
    '!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\RightKit"' = '!define ARP "' + $registration + '\Uninstall"'
    '!define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"' = '!define RUNKEY "' + $registration + '\Run"'
    '$LOCALAPPDATA\Programs\RightKit' = $default
    '$SMPROGRAMS\RightKit.lnk' = $shortcut
    'Local\RightKit.Manager.v1' = $eventName
    '!define Payload "${ReleaseDir}\RightKit-win-x64"' = '!define Payload "' + $payload + '"'
    'SetCompressor /SOLID lzma' = 'SetCompress off'
    'SetCompressorDictSize 32' = ''
}
foreach ($key in $replace.Keys) {
    if (!$source.Contains($key)) { throw "Update test isolation for $key" }
    $source = $source.Replace($key, $replace[$key])
}
$source = $source.Replace('$LOCALAPPDATA\RightKit', $data)
if ($source -match 'CurrentVersion\\|StartupApproved|\$SMPROGRAMS|\$LOCALAPPDATA|RightKit\.Manager\.v1') {
    throw 'Unisolated installer reference'
}
if ((Test-Path -LiteralPath "HKCU:\$registration") -or (Test-Path -LiteralPath $root)) { throw 'Unexpected test collision' }
$null = New-Item -ItemType Directory -Path $root
try {
    [IO.File]::WriteAllText("$root\Test.nsi", $source)
    Copy-Item -LiteralPath "$ReleaseDir\check-files.nsh", "$ReleaseDir\uninstall-files.nsh" -Destination $root
    & $MakeNSIS /V2 /WX /INPUTCHARSET UTF8 "/DReleaseDir=$root" "/DVersion=$version" "/DFileVersion=$fileVersion" "/DSizeKiB=$size" "$root\Test.nsi"
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $setup)) { throw 'Test compilation failed' }
    $null = New-Item -Path $run -Force
    $null = New-Item -Path $approved -Force
    $null = New-Item -ItemType Directory -Path $data, $custom
    [IO.File]::WriteAllText("$data\preferences.json", '{"Language":"ko-KR"}')
    $other = '"' + $root + '\Portable\RightKit.exe" --startup'
    Set-ItemProperty -LiteralPath $run -Name RightKit -Value $other

    $busy = [Threading.EventWaitHandle]::new($false, [Threading.EventResetMode]::AutoReset, $eventName)
    try { Invoke-SmokeProcess $setup '/S' -Reject } finally { $busy.Dispose() }
    Invoke-SmokeProcess $setup "/S /D=$data" -Reject
    Invoke-SmokeProcess $setup "/S /D=$data\Nested" -Reject
    Invoke-SmokeProcess $setup "/S /D=$long" -Reject
    Assert-InstallerResult (!(Test-Path -LiteralPath $long)) 'Created a directory over the payload path limit'
    [IO.File]::WriteAllText("$custom\unrelated.txt", 'keep')
    Invoke-SmokeProcess $setup "/S /D=$custom" -Reject
    Assert-InstallerResult ([IO.File]::ReadAllText("$custom\unrelated.txt") -ceq 'keep') 'Overwrote occupied folder'
    [IO.File]::Delete("$custom\unrelated.txt")
    # Both the junction and its target are private to this test.
    $junction = "$root\Redirect"
    $null = New-Item -ItemType Junction -Path $junction -Target $custom
    try { Invoke-SmokeProcess $setup "/S /D=$junction\Child" -Reject }
    finally { [IO.Directory]::Delete($junction, $false) }
    Assert-InstallerResult (!(Test-Path -LiteralPath "$custom\Child")) 'Followed a directory junction'
    Assert-InstallerResult (!(Test-Path -LiteralPath $arp) -and !(Test-Path -LiteralPath $default)) 'Refusal installed files'
    Invoke-SmokeProcess $setup '/S'
    Test-SmokeInstall $default
    Test-SmokeRemoval $default
    Invoke-SmokeProcess $setup "/S /D=$nested"
    Test-SmokeInstall $nested
    Test-SmokeRemoval $nested
    Assert-InstallerResult ((Get-ItemPropertyValue -LiteralPath $run -Name RightKit) -ceq $other) 'Modified another startup entry'
    Write-Output 'PASS busy manager, occupied/long path, junction, default and nested installs, portable startup ownership'

    Remove-ItemProperty -LiteralPath $run -Name RightKit
    Invoke-SmokeProcess $setup "/S /D=$custom"
    Test-SmokeInstall $custom
    [IO.File]::WriteAllText("$custom\notes.txt", 'keep')
    Set-ItemProperty -LiteralPath $arp -Name DisplayVersion -Value '0.3.0-preview.1'
    [IO.File]::WriteAllText("$custom\README.md", 'previous release')
    $lock = [IO.File]::Open("$custom\RightKit.dll", 'Open', 'Read', 'None')
    try { Invoke-SmokeProcess $setup '/S' -Reject } finally { $lock.Dispose() }
    Assert-InstallerResult ((Get-ItemPropertyValue -LiteralPath $arp -Name DisplayVersion) -eq '0.3.0-preview.1') 'Registered a blocked upgrade'
    Assert-InstallerResult ([IO.File]::ReadAllText("$custom\README.md") -ceq 'previous release') 'Partial upgrade before refusal'
    Invoke-SmokeProcess $setup "/S /D=$default"
    Test-SmokeInstall $custom
    Assert-InstallerResult (!(Test-Path -LiteralPath $default)) 'Upgrade honored a conflicting /D'
    Assert-InstallerResult ($null -eq (Get-Item -LiteralPath $run).GetValue('RightKit')) 'Upgrade enabled startup'
    $startup = '"' + $custom + '\RightKit.exe" --startup'
    Set-ItemProperty -LiteralPath $run -Name RightKit -Value $startup
    Invoke-SmokeProcess $setup '/S'
    Test-SmokeInstall $custom
    Assert-InstallerResult ((Get-ItemPropertyValue -LiteralPath $run -Name RightKit) -ceq $startup) 'Upgrade changed startup'
    # Task Manager can suppress an existing Run command without removing it.
    $disabled = [byte[]](3,0,0,0,1,2,3,4,5,6,7,8)
    $null = New-ItemProperty -LiteralPath $approved -Name RightKit -PropertyType Binary -Value $disabled
    Invoke-SmokeProcess $setup '/S'
    Assert-InstallerResult ((Get-ItemPropertyValue -LiteralPath $run -Name RightKit) -ceq $startup) 'Lost disabled login command'
    Assert-InstallerResult ([Linq.Enumerable]::SequenceEqual([byte[]](Get-ItemPropertyValue -LiteralPath $approved -Name RightKit), $disabled)) 'Changed Task Manager startup state'
    Write-Output 'PASS empty Unicode path, locked payload, in-place upgrade, startup off, on and disabled'

    foreach ($bad in @("$root\Missing", "$custom\..\Invalid")) {
        Set-ItemProperty -LiteralPath $arp -Name InstallLocation -Value $bad
        Invoke-SmokeProcess $setup "/S /D=$default" -Reject
        Invoke-SmokeProcess "$custom\Uninstall.exe" "/S _?=$custom" -Reject
        Assert-InstallerResult (!(Test-Path -LiteralPath $default) -and !(Test-Path -LiteralPath $bad)) 'Used stale registration'
    }
    Set-ItemProperty -LiteralPath $arp -Name InstallLocation -Value $custom
    [IO.File]::Move("$custom\Uninstall.exe", "$root\uninstaller.bak")
    Invoke-SmokeProcess $setup '/S' -Reject
    [IO.File]::Move("$root\uninstaller.bak", "$custom\Uninstall.exe")
    Test-SmokeRemoval $custom
    Assert-InstallerResult ($null -eq (Get-Item -LiteralPath $run).GetValue('RightKit')) 'Stale startup after uninstall'
    Assert-InstallerResult ([IO.File]::ReadAllText("$custom\notes.txt") -ceq 'keep') 'Lost unrelated file'
    Assert-InstallerResult ([IO.File]::ReadAllText("$data\preferences.json") -ceq '{"Language":"ko-KR"}') 'Lost preferences'
    Write-Output 'PASS stale registration, uninstall guard, settings and unrelated files'
}
finally {
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($registration, $false)
    if ((Resolve-Path -LiteralPath $root).ProviderPath -ceq "$repo\tmp\$token" -and
        !((Get-Item -LiteralPath $root).Attributes -band [IO.FileAttributes]::ReparsePoint) -and
        !(Get-ChildItem -LiteralPath $root -Recurse -Force -Attributes ReparsePoint)) {
        [IO.Directory]::Delete($root, $true)
    }
}

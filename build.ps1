[CmdletBinding()]
param(
    [switch]$Offline,
    [switch]$Scan,
    [switch]$Installer,
    [string]$MakeNSIS,
    [string]$Output = (Join-Path $PSScriptRoot "artifacts")
)

$ErrorActionPreference = 'Stop'
function Invoke-RightKitDotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet returned $LASTEXITCODE" }
}

Push-Location $PSScriptRoot
try {
    $Output = [IO.Path]::GetFullPath($Output)
    $destination = Join-Path $Output 'RightKit-win-x64'
    if ($Installer) {
        if (Test-Path -LiteralPath $destination) {
            throw "Use a fresh -Output directory for a release. Already exists: $destination"
        }
        if (!$MakeNSIS) {
            $command = Get-Command makensis.exe -CommandType Application -ErrorAction SilentlyContinue
            $MakeNSIS = if ($command) { $command.Source } else {
                Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'NSIS\makensis.exe'
            }
        }
        if (!(Test-Path -LiteralPath $MakeNSIS -PathType Leaf)) {
            throw "Install NSIS 3.13 or specify -MakeNSIS with the full path to makensis.exe."
        }
        $MakeNSIS = (Resolve-Path -LiteralPath $MakeNSIS).Path
        $nsisHome = Split-Path -Parent $MakeNSIS
        if ((Split-Path -Leaf $nsisHome) -eq 'Bin') { $nsisHome = Split-Path -Parent $nsisHome }
        $nsisNotice = Join-Path $nsisHome 'COPYING'
        if (!(Test-Path -LiteralPath $nsisNotice)) { throw "Missing NSIS notices: $nsisNotice" }
    }
    $options = @()
    if ($Offline) {
        $cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
        $options += @('--source', $cache, '-p:NuGetAudit=false')
    }
    Invoke-RightKitDotNet restore RightKit.sln @options
    # Test and publish the same binaries, without local PDB paths left behind
    # by an incremental developer build.
    Invoke-RightKitDotNet build RightKit.sln --no-restore --no-incremental -c Release '-p:DebugType=None'
    $testArgs = if ($Scan) { @('--', '--scan') } else { @() }
    Invoke-RightKitDotNet run --project tests/RightKit.Tests --no-build -c Release @testArgs

    $archive = Join-Path $Output 'RightKit-win-x64.zip'
    Invoke-RightKitDotNet publish src/RightKit/RightKit.csproj -c Release -r win-x64 --no-build --self-contained true -o $destination '-p:DebugType=None'
    foreach ($required in @('RightKit.exe', 'RightKit.dll', 'RightKit.Core.dll', 'Assets\RightKit.ico', 'Assets\RightKit.png',
                            'coreclr.dll', 'Microsoft.UI.Xaml.dll', 'RightKit.pri', 'App.xbf', 'MainWindow.xbf', 'Landscape.xbf')) {
        if (!(Test-Path -LiteralPath (Join-Path $destination $required))) { throw "Missing $required" }
    }
    Copy-Item -LiteralPath 'docs\portable.md' -Destination (Join-Path $destination 'README.md') -Force
    Copy-Item -LiteralPath 'LICENSE' -Destination (Join-Path $destination 'LICENSE') -Force

    # Include the original notices for the published runtime packs and NuGet
    # dependencies. Some Windows App SDK binaries are copied by MSBuild targets
    # and have no separate entry in the published dependency manifest.
    $assets = Get-Content -LiteralPath 'src\RightKit\obj\project.assets.json' -Raw -Encoding UTF8 | ConvertFrom-Json
    $deps = Get-Content -LiteralPath (Join-Path $destination 'RightKit.deps.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $packages = $deps.libraries.PSObject.Properties.Name -match '^runtimepack\.Microsoft\.NETCore\.App\.Runtime\.'
    if (!$packages) { throw 'Missing .NET runtime pack in RightKit.deps.json' }
    $packages = @($packages -replace '^runtimepack\.', '')
    $packages += $assets.libraries.PSObject.Properties.Name | Where-Object {
        $assets.libraries.$_.type -eq 'package' -and ($_ -like 'Microsoft.WindowsAppSDK*' -or $deps.libraries.$_)
    }
    foreach ($package in $packages) {
        $source = $assets.packageFolders.PSObject.Properties.Name | ForEach-Object {
            Join-Path $_ $package
        } | Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
        if (!$source) { throw "Missing restored package $package" }
        $notices = Get-ChildItem -LiteralPath $source -File | Where-Object {
            $_.Name -match '^(license|notice|third[- ]?party[- ]?notices?)\.txt$'
        }
        if (!$notices) { throw "Missing license files for $package" }
        $target = Join-Path $destination "ThirdPartyNotices\$package"
        [void][IO.Directory]::CreateDirectory($target)
        $notices | Copy-Item -Destination $target -Force
    }

    if ($Installer) {
        $target = Join-Path $destination 'ThirdPartyNotices\NSIS'
        [void][IO.Directory]::CreateDirectory($target)
        Copy-Item -LiteralPath $nsisNotice -Destination (Join-Path $target 'COPYING.txt')
    }

    $stage = Join-Path $Output ("package-" + [guid]::NewGuid().ToString('N') + ".zip")
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($destination, $stage, [IO.Compression.CompressionLevel]::Optimal, $true)
    Move-Item -LiteralPath $stage -Destination $archive -Force
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
    Set-Content -LiteralPath "$archive.sha256" -Encoding ascii -Value "$hash  RightKit-win-x64.zip"
    Write-Output "RightKit x64 | $archive"
    if ($Installer) {
        $version = (Get-Item -LiteralPath (Join-Path $destination 'RightKit.exe')).VersionInfo.ProductVersion.Split('+')[0]
        if ($version -notmatch '^(\d+\.\d+\.\d+)(?:-preview\.(\d+))?$') { throw "Unexpected RightKit version: $version" }
        $numericVersion = $Matches[1] + '.' + [int]$Matches[2]
        $setup = Join-Path $Output 'RightKit-Setup-win-x64.exe'
        $include = Join-Path $Output 'uninstall-files.nsh'
        # Uninstall exactly this build's files. Do not recursively remove the
        # application folder, which may also contain files supplied by the user.
        $files = Get-ChildItem -LiteralPath $destination -File -Recurse -Force
        $directories = Get-ChildItem -LiteralPath $destination -Directory -Recurse -Force
        $lines = foreach ($file in $files) {
            $path = $file.FullName.Substring($destination.Length)
            if ($path.Contains('$')) { throw "Unexpected payload filename: $path" }
            'Delete "$INSTDIR' + $path + '"'
        }
        $lines += foreach ($dir in ($directories | Sort-Object { $_.FullName.Length } -Descending)) {
            'RMDir "$INSTDIR' + $dir.FullName.Substring($destination.Length) + '"'
        }
        Set-Content -LiteralPath $include -Encoding utf8 -Value $lines
        # Keep the directory page and the silent installer within MAX_PATH for
        # the longest payload filename. Check exactly the paths we will touch.
        $paths = @($directories | Sort-Object { $_.FullName.Length }) + @($files)
        $maxSuffix = ($paths | ForEach-Object { $_.FullName.Length - $destination.Length } | Measure-Object -Maximum).Maximum
        $checks = @("!define MaxInstallPath $(259 - $maxSuffix)", '!macro CheckPayload prefix')
        $checks += foreach ($entry in $paths) {
            $kind = if ($entry.PSIsContainer) { 'Directory' } else { 'File' }
            '  StrCpy $R0 "$INSTDIR' + $entry.FullName.Substring($destination.Length) + '"'
            '  Call ${prefix}Check' + $kind
        }
        $checks += @('  StrCpy $R0 "$INSTDIR\Uninstall.exe"', '  Call ${prefix}CheckFile', '!macroend')
        Set-Content -LiteralPath (Join-Path $Output 'check-files.nsh') -Encoding utf8 -Value $checks
        $size = [math]::Ceiling(($files | Measure-Object -Property Length -Sum).Sum / 1KB)
        & $MakeNSIS /V2 /WX /INPUTCHARSET UTF8 "/DReleaseDir=$Output" "/DVersion=$version" "/DFileVersion=$numericVersion" "/DSizeKiB=$size" (Join-Path $PSScriptRoot 'installer\RightKit.nsi')
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $setup)) { throw "Installer build failed." }
        $hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash
        Set-Content -LiteralPath "$setup.sha256" -Encoding ascii -Value "$hash  RightKit-Setup-win-x64.exe"
        Write-Output "RightKit installer | $setup"
    }
}
finally { Pop-Location }

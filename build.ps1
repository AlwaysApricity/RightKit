[CmdletBinding()]
param(
    [switch]$Offline,
    [switch]$Scan,
    [string]$Output = (Join-Path $PSScriptRoot "artifacts")
)

$ErrorActionPreference = 'Stop'
function Invoke-RightKitDotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet returned $LASTEXITCODE" }
}

Push-Location $PSScriptRoot
try {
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

    $Output = [IO.Path]::GetFullPath($Output)
    $destination = Join-Path $Output 'RightKit-win-x64'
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

    $stage = Join-Path $Output ("package-" + [guid]::NewGuid().ToString('N') + ".zip")
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($destination, $stage, [IO.Compression.CompressionLevel]::Optimal, $true)
    Move-Item -LiteralPath $stage -Destination $archive -Force
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
    Set-Content -LiteralPath "$archive.sha256" -Encoding ascii -Value "$hash  RightKit-win-x64.zip"
    Write-Output "RightKit x64 | $archive"
}
finally { Pop-Location }

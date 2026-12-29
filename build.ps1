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
    Invoke-RightKitDotNet build RightKit.sln --no-restore -c Release
    $testArgs = if ($Scan) { @('--', '--scan') } else { @() }
    Invoke-RightKitDotNet run --project tests/RightKit.Tests --no-build -c Release @testArgs

    $Output = [IO.Path]::GetFullPath($Output)
    $destination = Join-Path $Output 'RightKit-win-x64'
    $archive = Join-Path $Output 'RightKit-win-x64.zip'
    Invoke-RightKitDotNet publish src/RightKit/RightKit.csproj -c Release -r win-x64 --no-restore --self-contained true -o $destination '-p:DebugType=None'
    foreach ($required in @('RightKit.exe', 'RightKit.dll', 'RightKit.Core.dll', 'Assets\RightKit.ico', 'Assets\RightKit.png',
                            'coreclr.dll', 'Microsoft.UI.Xaml.dll', 'RightKit.pri', 'App.xbf', 'MainWindow.xbf', 'Landscape.xbf')) {
        if (!(Test-Path -LiteralPath (Join-Path $destination $required))) { throw "Missing $required" }
    }
    Copy-Item -LiteralPath 'docs\portable.md' -Destination (Join-Path $destination 'README.md') -Force
    Copy-Item -LiteralPath 'LICENSE' -Destination (Join-Path $destination 'LICENSE') -Force
    $stage = Join-Path $Output ("package-" + [guid]::NewGuid().ToString('N') + ".zip")
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($destination, $stage, [IO.Compression.CompressionLevel]::Optimal, $true)
    Move-Item -LiteralPath $stage -Destination $archive -Force
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
    Set-Content -LiteralPath "$archive.sha256" -Encoding ascii -Value "$hash  RightKit-win-x64.zip"
    Write-Output "RightKit x64 | $archive"
}
finally { Pop-Location }

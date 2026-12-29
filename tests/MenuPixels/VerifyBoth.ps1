[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ReferenceDirectory,
    [Parameter(Mandatory)][string]$CandidateDirectory
)
$ErrorActionPreference = 'Stop'
$reference = (Get-Item -LiteralPath $ReferenceDirectory).FullName
$candidate = (Get-Item -LiteralPath $CandidateDirectory).FullName
if ($reference -eq $candidate) { throw 'Use separate directories for the two independent captures.' }

# Verify both full frames. No rescaling, alignment, crop, threshold or exclusions.
$project = Join-Path $PSScriptRoot 'MenuPixels.csproj'
dotnet build $project -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'MenuPixels build failed.' }
$runner = Join-Path $PSScriptRoot 'bin/Release/net10.0-windows/MenuPixels.dll'
dotnet $runner --self-test
if ($LASTEXITCODE -ne 0) { throw 'MenuPixels self-test failed.' }
$passed = $true
foreach ($file in 'windows11.png', 'classic.png') {
    $before = Join-Path $reference $file
    $after = Join-Path $candidate $file
    if (!(Test-Path -LiteralPath $before -PathType Leaf) -or !(Test-Path -LiteralPath $after -PathType Leaf)) {
        Write-Output "MISSING $file"
        $passed = $false
        continue
    }
    Write-Output "Comparing $file"
    dotnet $runner $before $after
    if ($LASTEXITCODE -ne 0) { $passed = $false }
}
if (!$passed) { throw 'Both Windows 11 and classic captures must be pixel-identical.' }
Write-Output 'PASS both image pairs. Confirm capture conditions and menu behavior separately.'

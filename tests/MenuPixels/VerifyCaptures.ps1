[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OriginalModern,
    [Parameter(Mandatory)][string]$OriginalClassic,
    [Parameter(Mandatory)][string]$CandidateModern,
    [Parameter(Mandatory)][string]$CandidateClassic
)
$ErrorActionPreference = 'Stop'
$files = foreach ($path in $OriginalModern, $OriginalClassic, $CandidateModern, $CandidateClassic) {
    (Get-Item -LiteralPath $path -ErrorAction Stop).FullName
}
$project = Join-Path $PSScriptRoot 'MenuPixels.csproj'
dotnet build $project -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'MenuPixels build failed.' }
$runner = Join-Path $PSScriptRoot 'bin/Release/net10.0-windows/MenuPixels.dll'
dotnet $runner --self-test
if ($LASTEXITCODE -ne 0) { throw 'MenuPixels self-test failed.' }
dotnet $runner --verify-captures @files
if ($LASTEXITCODE -ne 0) { throw 'Capture evidence or full-frame comparison failed.' }
Write-Output 'PASS both capture pairs. Confirm routing, menu content and interactions separately.'

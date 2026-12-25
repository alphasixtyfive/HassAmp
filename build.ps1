param(
    [string]$DotNetPath = 'dotnet',
    [string]$OutputDirectory = (Join-Path $env:LOCALAPPDATA 'HassAmpBuild'),
    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($OutputDirectory)
$artifacts = Join-Path $root 'build'
$folder = if ($SelfContained) { 'standalone' } else { 'compact' }
$publish = Join-Path $root $folder

Push-Location $PSScriptRoot
try {
    & $DotNetPath test tests -c Release --artifacts-path $artifacts
    if ($LASTEXITCODE) { throw 'Tests failed.' }

    $bundle = @('-p:PublishSingleFile=true')
    if ($SelfContained) {
        $bundle += '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true'
    }
    & $DotNetPath publish src/HassAmp -c Release --artifacts-path $artifacts -r win-x64 `
        --self-contained $SelfContained.IsPresent @bundle -o $publish
    if ($LASTEXITCODE) { throw 'Publish failed.' }

    $expected = @('HassAmp.exe', 'LICENSE', 'NOTICE.md')
    $files = Get-ChildItem -LiteralPath $publish -Recurse -File
    if (Compare-Object $expected $files.Name) {
        throw 'Unexpected publish contents. Use a clean output directory.'
    }
    Write-Host "Built $publish\HassAmp.exe"
}
finally { Pop-Location }

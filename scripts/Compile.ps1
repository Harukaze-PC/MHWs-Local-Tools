param(
    [Parameter(Mandatory = $true)][string[]]$SourceFiles,
    [Parameter(Mandatory = $true)][string]$AssetsDirectory,
    [Parameter(Mandatory = $true)][string]$OutputPath,
    [string]$MainClass
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'Could not find the Windows .NET Framework C# compiler.'
}

$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
[System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($output)) | Out-Null

$target = '/target:winexe'
$entryPoint = @()
if ($MainClass) {
    $target = '/target:exe'
    $entryPoint = @("/main:$MainClass")
}

$icon = Join-Path $AssetsDirectory 'images\app.ico'
$sourceDirectory = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
$manifest = Join-Path $sourceDirectory 'app.manifest'
$resources = [ordered]@{
    'data\skill-dict.json' = 'skills'
    'data\crafted-dict.json' = 'crafted'
    'data\recommendations.json' = 'recommendations'
    'data\skill-prices.json' = 'skillPrices'
    'data\skill-categories.json' = 'skillCategories'
    'data\skill-effects.json' = 'skillEffects'
    'data\decoration-dict.json' = 'decorations'
    'data\planner-catalog.json' = 'plannerCatalog'
    'images\weapon-thumbnails.png' = 'weaponThumbnails'
    'images\field-guide-plate.png' = 'fieldGuidePlate'
}
$resourceOptions = foreach ($resource in $resources.GetEnumerator()) {
    $path = Join-Path $AssetsDirectory $resource.Key
    "/resource:$path,$($resource.Value)"
}

$compilerOptions = @(
    '/nologo'
    '/codepage:65001'
    '/optimize+'
    $target
    "/win32icon:$icon"
    "/win32manifest:$manifest"
    "/out:$output"
    '/r:System.Web.Extensions.dll'
    '/r:System.IO.Compression.dll'
    '/r:System.Xml.Linq.dll'
)
& $compiler @compilerOptions @entryPoint @resourceOptions @SourceFiles
if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE."
}
Copy-Item -LiteralPath (Join-Path $sourceDirectory 'App.config') -Destination ($output + '.config') -Force
Write-Output $output

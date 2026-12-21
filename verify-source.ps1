param(
    [string]$Bin64 = 'D:\SteamLibrary\steamapps\common\SpaceEngineers\Bin64',

    [ValidateSet('Both', 'Legacy', 'Interim')]
    [string]$Runtime = 'Both'
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.cache\dotnet'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.cache\nuget'

$strictUtf8 = [System.Text.UTF8Encoding]::new($false, $true)
foreach ($doc in (git -C $PSScriptRoot ls-files -- '*.md')) {
    try {
        $null = $strictUtf8.GetString([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $doc)))
    } catch {
        throw "Cannot validate UTF-8 in ${doc}: $_"
    }
}

[xml]$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Marigold.xml') -Raw
if ($manifest.PluginData.Description.Length -gt 1000) {
    throw 'PluginHub description exceeds 1000 characters.'
}

$sourceFiles = @()
foreach ($directory in $manifest.PluginData.SourceDirectories.Directory) {
    if ($directory -ne 'src/Marigold.Plugin') {
        throw 'Unexpected production source directory.'
    }

    $sourceFiles += Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $directory) -Filter *.cs -File -Recurse |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }
}

if ($sourceFiles.Count -eq 0) {
    throw 'No production source files.'
}

$check = Join-Path $PSScriptRoot 'artifacts\SourceCheck'
New-Item -ItemType Directory -Path $check -Force | Out-Null

[xml]$project = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src\Marigold.Plugin\Marigold.Plugin.csproj') -Raw
# Pulsar compiles without local or optional development symbols.
foreach ($constant in $project.SelectNodes('/Project/PropertyGroup/DefineConstants')) {
    [void]$constant.ParentNode.RemoveChild($constant)
}
$project.Project.PropertyGroup.AssemblyName = 'Marigold.SourceCheck'
foreach ($pair in @(
    @('EnableDefaultCompileItems', 'false'),
    @('GenerateAssemblyInfo', 'false')
)) {
    $node = $project.CreateElement($pair[0])
    $node.InnerText = $pair[1]
    $null = $project.Project.PropertyGroup.AppendChild($node)
}

$group = $project.CreateElement('ItemGroup')
foreach ($file in $sourceFiles) {
    $node = $project.CreateElement('Compile')
    $node.SetAttribute('Include', $file.FullName)
    $null = $group.AppendChild($node)
}

$null = $project.Project.AppendChild($group)
$projectPath = Join-Path $check 'SourceCheck.csproj'
$project.Save($projectPath)

$frameworks = switch ($Runtime) {
    'Legacy' { @('net48') }
    'Interim' { @('net10.0') }
    default { @('net48', 'net10.0') }
}

foreach ($framework in $frameworks) {
    dotnet build $projectPath -c Release -f $framework --nologo -v minimal -p:UseSharedCompilation=false "-p:Bin64=$Bin64"
    if ($LASTEXITCODE -ne 0) {
        throw "Source-only compilation failed for $framework."
    }

    Write-Output "PASS: source compilation for $framework."
}

Write-Output "PASS: $($sourceFiles.Count) manifest-selected source files compiled without LOCAL_BUILD or generated assembly attributes."
Write-Output 'Source compilation is complete. Verify loading in Pulsar separately as described in docs/RELEASE.md.'

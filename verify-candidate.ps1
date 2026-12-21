param(
    [string]$Bin64 = 'D:\SteamLibrary\steamapps\common\SpaceEngineers\Bin64',
    [switch]$Stress
)

$ErrorActionPreference = 'Stop'
$previous = $env:MARIGOLD_STRESS
try {
    $project = [xml](Get-Content -Raw (Join-Path $PSScriptRoot 'src/Marigold.Plugin/Marigold.Plugin.csproj'))
    $version = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
    foreach ($target in @(
        @{ Runtime = 'Legacy'; Folder = 'Marigold'; Manifest = 'CLR' }
        @{ Runtime = 'Interim'; Folder = 'Marigold-Interim'; Manifest = 'CoreCLR' }
    )) {
        $env:MARIGOLD_STRESS = if ($Stress -and $target.Runtime -eq 'Legacy') { '1' } else { '0' }
        & "$PSScriptRoot/build.ps1" -Runtime $target.Runtime -Bin64 $Bin64
        $folder = Join-Path $PSScriptRoot "artifacts/$($target.Folder)"
        $dll = [Diagnostics.FileVersionInfo]::GetVersionInfo("$folder/plugin.dll")
        $manifest = [xml](Get-Content -Raw "$folder/plugin.xml")
        if ($dll.FileVersion -ne "$version.0" -or $manifest.PluginData.Runtimes -ne $target.Manifest) {
            throw "Unexpected version or runtime in $folder ($($dll.FileVersion), $($manifest.PluginData.Runtimes))"
        }
        $image = [IO.File]::ReadAllBytes("$folder/plugin.dll")
        if ([Text.Encoding]::ASCII.GetString($image).Contains('StartShots') -or
            [Text.Encoding]::Unicode.GetString($image).Contains('/mg ui shots') -or
            [Text.Encoding]::Unicode.GetString($image, 1, $image.Length - 1).Contains('/mg ui shots')) {
            throw "Development screenshot tools found in $folder"
        }
        Write-Output "PASS $version $($target.Runtime) package"
    }
    & "$PSScriptRoot/verify-source.ps1" -Runtime Both -Bin64 $Bin64
} finally {
    $env:MARIGOLD_STRESS = $previous
}

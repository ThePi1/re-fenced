<#
.SYNOPSIS
    Builds both parts of Re-Fenced and packs an installable zip.

.DESCRIPTION
    Builds the server part (ReFenced) and the client part (ReFenced.Client) in Release, then packs
    ReleaseZip\ThePi1-ReFenced-<version>-SPT-<spt version>.zip. The zip mirrors an SPT folder, so
    users extract it into the folder that holds EscapeFromTarkov.exe and SPT_Runtime:

        BepInEx\plugins\ReFenced\ReFenced.Client.dll
        SPT_Runtime\user\mods\ThePi1-ReFenced\ReFenced.dll

    The client part builds against an SPT install's own game files. Build with the game closed.

.PARAMETER SptDir
    The SPT folder to build the client part against (the one with EscapeFromTarkov.exe).
    Defaults to the SPT_DIR environment variable.

.PARAMETER ServerOnly
    Skip the client part and pack the server part alone.

.EXAMPLE
    ./build.ps1 -SptDir "D:\SPT"
#>
[CmdletBinding()]
param(
    [string]$SptDir = $env:SPT_DIR,
    [switch]$ServerOnly
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$serverProject = Join-Path $root 'ReFenced\ReFenced.csproj'
$clientProject = Join-Path $root 'ReFenced.Client\ReFenced.Client.csproj'

function Get-Match([string]$file, [string]$pattern, [string]$what) {
    $match = [regex]::Match((Get-Content -Raw $file), $pattern)
    if (-not $match.Success) { throw "Could not find $what in $file" }
    return $match.Groups[1].Value
}

function Get-OutputDir([string]$project, [string[]]$extra) {
    $dir = (& dotnet msbuild $project -nologo -getProperty:TargetDir -p:Configuration=Release @extra).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $dir) { throw "Could not read the output folder of $project" }
    return $dir.TrimEnd('\', '/')
}

function Invoke-Build([string]$project, [string[]]$extra) {
    & dotnet build $project -c Release --nologo -v quiet @extra
    if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}

# --- versions: the four places must agree ---
$version = Get-Match $serverProject '<Version>([^<]+)</Version>' 'the version'
$versions = [ordered]@{
    'ReFenced.csproj'        = $version
    'ModMetadata.cs'         = Get-Match (Join-Path $root 'ReFenced\ModMetadata.cs') 'Version \{[^}]*\}\s*=\s*new\("([^"]+)"\)' 'the version'
    'ReFenced.Client.csproj' = Get-Match $clientProject '<Version>([^<]+)</Version>' 'the version'
    'Plugin.cs'              = Get-Match (Join-Path $root 'ReFenced.Client\Plugin.cs') 'BepInPlugin\("[^"]+",\s*"[^"]+",\s*"([^"]+)"\)' 'the plugin version'
}
$mismatched = $versions.GetEnumerator() | Where-Object { $_.Value -ne $version }
if ($mismatched) {
    throw "Versions differ: " + (($versions.GetEnumerator() | ForEach-Object { "$($_.Key) $($_.Value)" }) -join ', ')
}
$sptVersion = Get-Match $serverProject 'Include="SPTushonka.Server.Core" Version="([^"]+)"' 'the SPT version'
Write-Host "Re-Fenced $version for SPT $sptVersion"

# --- client part ---
if (-not $ServerOnly) {
    if (-not $SptDir -or -not (Test-Path (Join-Path $SptDir 'EscapeFromTarkov_Data\Managed\Assembly-CSharp.dll'))) {
        throw "Set -SptDir to your SPT folder (the one with EscapeFromTarkov.exe), or set SPT_DIR. Use -ServerOnly to skip the client part."
    }
    Write-Host "Building the client part against $SptDir"
    Invoke-Build $clientProject @("-p:SptDir=$SptDir")
    $clientDll = Join-Path (Get-OutputDir $clientProject @("-p:SptDir=$SptDir")) 'ReFenced.Client.dll'
    if (-not (Test-Path $clientDll)) { throw "The client build produced no $clientDll" }
}

# --- server part (cleared first, so files from old builds don't ship) ---
$serverOut = Get-OutputDir $serverProject @()
if ($serverOut -notlike (Join-Path $root 'ReFenced\bin\*')) { throw "Unexpected server output folder: $serverOut" }
if (Test-Path $serverOut) { Remove-Item -Recurse -Force $serverOut }
Write-Host 'Building the server part'
Invoke-Build $serverProject @()
if (-not (Test-Path (Join-Path $serverOut 'ReFenced.dll'))) { throw "The server build produced no ReFenced.dll in $serverOut" }

# --- pack: paths inside the zip, mirroring an SPT folder ---
$files = [ordered]@{}
Get-ChildItem -File -Recurse $serverOut | ForEach-Object {
    $files["SPT_Runtime/user/mods/ThePi1-ReFenced/" + $_.FullName.Substring($serverOut.Length + 1).Replace('\', '/')] = $_.FullName
}
if (-not $ServerOnly) {
    $files['BepInEx/plugins/ReFenced/ReFenced.Client.dll'] = $clientDll
}

$outDir = Join-Path $root 'ReleaseZip'
New-Item -ItemType Directory -Force $outDir | Out-Null
$suffix = if ($ServerOnly) { '-server-only' } else { '' }
$zipPath = Join-Path $outDir "ThePi1-ReFenced-$version-SPT-$sptVersion$suffix.zip"
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open($zipPath, 'Create')
try {
    # Folder entries first, so every tool shows the BepInEx and SPT_Runtime folders at the top
    $folders = $files.Keys | ForEach-Object {
        $parts = $_.Split('/')
        for ($i = 1; $i -lt $parts.Length; $i++) { ($parts[0..($i - 1)] -join '/') + '/' }
    } | Sort-Object -Unique
    foreach ($folder in $folders) { $zip.CreateEntry($folder) | Out-Null }
    foreach ($entry in $files.GetEnumerator()) {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $entry.Value, $entry.Key, 'Optimal') | Out-Null
    }
}
finally {
    $zip.Dispose()
}

Write-Host "`nCreated $zipPath"
$zip = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
try { $zip.Entries | ForEach-Object { "  $($_.FullName)" } }
finally { $zip.Dispose() }

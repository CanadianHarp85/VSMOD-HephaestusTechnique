param([switch]$SkipInstall)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $version = (Get-Content modinfo.json -Raw | ConvertFrom-Json).version
    dotnet build HephaestusTechnique.csproj -c Release "-p:Version=$version"
    if ($LASTEXITCODE) { throw 'Hephaestus Technique build failed.' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $releases = [IO.Directory]::CreateDirectory((Join-Path $PWD 'releases')).FullName
    $name = "HephaestusTechnique_m${version}_VS1.23.0-rc.1.zip"
    $package = Join-Path $releases $name
    $tempPackage = Join-Path $releases "$name.$([Guid]::NewGuid().ToString('N')).tmp"
    try {
        $zip = [IO.Compression.ZipFile]::Open($tempPackage, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in 'modinfo.json', "bin/Release/net10.0/HephaestusTechnique.$version.dll") {
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Resolve-Path $file).Path, (Split-Path $file -Leaf))
            }
            Get-ChildItem assets -File -Recurse | ForEach-Object {
                $relative = $_.FullName.Substring($PWD.Path.Length + 1).Replace('\', '/')
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $relative)
            }
        } finally { $zip.Dispose() }
        [IO.File]::Move($tempPackage, $package, $true)
    } finally {
        if (Test-Path -LiteralPath $tempPackage) { Remove-Item -LiteralPath $tempPackage }
    }
    if (!$SkipInstall) {
        $installed = Join-Path "$env:APPDATA/VintagestoryData/Mods" $name
        if (!(Test-Path -LiteralPath $installed)) { [IO.File]::Copy($package, $installed, $false) }
        if ((Get-FileHash -LiteralPath $installed).Hash -ne (Get-FileHash -LiteralPath $package).Hash) {
            throw "An existing Mods file has a different build: $installed"
        }
    }
    Write-Output $package
} finally { Pop-Location }

param(
    [switch]$SkipInstaller,
    [switch]$SkipAssetRebuild
)

$ErrorActionPreference = "Stop"
$userDotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet"
if (Test-Path (Join-Path $userDotnet "dotnet.exe")) {
    $hasSdk11Global = (& dotnet --list-sdks 2>$null) -match "^11\."
    if (-not $hasSdk11Global) {
        $env:DOTNET_ROOT = $userDotnet
        $env:PATH = "$userDotnet;$env:PATH"
    }
}
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

function Assert-LastExitCode([string]$stepName) {
    if ($LASTEXITCODE -ne 0) {
        throw "Falló el paso '$stepName' con código de salida $LASTEXITCODE."
    }
}

[xml]$props = Get-Content (Join-Path $root "Directory.Build.props")
$appVersion = $props.Project.PropertyGroup.Version.Trim()
Write-Host "=== Gestión de Scrap v$appVersion — Pipeline Oficial de Compilación y Empaquetado ==="

if (-not $SkipAssetRebuild) {
    Write-Host "=== 1. Regenerando activos HiDPI del instalador (v$appVersion) ==="
    dotnet run --project installer\AssetBuilder -- "installer\assets" "v$appVersion"
    Assert-LastExitCode "AssetBuilder"
}

Write-Host "=== 2. Restaurando dependencias (AnyCPU + win-x64) ==="
dotnet restore GestionScrap.sln
Assert-LastExitCode "dotnet restore GestionScrap.sln"
dotnet restore src\GestionScrap.Desktop\GestionScrap.Desktop.csproj -r win-x64
Assert-LastExitCode "dotnet restore Desktop win-x64"

Write-Host "=== 3. Compilando Debug y Release (0 errores, 0 advertencias) ==="
dotnet build GestionScrap.sln -c Debug --no-restore --no-incremental --disable-build-servers
Assert-LastExitCode "dotnet build Debug"
dotnet build GestionScrap.sln -c Release --no-restore --no-incremental --disable-build-servers
Assert-LastExitCode "dotnet build Release"

Write-Host "=== 4. Ejecutando pruebas automatizadas (Release) ==="
dotnet test GestionScrap.sln -c Release --no-build --disable-build-servers --verbosity normal
Assert-LastExitCode "dotnet test Release"

Write-Host "=== 5. Publicando binarios win-x64 SelfContained Single-File (Compresión Máxima Ultra) ==="
$pubRoot = Join-Path $root "publish"
if (Test-Path $pubRoot) { Remove-Item $pubRoot -Recurse -Force }
$pubMsi = Join-Path $pubRoot "win-x64-msi"
$pubPort = Join-Path $pubRoot "win-x64-portable"

$commonPublishProps = @(
    "-p:PublishSingleFile=true",
    "-p:PublishReadyToRun=false",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:SatelliteResourceLanguages=es",
    "-p:DebuggerSupport=false",
    "-p:EventSourceSupport=false",
    "-p:UseSystemResourceKeys=true",
    "-p:EnableUnsafeUTF7Encoding=false",
    "-p:EnableUnsafeBinaryFormatterSerialization=false",
    "-p:HttpActivityPropagationSupport=false",
    "-p:MetadataUpdaterSupport=false",
    "-p:MetricsSupport=false",
    "-p:StartupHookSupport=false",
    "-p:XmlResolverIsNetworkingEnabledByDefault=false",
    "-p:DebugType=none",
    "-p:DebugSymbols=false"
)

# Publicación 1 (SingleFile sin doble compresión): maximiza ratio LZX sólido dentro del MSI WiX v7.0.1
dotnet publish src\GestionScrap.Desktop\GestionScrap.Desktop.csproj -c Release -r win-x64 --self-contained true --no-restore @commonPublishProps -p:EnableCompressionInSingleFile=false -o $pubMsi
Assert-LastExitCode "dotnet publish SelfContained MSI"
if (-not (Test-Path (Join-Path $pubMsi "GestionScrap.exe"))) { throw "Falta GestionScrap.exe en $pubMsi" }

# Publicación 2 (SingleFile comprimido nativo): paquete Portable ultra compacto
dotnet publish src\GestionScrap.Desktop\GestionScrap.Desktop.csproj -c Release -r win-x64 --self-contained true --no-restore @commonPublishProps -p:EnableCompressionInSingleFile=true -o $pubPort
Assert-LastExitCode "dotnet publish SelfContained Portable"
if (-not (Test-Path (Join-Path $pubPort "GestionScrap.exe"))) { throw "Falta GestionScrap.exe en $pubPort" }

Get-ChildItem -Path $pubRoot -Recurse -File -Include *.pdb,*.xml | Remove-Item -Force -ErrorAction SilentlyContinue

$outDir = Join-Path $root "Instalador"
if (Test-Path $outDir) { Remove-Item (Join-Path $outDir "*") -Recurse -Force }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

# Empaquetar versión Portable ZIP (SmallestSize .NET 11)
$portableName = "GestionScrap_Portable_v${appVersion}_win-x64.zip"
$portablePath = Join-Path $outDir $portableName
Write-Host "=== 6. Generando paquete portable ultra compacto $portableName ==="
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path $portablePath) { Remove-Item $portablePath -Force }
$zipLevel = [System.IO.Compression.CompressionLevel]::Optimal
[System.IO.Compression.CompressionLevel]$smallestLevel = [System.IO.Compression.CompressionLevel]::Optimal
if ([Enum]::TryParse([System.IO.Compression.CompressionLevel], "SmallestSize", [ref]$smallestLevel)) {
    $zipLevel = $smallestLevel
}
$zipArchive = [System.IO.Compression.ZipFile]::Open($portablePath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zipArchive, (Join-Path $pubPort "GestionScrap.exe"), "GestionScrap.exe", $zipLevel)
}
finally {
    $zipArchive.Dispose()
}

$artifacts = New-Object System.Collections.Generic.List[string]
$artifacts.Add($portablePath)

if (-not $SkipInstaller) {
    Write-Host "=== 7. Compilando instalador WiX Toolset v7.0.1 MSI (Zero Dependencias + Compresión Ultra LZX High) ==="
    $wixProj = Join-Path $root "installer\GestionScrap.Installer\GestionScrap.Installer.wixproj"
    $wixOut = Join-Path $root "publish\wix-out"
    if (Test-Path $wixOut) { Remove-Item $wixOut -Recurse -Force }

    dotnet restore $wixProj
    Assert-LastExitCode "dotnet restore WiX"
    dotnet build $wixProj -c Release -p:AppVersion=$appVersion -p:SourcePublishDir=$pubMsi -p:AcceptEula=wix7 -o $wixOut --no-restore --disable-build-servers
    Assert-LastExitCode "dotnet build WiX MSI"

    $builtMsi = Join-Path $wixOut "GestionScrap_Setup_v${appVersion}_x64_SelfContained.msi"
    $scSetup = Join-Path $outDir "GestionScrap_Setup_v${appVersion}_x64_SelfContained.msi"
    if (-not (Test-Path $builtMsi)) { throw "No se generó $builtMsi" }
    Copy-Item $builtMsi $scSetup -Force

    $artifacts.Insert(0, $scSetup)
}

Write-Host "=== 8. Generando checksums_sha256.txt ==="
$checksumLines = foreach ($file in $artifacts) {
    $h = (Get-FileHash $file -Algorithm SHA256).Hash
    $n = Split-Path $file -Leaf
    $sz = (Get-Item $file).Length
    Write-Host "  $n ($sz bytes) -> $h"
    "$h  $n"
}
$checksumPath = Join-Path $outDir "checksums_sha256.txt"
$checksumLines | Set-Content -Path $checksumPath -Encoding UTF8
Write-Host "Checksums guardados en: $checksumPath"

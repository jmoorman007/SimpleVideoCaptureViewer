$ErrorActionPreference = "Stop"

$publishDir = Join-Path $PSScriptRoot "bin\Release\net8.0-windows10.0.17763.0\win-x64\publish"
$releaseDir = Join-Path $PSScriptRoot "release"

dotnet publish `
  -c Release `
  --self-contained true `
  -r win-x64 `
  /p:PublishSingleFile=true `
  /p:IncludeNativeLibrariesForSelfExtract=true `
  /p:PublishReadyToRun=true

New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
Copy-Item -Force -Path (Join-Path $publishDir "SimpleVideoCaptureViewer.exe") -Destination (Join-Path $releaseDir "SimpleVideoCaptureViewer.exe")

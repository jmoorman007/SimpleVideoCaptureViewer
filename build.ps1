$ErrorActionPreference = "Stop"

dotnet publish `
  -c Release `
  --self-contained true `
  -r win-x64 `
  /p:PublishSingleFile=true `
  /p:IncludeNativeLibrariesForSelfExtract=true `
  /p:PublishReadyToRun=true

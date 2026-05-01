# SimpleVideoCaptureViewer 1.0 Dependencies

## Runtime

- .NET 8 Windows x64
- Microsoft.NETCore.App.Runtime.win-x64 8.0.26
- Microsoft.WindowsDesktop.App.Runtime.win-x64 8.0.26
- Microsoft.Windows.SDK.NET.Ref 10.0.17763.57

## Frameworks and Windows APIs

- Windows Forms / WinForms
- Windows DirectShow video capture APIs
- COM interop
- Windows mutex for single-instance behavior

## Native Runtime DLLs Bundled by Self-Contained Publish

- D3DCompiler_47_cor3.dll
- PenImc_cor3.dll
- PresentationNative_cor3.dll
- vcruntime140_cor3.dll
- wpfgfx_cor3.dll

## Third-Party Dependencies

None.

## Network / Monitoring

The app does not include third-party networking, telemetry, analytics, or monitoring libraries. Some broad .NET runtime assemblies such as `System.Net.*` and `System.Diagnostics.*` may appear in dependency manifests because they are part of the self-contained Microsoft .NET runtime pack.

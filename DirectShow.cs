using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace SimpleVideoCaptureViewer;

internal sealed class CaptureDevice
{
    public CaptureDevice(string name, IMoniker moniker)
    {
        Name = name;
        Moniker = moniker;
    }

    public string Name { get; }

    private IMoniker Moniker { get; }

    public override string ToString() => Name;

    public IBaseFilter CreateFilter()
    {
        var iid = typeof(IBaseFilter).GUID;
        Moniker.BindToObject(null!, null!, ref iid, out var filter);
        return (IBaseFilter)filter;
    }
}

internal sealed class DirectShowPreview : IDisposable
{
    private IGraphBuilder? graph;
    private ICaptureGraphBuilder2? captureBuilder;
    private IBaseFilter? sourceFilter;
    private IMediaControl? mediaControl;
    private IVideoWindow? videoWindow;
    private bool disposed;

    public static IReadOnlyList<CaptureDevice> GetVideoDevices()
    {
        var devices = new List<CaptureDevice>();
        ICreateDevEnum? systemDeviceEnum = null;
        IEnumMoniker? enumMoniker = null;

        try
        {
            systemDeviceEnum = CreateComInstance<ICreateDevEnum>(DirectShowIds.SystemDeviceEnum);
            var category = DirectShowIds.VideoInputDeviceCategory;
            var hr = systemDeviceEnum.CreateClassEnumerator(ref category, out enumMoniker, 0);
            if (hr != 0 || enumMoniker is null)
            {
                return devices;
            }

            var monikers = new IMoniker[1];
            while (enumMoniker.Next(1, monikers, IntPtr.Zero) == 0)
            {
                var moniker = monikers[0];
                var name = ReadFriendlyName(moniker) ?? "Video capture device";
                devices.Add(new CaptureDevice(name, moniker));
            }
        }
        finally
        {
            if (enumMoniker is not null)
            {
                Marshal.ReleaseComObject(enumMoniker);
            }

            if (systemDeviceEnum is not null)
            {
                Marshal.ReleaseComObject(systemDeviceEnum);
            }
        }

        return devices;
    }

    public void Start(CaptureDevice device, IntPtr hostWindow, int width, int height)
    {
        Stop();

        graph = CreateComInstance<IGraphBuilder>(DirectShowIds.FilterGraph);
        captureBuilder = CreateComInstance<ICaptureGraphBuilder2>(DirectShowIds.CaptureGraphBuilder2);

        ThrowIfFailed(captureBuilder.SetFiltergraph(graph), "Could not initialize the capture graph.");

        sourceFilter = device.CreateFilter();
        ThrowIfFailed(graph.AddFilter(sourceFilter, "Video Capture Source"), "Could not open the selected capture device.");

        var renderHr = RenderStream(DirectShowIds.PinCategoryPreview);
        if (renderHr < 0)
        {
            renderHr = RenderStream(DirectShowIds.PinCategoryCapture);
        }

        ThrowIfFailed(renderHr, "Could not render video from the selected capture device.");

        if (!TryQueryInterface(graph, out videoWindow))
        {
            throw new InvalidOperationException("The selected video device started, but Windows did not provide a preview window for it.");
        }

        ThrowIfFailed(videoWindow.put_Owner(hostWindow), "Could not attach video to the app window.");
        ThrowIfFailed(videoWindow.put_WindowStyle(WindowStyles.Child | WindowStyles.ClipChildren | WindowStyles.ClipSiblings), "Could not configure the video window.");
        ThrowIfFailed(videoWindow.put_Visible(OABool.True), "Could not show the video window.");

        Resize(width, height);

        if (!TryQueryInterface(graph, out mediaControl))
        {
            throw new InvalidOperationException("Windows created the capture graph, but it did not expose playback controls.");
        }

        ThrowIfFailed(mediaControl.Run(), "Could not start video playback.");
    }

    public void Resize(int width, int height)
    {
        videoWindow?.SetWindowPosition(0, 0, Math.Max(1, width), Math.Max(1, height));
    }

    public void Repaint(IntPtr hostWindow)
    {
    }

    public void Stop()
    {
        if (mediaControl is not null)
        {
            mediaControl.Stop();
        }

        if (videoWindow is not null)
        {
            videoWindow.put_Visible(OABool.False);
            videoWindow.put_Owner(IntPtr.Zero);
        }

        Release(ref videoWindow);
        Release(ref mediaControl);
        Release(ref sourceFilter);
        Release(ref captureBuilder);
        Release(ref graph);
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        Stop();
        disposed = true;
    }

    private int RenderStream(Guid pinCategory)
    {
        if (captureBuilder is null || sourceFilter is null)
        {
            return unchecked((int)0x80004005);
        }

        var categoryPtr = Marshal.AllocCoTaskMem(16);
        var mediaTypePtr = Marshal.AllocCoTaskMem(16);

        try
        {
            Marshal.StructureToPtr(pinCategory, categoryPtr, false);
            Marshal.StructureToPtr(DirectShowIds.MediaTypeVideo, mediaTypePtr, false);
            return captureBuilder.RenderStream(categoryPtr, mediaTypePtr, sourceFilter, null, null);
        }
        finally
        {
            Marshal.FreeCoTaskMem(categoryPtr);
            Marshal.FreeCoTaskMem(mediaTypePtr);
        }
    }

    private static string? ReadFriendlyName(IMoniker moniker)
    {
        IPropertyBag? propertyBag = null;

        try
        {
            var iid = typeof(IPropertyBag).GUID;
            moniker.BindToStorage(null!, null!, ref iid, out var bag);
            propertyBag = (IPropertyBag)bag;

            return propertyBag.Read("FriendlyName", out var value, IntPtr.Zero) == 0
                ? value?.ToString()
                : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (propertyBag is not null)
            {
                Marshal.ReleaseComObject(propertyBag);
            }
        }
    }

    private static void ThrowIfFailed(int hr, string message)
    {
        if (hr >= 0)
        {
            return;
        }

        throw new InvalidOperationException($"{message}{Environment.NewLine}{Marshal.GetExceptionForHR(hr)?.Message}");
    }

    private static T CreateComInstance<T>(Guid clsid) where T : class
    {
        var iid = typeof(T).GUID;
        ThrowIfFailed(CoCreateInstance(ref clsid, IntPtr.Zero, ClsContext.InprocServer, ref iid, out var instance), $"Could not create {typeof(T).Name}.");
        return (T)Marshal.GetObjectForIUnknown(instance);
    }

    private static bool TryQueryInterface<T>(object source, out T? result) where T : class
    {
        result = null;
        var unknown = IntPtr.Zero;
        var typed = IntPtr.Zero;

        try
        {
            unknown = Marshal.GetIUnknownForObject(source);
            var iid = typeof(T).GUID;
            var hr = Marshal.QueryInterface(unknown, ref iid, out typed);
            if (hr < 0 || typed == IntPtr.Zero)
            {
                return false;
            }

            result = (T)Marshal.GetObjectForIUnknown(typed);
            return true;
        }
        finally
        {
            if (typed != IntPtr.Zero)
            {
                Marshal.Release(typed);
            }

            if (unknown != IntPtr.Zero)
            {
                Marshal.Release(unknown);
            }
        }
    }

    private static void Release<T>(ref T? comObject) where T : class
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            Marshal.ReleaseComObject(comObject);
        }

        comObject = null;
    }

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(
        ref Guid classId,
        IntPtr outer,
        int context,
        ref Guid interfaceId,
        out IntPtr instance);
}

internal static class ClsContext
{
    public const int InprocServer = 0x1;
}

internal static class DirectShowIds
{
    public static readonly Guid SystemDeviceEnum = new("62BE5D10-60EB-11D0-BD3B-00A0C911CE86");
    public static readonly Guid VideoInputDeviceCategory = new("860BB310-5D01-11D0-BD3B-00A0C911CE86");
    public static readonly Guid FilterGraph = new("E436EBB3-524F-11CE-9F53-0020AF0BA770");
    public static readonly Guid CaptureGraphBuilder2 = new("BF87B6E1-8C27-11D0-B3F0-00AA003761C5");
    public static readonly Guid PinCategoryPreview = new("FB6C4282-0353-11D1-905F-0000C0CC16BA");
    public static readonly Guid PinCategoryCapture = new("FB6C4281-0353-11D1-905F-0000C0CC16BA");
    public static readonly Guid MediaTypeVideo = new("73646976-0000-0010-8000-00AA00389B71");
}

internal static class WindowStyles
{
    public const int Child = 0x40000000;
    public const int ClipChildren = 0x02000000;
    public const int ClipSiblings = 0x04000000;
}

internal static class OABool
{
    public const int False = 0;
    public const int True = -1;
}

[ComImport]
[Guid("56A868A9-0AD4-11CE-B03A-0020AF0BA770")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IGraphBuilder
{
    [PreserveSig]
    int AddFilter([In] IBaseFilter filter, [MarshalAs(UnmanagedType.LPWStr)] string name);

    [PreserveSig]
    int RemoveFilter([In] IBaseFilter filter);

    [PreserveSig]
    int EnumFilters(out IntPtr enumFilters);

    [PreserveSig]
    int FindFilterByName([MarshalAs(UnmanagedType.LPWStr)] string name, out IBaseFilter filter);

    [PreserveSig]
    int ConnectDirect(IntPtr outputPin, IntPtr inputPin, IntPtr mediaType);

    [PreserveSig]
    int Reconnect(IntPtr pin);

    [PreserveSig]
    int Disconnect(IntPtr pin);

    [PreserveSig]
    int SetDefaultSyncSource();

    [PreserveSig]
    int Connect(IntPtr outputPin, IntPtr inputPin);

    [PreserveSig]
    int Render(IntPtr outputPin);

    [PreserveSig]
    int RenderFile([MarshalAs(UnmanagedType.LPWStr)] string fileName, [MarshalAs(UnmanagedType.LPWStr)] string playList);

    [PreserveSig]
    int AddSourceFilter([MarshalAs(UnmanagedType.LPWStr)] string fileName, [MarshalAs(UnmanagedType.LPWStr)] string filterName, out IBaseFilter filter);

    [PreserveSig]
    int SetLogFile(IntPtr file);

    [PreserveSig]
    int Abort();

    [PreserveSig]
    int ShouldOperationContinue();
}

[ComImport]
[Guid("56A86895-0AD4-11CE-B03A-0020AF0BA770")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IBaseFilter
{
}

[ComImport]
[Guid("93E5A4E0-2D50-11D2-ABFA-00A0C9C6E38D")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ICaptureGraphBuilder2
{
    [PreserveSig]
    int SetFiltergraph([In] IGraphBuilder graphBuilder);

    [PreserveSig]
    int GetFiltergraph(out IGraphBuilder graphBuilder);

    [PreserveSig]
    int SetOutputFileName(IntPtr mediaSubType, [MarshalAs(UnmanagedType.LPWStr)] string fileName, out IBaseFilter mux, out IntPtr fileSink);

    [PreserveSig]
    int FindInterface(IntPtr category, IntPtr type, [MarshalAs(UnmanagedType.IUnknown)] object source, ref Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object result);

    [PreserveSig]
    int RenderStream(IntPtr category, IntPtr type, [MarshalAs(UnmanagedType.IUnknown)] object source, IBaseFilter? intermediate, IBaseFilter? sink);

    [PreserveSig]
    int ControlStream(IntPtr category, IntPtr type, [MarshalAs(UnmanagedType.Interface)] IBaseFilter filter, long start, long stop, short startCookie, short stopCookie);

    [PreserveSig]
    int AllocCapFile([MarshalAs(UnmanagedType.LPWStr)] string fileName, long size);

    [PreserveSig]
    int CopyCaptureFile([MarshalAs(UnmanagedType.LPWStr)] string oldFileName, [MarshalAs(UnmanagedType.LPWStr)] string newFileName, int allowEscAbort, IntPtr callback);

    [PreserveSig]
    int FindPin([MarshalAs(UnmanagedType.IUnknown)] object source, int pinDirection, IntPtr category, IntPtr type, [MarshalAs(UnmanagedType.Bool)] bool unconnected, int index, out IntPtr pin);
}

[ComImport]
[Guid("56A868B1-0AD4-11CE-B03A-0020AF0BA770")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IMediaControl
{
    [PreserveSig]
    int Run();

    [PreserveSig]
    int Pause();

    [PreserveSig]
    int Stop();

    [PreserveSig]
    int GetState(int msTimeout, out int state);

    [PreserveSig]
    int RenderFile([MarshalAs(UnmanagedType.BStr)] string fileName);

    [PreserveSig]
    int AddSourceFilter([MarshalAs(UnmanagedType.BStr)] string fileName, out object filterInfo);

    [PreserveSig]
    int get_FilterCollection(out object collection);

    [PreserveSig]
    int get_RegFilterCollection(out object collection);

    [PreserveSig]
    int StopWhenReady();
}

[ComImport]
[Guid("56A868B4-0AD4-11CE-B03A-0020AF0BA770")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IVideoWindow
{
    [PreserveSig]
    int put_Caption([MarshalAs(UnmanagedType.BStr)] string caption);

    [PreserveSig]
    int get_Caption([MarshalAs(UnmanagedType.BStr)] out string caption);

    [PreserveSig]
    int put_WindowStyle(int windowStyle);

    [PreserveSig]
    int get_WindowStyle(out int windowStyle);

    [PreserveSig]
    int put_WindowStyleEx(int windowStyleEx);

    [PreserveSig]
    int get_WindowStyleEx(out int windowStyleEx);

    [PreserveSig]
    int put_AutoShow(int autoShow);

    [PreserveSig]
    int get_AutoShow(out int autoShow);

    [PreserveSig]
    int put_WindowState(int windowState);

    [PreserveSig]
    int get_WindowState(out int windowState);

    [PreserveSig]
    int put_BackgroundPalette(int backgroundPalette);

    [PreserveSig]
    int get_BackgroundPalette(out int backgroundPalette);

    [PreserveSig]
    int put_Visible(int visible);

    [PreserveSig]
    int get_Visible(out int visible);

    [PreserveSig]
    int put_Left(int left);

    [PreserveSig]
    int get_Left(out int left);

    [PreserveSig]
    int put_Width(int width);

    [PreserveSig]
    int get_Width(out int width);

    [PreserveSig]
    int put_Top(int top);

    [PreserveSig]
    int get_Top(out int top);

    [PreserveSig]
    int put_Height(int height);

    [PreserveSig]
    int get_Height(out int height);

    [PreserveSig]
    int put_Owner(IntPtr owner);

    [PreserveSig]
    int get_Owner(out IntPtr owner);

    [PreserveSig]
    int put_MessageDrain(IntPtr drain);

    [PreserveSig]
    int get_MessageDrain(out IntPtr drain);

    [PreserveSig]
    int get_BorderColor(out int color);

    [PreserveSig]
    int put_BorderColor(int color);

    [PreserveSig]
    int get_FullScreenMode(out int fullScreenMode);

    [PreserveSig]
    int put_FullScreenMode(int fullScreenMode);

    [PreserveSig]
    int SetWindowForeground(int focus);

    [PreserveSig]
    int NotifyOwnerMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    [PreserveSig]
    int SetWindowPosition(int left, int top, int width, int height);

    [PreserveSig]
    int GetWindowPosition(out int left, out int top, out int width, out int height);

    [PreserveSig]
    int GetMinIdealImageSize(out int width, out int height);

    [PreserveSig]
    int GetMaxIdealImageSize(out int width, out int height);

    [PreserveSig]
    int GetRestorePosition(out int left, out int top, out int width, out int height);

    [PreserveSig]
    int HideCursor(int hideCursor);

    [PreserveSig]
    int IsCursorHidden(out int cursorHidden);
}

[ComImport]
[Guid("29840822-5B84-11D0-BD3B-00A0C911CE86")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ICreateDevEnum
{
    [PreserveSig]
    int CreateClassEnumerator(ref Guid type, out IEnumMoniker enumMoniker, int flags);
}

[ComImport]
[Guid("55272A00-42CB-11CE-8135-00AA004BB851")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyBag
{
    [PreserveSig]
    int Read([MarshalAs(UnmanagedType.LPWStr)] string propertyName, [MarshalAs(UnmanagedType.Struct)] out object value, IntPtr errorLog);

    [PreserveSig]
    int Write([MarshalAs(UnmanagedType.LPWStr)] string propertyName, [MarshalAs(UnmanagedType.Struct)] ref object value);
}

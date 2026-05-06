using System;
using System.Threading;
using System.Windows.Forms;

namespace SimpleVideoCaptureViewer;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Global\SimpleVideoCaptureViewer.SingleInstance";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 1 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
        {
            _ = DirectShowPreview.GetVideoDevices();
            return 0;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        using var singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "SimpleVideoCaptureViewer is already open.",
                "SimpleVideoCaptureViewer",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return 0;
        }

        try
        {
            Application.Run(new MainForm());
            return 0;
        }
        finally
        {
            singleInstanceMutex.ReleaseMutex();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimpleVideoCaptureViewer;

internal sealed class MainForm : Form
{
    private readonly ComboBox deviceList = new();
    private readonly Button refreshButton = new();
    private readonly Button startButton = new();
    private readonly Button fullScreenButton = new();
    private readonly ToolStripStatusLabel statusText = new();
    private readonly FlowLayoutPanel toolbar = new();
    private readonly StatusStrip statusStrip = new();
    private readonly Panel videoPanel = new();
    private readonly DirectShowPreview preview = new();

    private IReadOnlyList<CaptureDevice> devices = Array.Empty<CaptureDevice>();
    private bool isRunning;
    private bool isFullScreen;
    private Rectangle windowedBounds;
    private FormBorderStyle windowedBorderStyle;
    private FormWindowState windowedState;

    public MainForm()
    {
        Text = "SimpleVideoCaptureViewer 1.0";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(720, 420);
        BackColor = Color.Black;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildLayout();
        Shown += OnShown;
        FormClosing += OnFormClosing;
        Resize += OnResize;
        KeyDown += OnKeyDown;
    }

    private void BuildLayout()
    {
        toolbar.Dock = DockStyle.Top;
        toolbar.AutoSize = true;
        toolbar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        toolbar.WrapContents = false;
        toolbar.Padding = new Padding(8, 8, 8, 8);
        toolbar.Margin = Padding.Empty;
        toolbar.BackColor = Color.FromArgb(32, 34, 37);
        toolbar.TabStop = false;

        deviceList.DropDownStyle = ComboBoxStyle.DropDownList;
        deviceList.Width = ScaleValue(320);
        deviceList.Margin = new Padding(0, 0, 8, 0);
        deviceList.SelectedIndexChanged += (_, _) =>
        {
            if (isRunning)
            {
                StartSelectedDevice();
            }
        };

        refreshButton.Text = "Refresh";
        refreshButton.AutoSize = true;
        refreshButton.Margin = new Padding(0, 0, 8, 0);
        refreshButton.MinimumSize = new Size(ScaleValue(82), deviceList.PreferredHeight);
        refreshButton.Click += (_, _) => RefreshDevices();

        startButton.Text = "Start";
        startButton.AutoSize = true;
        startButton.Margin = new Padding(0, 0, 8, 0);
        startButton.MinimumSize = new Size(ScaleValue(74), deviceList.PreferredHeight);
        startButton.Click += (_, _) => TogglePreview();

        fullScreenButton.Text = "Full screen";
        fullScreenButton.AutoSize = true;
        fullScreenButton.Margin = new Padding(0, 0, 0, 0);
        fullScreenButton.MinimumSize = new Size(ScaleValue(104), deviceList.PreferredHeight);
        fullScreenButton.Click += (_, _) => ToggleFullScreen();

        StyleToolbarButton(refreshButton);
        StyleToolbarButton(startButton);
        StyleToolbarButton(fullScreenButton);

        statusStrip.Dock = DockStyle.Bottom;
        statusStrip.SizingGrip = false;
        statusStrip.BackColor = Color.FromArgb(24, 25, 27);
        statusStrip.ForeColor = Color.Gainsboro;
        statusText.Spring = true;
        statusText.TextAlign = ContentAlignment.MiddleLeft;
        statusText.Text = "Ready";
        statusStrip.Items.Add(statusText);

        toolbar.Controls.Add(deviceList);
        toolbar.Controls.Add(refreshButton);
        toolbar.Controls.Add(startButton);
        toolbar.Controls.Add(fullScreenButton);

        videoPanel.Dock = DockStyle.Fill;
        videoPanel.BackColor = Color.Black;
        videoPanel.Margin = Padding.Empty;
        videoPanel.DoubleClick += (_, _) => ToggleFullScreen();
        videoPanel.Resize += (_, _) => ResizePreview();
        videoPanel.Paint += (_, _) => preview.Repaint(videoPanel.Handle);

        Controls.Add(videoPanel);
        Controls.Add(statusStrip);
        Controls.Add(toolbar);
    }

    private void OnShown(object? sender, EventArgs e)
    {
        RefreshDevices();

        if (deviceList.Items.Count > 0)
        {
            BeginInvoke(StartSelectedDevice);
        }
    }

    private void RefreshDevices()
    {
        try
        {
            devices = DirectShowPreview.GetVideoDevices();
            deviceList.Items.Clear();

            foreach (var device in devices)
            {
                deviceList.Items.Add(device);
            }

            if (deviceList.Items.Count > 0)
            {
                deviceList.SelectedIndex = 0;
                statusText.Text = $"Found {deviceList.Items.Count} video capture device(s). Starting preview...";
                startButton.Enabled = true;
                fullScreenButton.Enabled = true;
            }
            else
            {
                StopPreview();
                statusText.Text = "No video capture devices found.";
                startButton.Enabled = false;
                fullScreenButton.Enabled = false;
            }
        }
        catch (Exception ex)
        {
            StopPreview();
            statusText.Text = "Could not refresh devices.";
            MessageBox.Show(this, ex.ToString(), "SimpleVideoCaptureViewer", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void TogglePreview()
    {
        if (isRunning)
        {
            StopPreview();
        }
        else
        {
            StartSelectedDevice();
        }
    }

    private async void StartSelectedDevice()
    {
        if (deviceList.SelectedItem is not CaptureDevice device)
        {
            return;
        }

        try
        {
            await StartSelectedDeviceWithRetry(device);
        }
        catch (Exception ex)
        {
            StopPreview();
            statusText.Text = "Could not start video preview.";
            MessageBox.Show(this, ex.ToString(), "SimpleVideoCaptureViewer", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task StartSelectedDeviceWithRetry(CaptureDevice device)
    {
        const int attempts = 3;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                preview.Start(device, videoPanel.Handle, videoPanel.ClientSize.Width, videoPanel.ClientSize.Height);
                isRunning = true;
                startButton.Text = "Stop";
                statusText.Text = $"Showing {device.Name}";
                return;
            }
            catch (InvalidOperationException ex) when (attempt < attempts && ex.ToString().Contains("0x800705AA", StringComparison.OrdinalIgnoreCase))
            {
                preview.Stop();
                statusText.Text = "Waiting for the capture device...";
                await Task.Delay(750);
            }
        }
    }

    private void StopPreview()
    {
        preview.Stop();
        isRunning = false;
        startButton.Text = "Start";
    }

    private void ToggleFullScreen()
    {
        if (isFullScreen)
        {
            ExitFullScreen();
        }
        else
        {
            EnterFullScreen();
        }
    }

    private void EnterFullScreen()
    {
        if (isFullScreen)
        {
            return;
        }

        windowedBounds = Bounds;
        windowedBorderStyle = FormBorderStyle;
        windowedState = WindowState;

        SuspendLayout();
        toolbar.Visible = false;
        statusStrip.Visible = false;
        FormBorderStyle = FormBorderStyle.None;
        WindowState = FormWindowState.Normal;
        Bounds = Screen.FromControl(this).Bounds;
        TopMost = true;
        isFullScreen = true;
        ResumeLayout();

        ResizePreview();
    }

    private void ExitFullScreen()
    {
        if (!isFullScreen)
        {
            return;
        }

        SuspendLayout();
        TopMost = false;
        FormBorderStyle = windowedBorderStyle;
        WindowState = FormWindowState.Normal;
        Bounds = windowedBounds;
        WindowState = windowedState;
        toolbar.Visible = true;
        statusStrip.Visible = true;
        isFullScreen = false;
        ResumeLayout();

        ResizePreview();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F11 || (e.Alt && e.KeyCode == Keys.Enter))
        {
            ToggleFullScreen();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Escape && isFullScreen)
        {
            ExitFullScreen();
            e.Handled = true;
        }
    }

    private void OnResize(object? sender, EventArgs e) => ResizePreview();

    private void ResizePreview()
    {
        preview.Resize(videoPanel.ClientSize.Width, videoPanel.ClientSize.Height);
    }

    private int ScaleValue(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    private static void StyleToolbarButton(Button button)
    {
        button.UseVisualStyleBackColor = false;
        button.FlatStyle = FlatStyle.Standard;
        button.BackColor = Color.FromArgb(232, 236, 241);
        button.ForeColor = Color.FromArgb(20, 24, 28);
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        preview.Dispose();
    }
}

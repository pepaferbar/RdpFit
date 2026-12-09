using System.Runtime.InteropServices;
using AxMSTSCLib;
using Microsoft.Win32;
using MSTSCLib;

namespace RdpFit;

/// <summary>
/// Window with a standard caption but no side/bottom borders, always snapped to the work area of the
/// monitor it is on. The RDP session resolution follows the client area (no scaling).
/// </summary>
internal sealed class MainForm : Form
{
    private const int MinSessionSize = 200;
    private const int MaxSessionSize = 8192;
    private const int CaptionHeightReduction = 4;

    private readonly Profile _profile;
    private readonly string? _password;
    private readonly AxMsRdpClient9NotSafeForScripting _rdp;
    private readonly System.Windows.Forms.Timer _resizeTimer = new() { Interval = 300 };
    private bool _connected;
    private bool _loggedIn;
    private bool _closeRequested;
    private bool _snapping;
    private bool _inMoveLoop;
    private const int RefitCommandId = 0x1000;

    private Size _sessionSize;
    private uint _sessionScale;
    private Screen _screen;

    // Monitor used last time with the current set of monitors; otherwise the one with the cursor.
    private static Screen StartScreen() => MonitorMemory.Recall() ?? Screen.FromPoint(Cursor.Position);

    /// <summary>True when the session ended on its own and the connect dialog should be shown again.</summary>
    public bool ReturnToDialog { get; private set; }

    public MainForm(Profile profile, string? password)
    {
        _profile = profile;
        _password = password;

        Text = $"{profile} – RdpFit";
        Icon = AppIcon.Get();
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        _screen = StartScreen();
        Bounds = _screen.WorkingArea;

        _rdp = new AxMsRdpClient9NotSafeForScripting { Dock = DockStyle.Fill };
        ((System.ComponentModel.ISupportInitialize)_rdp).BeginInit();
        Controls.Add(_rdp);
        ((System.ComponentModel.ISupportInitialize)_rdp).EndInit();

        // Added after the docked RDP control so it docks first and sits between the caption and the session.
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Color.Silver });

        _rdp.OnConnected += (_, _) => _connected = true;
        _rdp.OnLoginComplete += (_, _) => { _loggedIn = true; _sessionSize = Size.Empty; ScheduleSessionResize(); };
        _rdp.OnDisconnected += OnRdpDisconnected;
        _rdp.OnRequestContainerMinimize += (_, _) => WindowState = FormWindowState.Minimized;
        _rdp.OnConfirmClose += (_, e) => e.pfAllowClose = true;
        _rdp.SizeChanged += (_, _) => ScheduleSessionResize();
        _resizeTimer.Tick += (_, _) => { _resizeTimer.Stop(); UpdateSessionSize(); };

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var sysMenu = Native.GetSystemMenu(Handle, false);
        Native.AppendMenu(sysMenu, Native.MF_SEPARATOR, UIntPtr.Zero, null);
        Native.AppendMenu(sysMenu, Native.MF_STRING, (UIntPtr)RefitCommandId, "Obnovit rozlišení");
        int none = unchecked((int)Native.DWMWA_COLOR_NONE);
        Native.DwmSetWindowAttribute(Handle, Native.DWMWA_BORDER_COLOR, ref none, sizeof(int));
        int round = Native.DWMWCP_DONOTROUND;
        Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
            Native.SWP_FRAMECHANGED | Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        SnapToWorkArea(_screen);
        Connect();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_connected)
        {
            e.Cancel = true;
            _closeRequested = true;
            try { _rdp.Disconnect(); } catch (COMException) { _connected = false; Close(); }
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        MonitorMemory.Remember(_screen);
        _resizeTimer.Dispose();
        base.OnFormClosed(e);
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Native.WM_GETICON when m.WParam == (IntPtr)Native.ICON_SMALL2:
                m.Result = Icon.Handle;
                return;
            case Native.WM_NCCALCSIZE when m.WParam != IntPtr.Zero:
            {
                // Keep only the caption: let Windows compute the client area, then push the
                // left/right/bottom edges back out so there is no visible frame there.
                var before = Marshal.PtrToStructure<Native.NCCALCSIZE_PARAMS>(m.LParam);
                base.WndProc(ref m);
                var after = Marshal.PtrToStructure<Native.NCCALCSIZE_PARAMS>(m.LParam);
                after.rgrc0.Left = before.rgrc0.Left;
                after.rgrc0.Top = Math.Max(before.rgrc0.Top,
                    after.rgrc0.Top - (int)Math.Round(CaptionHeightReduction * CurrentDpi() / 96.0));
                after.rgrc0.Right = before.rgrc0.Right;
                after.rgrc0.Bottom = before.rgrc0.Bottom;
                Marshal.StructureToPtr(after, m.LParam, false);
                return;
            }
            case Native.WM_SYSCOMMAND when ((int)m.WParam & 0xFFF0) == RefitCommandId:
                Refit();
                return;
            case Native.WM_ENTERSIZEMOVE:
                _inMoveLoop = true;
                break;
            case Native.WM_EXITSIZEMOVE:
                _inMoveLoop = false;
                base.WndProc(ref m);
                SnapToWorkArea(Screen.FromPoint(Cursor.Position));
                return;
            case Native.WM_DPICHANGED:
                base.WndProc(ref m);
                BeginInvoke(() => SnapToWorkArea(Screen.FromHandle(Handle)));
                return;
            case Native.WM_SETTINGCHANGE when m.WParam == (IntPtr)Native.SPI_SETWORKAREA:
                base.WndProc(ref m);
                BeginInvoke(() => SnapToWorkArea(Screen.FromHandle(Handle)));
                return;
        }
        base.WndProc(ref m);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        BeginInvoke(() => SnapToWorkArea(Screen.FromHandle(Handle)));

    /// <summary>
    /// Positions the window so that the visible caption top is at the top of the work area and the
    /// client area exactly covers the rest of it (left, right and bottom edges).
    /// </summary>
    private void SnapToWorkArea(Screen screen)
    {
        if (_snapping || _inMoveLoop || !IsHandleCreated || WindowState != FormWindowState.Normal)
            return;
        _snapping = true;
        _screen = screen;
        try
        {
            var wa = screen.WorkingArea;
            var target = wa;
            // Two passes: the first may move the window to a monitor with a different DPI, which changes the frame metrics.
            for (int i = 0; i < 2; i++)
            {
                Native.SetWindowPos(Handle, IntPtr.Zero, target.X, target.Y, target.Width, target.Height,
                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);

                Native.GetWindowRect(Handle, out var wr);
                var window = wr.ToRectangle();
                var visible = Native.GetExtendedFrameBounds(Handle) ?? window;
                var client = RectangleToScreen(ClientRectangle);

                int left = window.Left + (wa.Left - client.Left);
                int right = window.Right + (wa.Right - client.Right);
                int bottom = window.Bottom + (wa.Bottom - client.Bottom);
                int top = window.Top + (wa.Top - visible.Top);
                var corrected = Rectangle.FromLTRB(left, top, right, bottom);
                if (corrected == window)
                    break;
                target = corrected;
            }
        }
        finally
        {
            _snapping = false;
        }
    }

    private uint CurrentDpi()
    {
        var dpi = IsHandleCreated ? Native.GetDpiForWindow(Handle) : 96u;
        return dpi == 0 ? 96u : dpi;
    }

    private (uint desktop, uint device) ScaleFactors()
    {
        uint desktop = Math.Clamp((uint)Math.Round(CurrentDpi() * 100.0 / 96), 100u, 500u);
        uint device = desktop >= 200 ? 180u : desktop >= 150 ? 140u : 100u;
        return (desktop, device);
    }

    private Size DesiredSessionSize()
    {
        var size = _rdp.ClientSize;
        // MS-RDPEDISP: width must be even and both dimensions within 200..8192.
        int w = Math.Clamp(size.Width & ~1, MinSessionSize, MaxSessionSize);
        int h = Math.Clamp(size.Height, MinSessionSize, MaxSessionSize);
        return new Size(w, h);
    }

    private void Connect()
    {
        var (host, port) = ParseServer(_profile.Server);
        var size = DesiredSessionSize();
        var (desktopScale, deviceScale) = ScaleFactors();

        _rdp.Server = host;
        _rdp.UserName = _profile.UserName;
        _rdp.DesktopWidth = size.Width;
        _rdp.DesktopHeight = size.Height;
        _rdp.ColorDepth = 32;

        var adv = _rdp.AdvancedSettings9;
        if (port.HasValue)
            adv.RDPPort = port.Value;
        adv.RedirectClipboard = _profile.RedirectClipboard;
        adv.RedirectPrinters = _profile.RedirectPrinters;
        // 0 = play on this computer, 2 = do not play.
        adv.AudioRedirectionMode = _profile.RedirectAudio ? 0u : 2u;
        adv.AudioCaptureRedirectionMode = _profile.RedirectAudio;
        adv.EnableCredSspSupport = true;
        adv.EnableAutoReconnect = true;
        adv.SmartSizing = false;
        adv.AuthenticationLevel = 2;
        adv.ContainerHandledFullScreen = 1;
        adv.BitmapPeristence = 1;
        adv.Compress = 1;

        var ocx = _rdp.GetOcx();
        var ext = (IMsRdpExtendedSettings)ocx;
        object ds = desktopScale, dev = deviceScale;
        ext.set_Property("DesktopScaleFactor", ref ds);
        ext.set_Property("DeviceScaleFactor", ref dev);
        var nonScriptable = (IMsRdpClientNonScriptable5)ocx;
        // Lets the control show the Windows credential prompt when no (or a wrong) password is supplied.
        nonScriptable.AllowPromptingForCredentials = true;
        if (string.IsNullOrEmpty(_password))
            nonScriptable.PromptForCredsOnClient = true;
        else
            nonScriptable.ClearTextPassword = _password;

        _sessionSize = size;
        _sessionScale = desktopScale;
        UpdateTitle();
        _rdp.Connect();
    }

    /// <summary>Re-snaps to the current monitor and forces the session resolution and scale to be re-sent.</summary>
    private void Refit()
    {
        SnapToWorkArea(Screen.FromHandle(Handle));
        _sessionSize = Size.Empty;
        _resizeTimer.Stop();
        UpdateSessionSize();
    }

    private void ScheduleSessionResize()
    {
        if (!_loggedIn)
            return;
        _resizeTimer.Stop();
        _resizeTimer.Start();
    }

    private void UpdateSessionSize()
    {
        if (!_loggedIn || WindowState == FormWindowState.Minimized)
            return;
        var size = DesiredSessionSize();
        var (desktopScale, deviceScale) = ScaleFactors();
        // Moving to a monitor with a different DPI can leave the pixel size unchanged while the scale changes.
        if (size == _sessionSize && desktopScale == _sessionScale)
            return;
        double mmPerPixel = 25.4 / CurrentDpi();
        try
        {
            _rdp.UpdateSessionDisplaySettings(
                (uint)size.Width, (uint)size.Height,
                (uint)Math.Round(size.Width * mmPerPixel), (uint)Math.Round(size.Height * mmPerPixel),
                0, desktopScale, deviceScale);
            _sessionSize = size;
            _sessionScale = desktopScale;
            UpdateTitle();
        }
        catch (COMException)
        {
            // The session may not accept display updates yet (or the server does not support them); retry later.
            _resizeTimer.Start();
        }
    }

    private void UpdateTitle() => Text = $"{_profile} – {_sessionSize.Width}×{_sessionSize.Height} – RdpFit";

    private void OnRdpDisconnected(object? sender, IMsTscAxEvents_OnDisconnectedEvent e)
    {
        _connected = false;
        _loggedIn = false;
        _resizeTimer.Stop();

        if (!_closeRequested)
        {
            // 1 = local disconnect, 2 = remote disconnect by user, 3 = remote disconnect by server.
            if (e.discReason > 3)
            {
                string description;
                try { description = _rdp.GetErrorDescription((uint)e.discReason, (uint)_rdp.ExtendedDisconnectReason); }
                catch (COMException) { description = ""; }
                MessageBox.Show(this, $"Spojení bylo ukončeno (kód {e.discReason}).\n\n{description}",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            ReturnToDialog = true;
        }
        BeginInvoke(Close);
    }

    private static (string host, int? port) ParseServer(string server)
    {
        // "host:port" (IPv6 literals in [brackets] are supported as "[::1]:3389").
        int colon = server.LastIndexOf(':');
        if (colon > 0 && server.IndexOf(':') == colon || colon > 0 && server[colon - 1] == ']')
        {
            if (int.TryParse(server[(colon + 1)..], out var port))
                return (server[..colon].Trim('[', ']'), port);
        }
        return (server, null);
    }
}

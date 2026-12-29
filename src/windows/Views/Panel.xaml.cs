using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using Windows.Graphics;
using Forms = System.Windows.Forms;

namespace Perihel;
public sealed partial class Panel : Window
{
    private Settings settings = Settings.Load();
    private string? temporaryCli, temporaryAgy;
    private ResetFeed? feed;
    private readonly string? newsFixture;
    private readonly DispatcherTimer newsTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private bool resizeQueued;
    private readonly CancellationTokenSource lifetime = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Tray tray;
    private readonly string version;
    private readonly Dictionary<Service, ServiceState> states = new();
    private Service selected;
    private ServiceState ActiveState => states[selected];
    private bool First => !settings.HasCompletedSetup;
    private bool Both => settings.CodexEnabled && settings.AgyEnabled;
    private bool GuideVisible => First || manualSetup;
    private bool manualSetup, showingHistory, picking, closing;
    private string? actionError;
    private long hiddenAt;
    private readonly DispatcherTimer focusCheck = new() { Interval = TimeSpan.FromMilliseconds(120) };
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    private readonly nint hwnd;
    private (int Width, int Height, int Diameter) clippedSize;
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint window, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowStyle(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowStyle(nint hwnd, int index, int style);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(System.Drawing.Point point, uint flags);

    public Panel()
    {
        var args = Environment.GetCommandLineArgs();
        var index = Array.IndexOf(args, "--cli-path");
        if (index >= 0 && index + 1 < args.Length) temporaryCli = Path.GetFullPath(args[index + 1]);
        var agyIndex = Array.IndexOf(args, "--agy-path");
        if (agyIndex >= 0 && agyIndex + 1 < args.Length) temporaryAgy = Path.GetFullPath(args[agyIndex + 1]);
        var newsIndex = Array.IndexOf(args, "--news-fixture");
        if (newsIndex >= 0 && newsIndex + 1 < args.Length) newsFixture = Path.GetFullPath(args[newsIndex + 1]);
        InitializeComponent();
        using var metadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"version.json")));
        version = metadata.RootElement.GetProperty("version").GetString()!;
        InfoVersion.Text = $"近星点 {version}（构建 {metadata.RootElement.GetProperty("build").GetInt32()}） · 白星澈AstraWhite";
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (First)
        {
            var agy = Cli.Locate(temporaryCli ?? settings.CliPath) == null && Antigravity.Locate(temporaryAgy ?? settings.AgyPath) != null;
            settings = settings with { CodexEnabled = !agy, AgyEnabled = agy, MenuSource = agy ? Service.Antigravity : Service.Codex };
        }
        selected = settings.MenuSource;
        foreach (var service in Enum.GetValues<Service>().Where(settings.Enabled))
            states[service] = new(service, version, Changed);
        ConfigureMenu();
        foreach (var (service, tab) in new[] { (Service.Codex, CodexTab), (Service.Antigravity, AgyTab) })
        {
            var menu = new MenuFlyout();
            var pin = new MenuFlyoutItem { Text = $"在托盘显示 {service}" };
            pin.Click += (_, _) => Pin(service, null);
            menu.Items.Add(pin);
            menu.Opening += (_, _) => pin.IsEnabled = !First && settings.MenuSource != service;
            tab.ContextFlyout = menu;
        }
        ApplyTheme();
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        try { AppWindow.IsShownInSwitchers = false; }
        catch (NotImplementedException)
        {
            // Some desktops do not implement the AppWindow switcher API.
            const int toolWindow = 0x80, appWindow = 0x40000;
            SetWindowStyle(hwnd, -20, (GetWindowStyle(hwnd, -20) & ~appWindow) | toolWindow);
        }
        // OverlappedPresenter can leave WS_DLGFRAME and WS_EX_WINDOWEDGE on Windows 10.
        // Recalculate the client area after removing both native frame layers.
        const int styleIndex = -16, extendedStyleIndex = -20;
        const int captionAndSizingFrame = 0x00C40000;
        const int extendedFrameEdges = 0x00020301;
        SetWindowStyle(hwnd, styleIndex, GetWindowStyle(hwnd, styleIndex) & ~captionAndSizingFrame);
        SetWindowStyle(hwnd, extendedStyleIndex, GetWindowStyle(hwnd, extendedStyleIndex) & ~extendedFrameEdges);
        const uint frameChangedWithoutMoveSizeActivationOrZOrder = 0x0037;
        SetWindowPos(hwnd, 0, 0, 0, 0, 0, frameChangedWithoutMoveSizeActivationOrZOrder);
        tray = new Tray(() => DispatcherQueue.TryEnqueue(Toggle), () => DispatcherQueue.TryEnqueue(OpenMenu));
        tray.ImageChanged += ShowEnergyPreview;
        Root.ActualThemeChanged += (_, _) => { tray.InvalidateAppearance(); Tick(); };
        Tick();
        Activated += (_, args) => {
            if (args.WindowActivationState == WindowActivationState.Deactivated && AppWindow.IsVisible)
                focusCheck.Start();
        };
        focusCheck.Tick += (_, _) => {
            if (!AppWindow.IsVisible) { focusCheck.Stop(); return; }
            GetWindowThreadProcessId(GetForegroundWindow(), out var foreground);
            if (picking || foreground == 0 || foreground == Environment.ProcessId) return;
            SettingsMenu.Hide(); AppWindow.Hide(); hiddenAt = Environment.TickCount64; focusCheck.Stop();
        };
        AppWindow.Closing += (_, e) => { if (!closing) { e.Cancel = true; AppWindow.Hide(); } };
        Closed += (_, _) => { lifetime.Cancel(); focusCheck.Stop(); newsTimer.Stop(); feed?.Dispose(); foreach (var state in states.Values) state.Cancel(); timer.Stop(); SystemEvents.PowerModeChanged -= PowerChanged; tray.Dispose(); };
        Body.SizeChanged += (_, _) => QueueLayout();
        Toolbar.SizeChanged += (_, _) => QueueLayout();
        Root.Loaded += (_, _) => { Root.XamlRoot.Changed += (_, _) => QueueLayout(); QueueLayout(); };
        newsTimer.Tick += (_, _) => _ = RefreshNews();
        SystemEvents.PowerModeChanged += PowerChanged;
        timer.Tick += (_, _) => {
            Tick();
            foreach (var state in states.Values)
                Refresh(state.Service, state.Expired(DateTimeOffset.Now) ? 30 : 120);
        };
    }
    internal void Begin()
    {
        timer.Start();
        SyncFeed();
        if (First) Open();
        else { AppWindow.Hide(); RefreshAll(); }
    }
    private void Toggle()
    {
        if (AppWindow.IsVisible) AppWindow.Hide();
        else if (hiddenAt == 0 || Environment.TickCount64 - hiddenAt > 250) Open();
    }
    private void OpenMenu()
    {
        if (!AppWindow.IsVisible) Open();
        DispatcherQueue.TryEnqueue(() => { if (AppWindow.IsVisible) SettingsMenu.ShowAt(Gear); });
    }
    private void Open()
    {
        manualSetup = showingHistory = false;
        actionError = null;
        foreach (var card in WindowCards) card.ResetExpansion(DateTimeOffset.Now, NoticeForSelection());
        Scroller.ChangeView(null, 0, null, true);
        RenderState(); LayoutPanel(); AppWindow.Show(); Activate(); SetForegroundWindow(hwnd);
        RefreshAll(15);
    }
    private ResetNotice? NoticeForSelection() => selected == Service.Codex ? feed?.Notice(DateTimeOffset.Now) : null;
    private void SyncFeed()
    {
        if (settings.CodexEnabled && feed == null)
        {
            feed = new();
            newsTimer.Start();
            _ = RefreshNews();
        }
        else if (!settings.CodexEnabled)
        {
            newsTimer.Stop();
            feed?.Dispose();
            feed = null;
        }
    }
    private async Task RefreshNews()
    {
        if (feed is not { } current) return;
        await current.Refresh(newsFixture, lifetime.Token);
        if (!closing && AppWindow.IsVisible && feed == current) Tick();
    }
    private void QueueLayout()
    {
        if (resizeQueued || !AppWindow.IsVisible || closing) return;
        resizeQueued = true;
        DispatcherQueue.TryEnqueue(() => { resizeQueued = false; if (AppWindow.IsVisible && !closing) LayoutPanel(); });
    }
    private void LayoutPanel()
    {
        var cursor = Forms.Cursor.Position;
        var screen = AppWindow.IsVisible ? Forms.Screen.FromHandle(hwnd) : Forms.Screen.FromPoint(cursor);
        var work = screen.WorkingArea;
        var anchor = AppWindow.IsVisible ? new System.Drawing.Point(work.Left,work.Top) : cursor;
        var monitor = MonitorFromPoint(anchor, 2);
        var dpi = GetDpiForMonitor(monitor, 0, out uint monitorDpi, out _) == 0 ? monitorDpi : GetDpiForWindow(hwnd);
        var scale = dpi / 96.0;
        int width = Math.Min(work.Width, (int)Math.Ceiling(410 * scale));
        // AppWindow sizes include the native frame; XAML measures the client area in DIPs.
        int frameWidth = Math.Max(0, AppWindow.Size.Width - AppWindow.ClientSize.Width);
        int frameHeight = Math.Max(0, AppWindow.Size.Height - AppWindow.ClientSize.Height);
        double contentWidth = Math.Max(1, (width - frameWidth) / scale - Root.Padding.Left - Root.Padding.Right - Root.BorderThickness.Left - Root.BorderThickness.Right);
        var available = new Windows.Foundation.Size(contentWidth, double.PositiveInfinity);
        Toolbar.Measure(available);
        Selector.Measure(available);
        Body.Measure(available);
        double fixedHeight = Root.BorderThickness.Top + Root.BorderThickness.Bottom + Root.Padding.Top + Toolbar.DesiredSize.Height + Selector.DesiredSize.Height + Root.RowSpacing * 2 + Root.Padding.Bottom;
        double bodyLimit = Math.Max(1, Math.Min(690, (work.Height - 16 - frameHeight) / scale - fixedHeight));
        double bodyHeight = Body.DesiredSize.Height;
        bool overflow = bodyHeight > bodyLimit;
        Scroller.VerticalScrollBarVisibility = overflow ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        int height = Math.Min(work.Height, frameHeight + (int)Math.Ceiling((fixedHeight + Math.Min(bodyHeight, bodyLimit)) * scale));
        var bounds = screen.Bounds;
        bool left = work.Left > bounds.Left, top = work.Top > bounds.Top;
        int x = left ? work.Left + 8 : work.Right - width - 8;
        int y = top ? work.Top + 8 : work.Bottom - height - 8;
        var placement = new RectInt32(Math.Max(work.Left,x), Math.Max(work.Top,y), width,height);
        if (AppWindow.Size.Width != width || AppWindow.Size.Height != height || AppWindow.Position.X != placement.X || AppWindow.Position.Y != placement.Y)
            AppWindow.MoveAndResize(placement);
        ApplyWindowCorners(width, height, scale);
    }
    private void ApplyWindowCorners(int width, int height, double scale)
    {
        // Clip the HWND too: on Windows 10 a rounded XAML background alone leaves square corners.
        int diameter = (int)Math.Round(2 * Root.CornerRadius.TopLeft * scale);
        if (clippedSize == (width, height, diameter)) return;
        var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, diameter, diameter);
        if (region == 0) return;
        if (SetWindowRgn(hwnd, region, true) != 0)
            clippedSize = (width, height, diameter); // The window now owns the region.
        else
            DeleteObject(region);
    }
    private void PowerChanged(object sender, PowerModeChangedEventArgs args)
    { if (args.Mode == PowerModes.Resume) DispatcherQueue.TryEnqueue(() => RefreshAll()); }
    private void RefreshAll(int minimum = 0)
    {
        foreach (var service in states.Keys) Refresh(service, minimum);
    }
    private void Refresh(Service service, int minimum = 0)
    {
        if (closing || picking || !states.TryGetValue(service, out var state)) return;
        _ = state.Refresh(service == Service.Codex ? temporaryCli ?? settings.CliPath : temporaryAgy ?? settings.AgyPath, minimum);
    }
    private void Changed(ServiceState state)
    {
        if (closing || !states.TryGetValue(state.Service, out var current) || current != state) return;
        if (state.Service == Service.Antigravity && settings.AntigravityGroup is { } key &&
            state.Groups.FirstOrDefault(g => g.Key == key).Value?.GroupId is { } id && id != key)
            Save(settings with { AntigravityGroup = id });
        if (state == ActiveState)
        {
            if (!state.Loading)
            {
                UpdateCards();
                if (showingHistory) RenderHistory();
            }
            RenderState();
        }
        else Tick();
    }
    private void ConfigureMenu()
    {
        AddChoices(ThemeMenu, settings.Theme, (s,v) => s with { Theme = v },
            (Theme.System,"半透明 · 亚克力"), (Theme.Readable,"不透明 · 纯色"));
        AddChoices(DirectionMenu, settings.DepletionDirection, (s,v) => s with { DepletionDirection = v },
            (DepletionDirection.Counterclockwise,"逆时针熄灭"), (DepletionDirection.Clockwise,"顺时针熄灭"));
        AddChoices(DisplayMenu, settings.MenuBarDisplay, (s,v) => s with { MenuBarDisplay = v },
            (MenuBarDisplay.Remaining,"剩余百分比"), (MenuBarDisplay.Budget,"领先／落后百分比"), (MenuBarDisplay.IconOnly,"仅图标"));
        AddChoices(SegmentsMenu, settings.ProgressStyle, (s,v) => s with { ProgressStyle = v },
            (ProgressStyle.CalendarDays,"按自然时点分段"), (ProgressStyle.RollingDays,"按等分时长分段"), (ProgressStyle.Continuous,"不分段"));
    }
    private void AddChoices<T>(MenuFlyoutSubItem group, T selected, Func<Settings,T,Settings> change,
        params (T Value,string Label)[] choices) where T : struct, Enum
    {
        foreach (var (value,label) in choices)
        {
            var item = new RadioMenuFlyoutItem { Text = label, GroupName = group.Name, IsChecked = value.Equals(selected) };
            item.Click += (_, _) => {
                var old = settings;
                var next = change(old,value);
                if (!Save(next))
                {
                    foreach (var entry in group.Items.OfType<RadioMenuFlyoutItem>())
                        entry.IsChecked = entry.Tag is T v && change(old,v) == old;
                    return;
                }
                if (old.Theme != next.Theme) ApplyTheme();
                if (old.ProgressStyle != next.ProgressStyle)
                    foreach (var card in WindowCards) card.SetProgressStyle(next.ProgressStyle);
                Tick(); QueueLayout();
            };
            item.Tag = value;
            group.Items.Add(item);
        }
    }
    private void ApplyTheme()
    {
        bool acrylic = settings.Theme == Theme.System &&
            Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported();
        SystemBackdrop = acrylic ? new Microsoft.UI.Xaml.Media.DesktopAcrylicBackdrop() : null;
        Root.Style = (Style)Root.Resources[acrylic ? "AcrylicSurface" : "SolidSurface"];
    }
    private void ShowEnergyPreview(System.Drawing.Bitmap bitmap)
    {

        using var buffer = new MemoryStream();
        using var tinted = new System.Drawing.Bitmap(bitmap.Width,bitmap.Height);
        using var graphics = System.Drawing.Graphics.FromImage(tinted);
        var onAccent = ((Microsoft.UI.Xaml.Media.SolidColorBrush)Application.Current.Resources["TextOnAccentFillColorPrimaryBrush"]).Color;
        using var attributes = new System.Drawing.Imaging.ImageAttributes();
        attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix00=0, Matrix11=0, Matrix22=0, Matrix40=onAccent.R/255f, Matrix41=onAccent.G/255f, Matrix42=onAccent.B/255f });
        graphics.DrawImage(bitmap, new System.Drawing.Rectangle(0,0,bitmap.Width,bitmap.Height), 0,0,bitmap.Width,bitmap.Height,System.Drawing.GraphicsUnit.Pixel,attributes);
        tinted.Save(buffer, System.Drawing.Imaging.ImageFormat.Png);
        buffer.Position = 0;
        using var stream = buffer.AsRandomAccessStream();
        var image = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
        image.SetSource(stream);
        EnergyPreview.Source = image;
    }
    private bool Save(Settings next)
    {
        try { next.Save(); settings = next; actionError = null; return true; }
        catch (Exception) { actionError = "无法保存设置，请检查本地目录权限。"; RenderState(); return false; }
    }
    private void ExitClick(object sender, RoutedEventArgs e) { closing = true; Close(); }
}

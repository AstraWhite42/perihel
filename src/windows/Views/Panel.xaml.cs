using System;
using System.ComponentModel;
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
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage.Pickers;
using Forms = System.Windows.Forms;

namespace Perihel;
public sealed partial class Panel : Window
{
    private Settings settings = Settings.Load();
    private string? temporaryCli;
    private readonly ResetFeed feed = new();
    private readonly string? newsFixture;
    private readonly DispatcherTimer newsTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private bool resizeQueued;
    private readonly CancellationTokenSource lifetime = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Tray tray;
    private readonly string version;
    private string? path, cliVersion, error;
    private Inspection? inspection;
    private bool showingHistory;
    private WeeklyHistory? history;
    private string? historyWarning;
    private DateTimeOffset lastAttempt = DateTimeOffset.MinValue;
    private DateTimeOffset? success;
    private bool guide, loading, picking, closing;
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
        var newsIndex = Array.IndexOf(args, "--news-fixture");
        if (newsIndex >= 0 && newsIndex + 1 < args.Length) newsFixture = Path.GetFullPath(args[newsIndex + 1]);
        InitializeComponent();
        using var metadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"version.json")));
        version = metadata.RootElement.GetProperty("version").GetString()!;
        InfoVersion.Text = $"近星点 {version}（构建 {metadata.RootElement.GetProperty("build").GetInt32()}） · 白星澈AstraWhite";
        hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        guide = !settings.HasCompletedSetup;
        ConfigureMenu();
        ApplyTheme();
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        AppWindow.IsShownInSwitchers = false;
        // OverlappedPresenter can leave WS_DLGFRAME and WS_EX_WINDOWEDGE on Windows 10.
        // Recalculate the client area after removing both native frame layers.
        const int styleIndex = -16, extendedStyleIndex = -20;
        const int captionAndSizingFrame = 0x00C40000;
        const int extendedFrameEdges = 0x00020301;
        SetWindowStyle(hwnd, styleIndex, GetWindowStyle(hwnd, styleIndex) & ~captionAndSizingFrame);
        SetWindowStyle(hwnd, extendedStyleIndex, GetWindowStyle(hwnd, extendedStyleIndex) & ~extendedFrameEdges);
        const uint frameChangedWithoutMoveSizeActivationOrZOrder = 0x0037;
        SetWindowPos(hwnd, 0, 0, 0, 0, 0, frameChangedWithoutMoveSizeActivationOrZOrder);
        tray = new Tray(() => DispatcherQueue.TryEnqueue(Toggle));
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
        Closed += (_, _) => { lifetime.Cancel(); focusCheck.Stop(); newsTimer.Stop(); feed.Dispose(); timer.Stop(); SystemEvents.PowerModeChanged -= PowerChanged; tray.Dispose(); };
        Body.SizeChanged += (_, _) => QueueLayout();
        Toolbar.SizeChanged += (_, _) => QueueLayout();
        Root.Loaded += (_, _) => { Root.XamlRoot.Changed += (_, _) => QueueLayout(); QueueLayout(); };
        newsTimer.Tick += (_, _) => _ = RefreshNews();
        SystemEvents.PowerModeChanged += PowerChanged;
        timer.Tick += (_, _) => {
            Tick();
            var expired = inspection?.Snapshot.Cards(inspection.Plan).Any(c => c.Window.End <= DateTimeOffset.Now) == true;
            if ((DateTimeOffset.Now - lastAttempt).TotalSeconds >= (expired ? 30 : 120)) _ = Refresh();
        };
    }
    internal void Begin()
    {
        timer.Start(); newsTimer.Start(); _ = RefreshNews();
        if (guide) Open();
        else { AppWindow.Hide(); _ = Refresh(); }
    }
    private void Toggle()
    {
        if (AppWindow.IsVisible) AppWindow.Hide();
        else if (hiddenAt == 0 || Environment.TickCount64 - hiddenAt > 250) Open();
    }
    private void Open()
    {
        var now = DateTimeOffset.Now;
        var notice = feed.Notice(now);
        foreach (var card in Cards.Children.OfType<QuotaCard>()) card.ResetExpansion(now, notice);
        Scroller.ChangeView(null, 0, null, true);
        RenderState(); LayoutPanel(); AppWindow.Show(); Activate(); SetForegroundWindow(hwnd); _ = Refresh();
    }
    private async Task RefreshNews()
    {
        await feed.Refresh(newsFixture, lifetime.Token);
        if (!closing && AppWindow.IsVisible) Tick();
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
        int width = Math.Min(work.Width, (int)Math.Ceiling(400 * scale));
        // AppWindow sizes include the native frame; XAML measures the client area in DIPs.
        int frameWidth = Math.Max(0, AppWindow.Size.Width - AppWindow.ClientSize.Width);
        int frameHeight = Math.Max(0, AppWindow.Size.Height - AppWindow.ClientSize.Height);
        double contentWidth = Math.Max(1, (width - frameWidth) / scale - Root.Padding.Left - Root.Padding.Right - Root.BorderThickness.Left - Root.BorderThickness.Right);
        var available = new Windows.Foundation.Size(contentWidth, double.PositiveInfinity);
        Toolbar.Measure(available);
        Body.Measure(available);
        double fixedHeight = Root.BorderThickness.Top + Root.BorderThickness.Bottom + Root.Padding.Top + Toolbar.DesiredSize.Height + Root.RowSpacing + Root.Padding.Bottom;
        double bodyLimit = Math.Max(1, Math.Min(480, (work.Height - 16 - frameHeight) / scale - fixedHeight));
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
    { if (args.Mode == PowerModes.Resume) DispatcherQueue.TryEnqueue(() => _ = Refresh()); }
    private async Task Refresh()
    {
        if (loading || closing) return;
        loading = true; lastAttempt = DateTimeOffset.Now; RenderState();
        try
        {
            path = Cli.Locate(temporaryCli ?? settings.CliPath);
            cliVersion = null;
            if (path == null) throw new SetupIssue("尚未找到 Codex CLI，请安装或选择已有 CLI。");
            try { cliVersion = await Cli.Version(path,lifetime.Token); }
            catch (Win32Exception e) { throw new SetupIssue(e.Message); }
            inspection = await Cli.Read(path,version,lifetime.Token);
            success = DateTimeOffset.Now; error = null;
            history = null;
            historyWarning = null;
            if (inspection.HistoryKey is { } accountKey)
            {
                try { history = WeeklyHistory.Update(accountKey, inspection.Snapshot, success.Value, inspection.Plan); }
                catch (Exception) { historyWarning = "无法读写历史记录，原数据已保留。"; }
            }
            else historyWarning = "无法识别当前账户，已暂停记录。";
            if (showingHistory) RenderHistory();
        }
        catch (OperationCanceledException) when (closing) { }
        catch (Exception e)
        {
            error = e.Message;
            if (e is SetupIssue) { guide = true; inspection = null; success = null; }
        }
        finally
        {
            loading = false;
            if (!closing) { UpdateCards(); RenderState(); QueueLayout(); }
        }
    }
    private void UpdateCards()
    {
        if (inspection == null) { Cards.Children.Clear(); return; }
        var snapshot = inspection.Snapshot;
        var credits = snapshot.RateLimitResetCredits;
        var expiries = credits?.SortedExpiries() ?? [];
        var existing = Cards.Children.OfType<QuotaCard>().ToDictionary(card => card.Key);
        int index = 0;
        void Place(UIElement element)
        {
            int old = Cards.Children.IndexOf(element);
            if (old != index)
            {
                if (old >= 0) Cards.Children.RemoveAt(old);
                Cards.Children.Insert(index, element);
            }
            index++;
        }
        foreach (var (bucket, slot, label, window) in snapshot.Cards(inspection.Plan))
        {
            if (existing.TryGetValue((bucket, slot), out var card))
                card.UpdateWindow(label, window, expiries);
            else
                card = new QuotaCard((bucket, slot), label, window, expiries, settings.ProgressStyle);
            Place(card);
        }
        if (index == 0)
            Place(Cards.Children.OfType<TextBlock>().FirstOrDefault() ?? new TextBlock { Text = "当前账户未返回额度窗口" });
        if (credits != null)
        {
            var footer = Cards.Children.OfType<CreditsFooter>().FirstOrDefault();
            if (footer == null || !footer.Matches(credits.AvailableCount, expiries))
                footer = new CreditsFooter(credits.AvailableCount, expiries, footer?.Expanded == true);
            Place(footer);
        }
        while (Cards.Children.Count > index) Cards.Children.RemoveAt(Cards.Children.Count - 1);
    }
    private void HistoryClick(object sender, RoutedEventArgs e)
    {
        showingHistory = !showingHistory;
        if (showingHistory) RenderHistory();
        RenderState();
        Scroller.ChangeView(null, 0, null);
        QueueLayout();
    }
    private void RenderHistory()
    {
        var previous = SelectedHistory?.Sample;
        var entries = history?.VisibleEntries(DateTimeOffset.Now).ToArray() ?? [];
        HistoryEmpty.Visibility = entries.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        HistoryDetail.Visibility = HistoryHint.Visibility = entries.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        HistoryPicker.Visibility = entries.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        HistoryPicker.Items.Clear();
        if (entries.Length == 0)
        {
            HistoryMessage.Text = historyWarning ?? "暂无已结束的窗口\n窗口到期或提前重置后，可在这里回看用量。";
            return;
        }
        foreach (var item in entries)
        {
            HistoryPicker.Items.Add(new ComboBoxItem {
                Content = $"{item.Sample.Start.LocalDateTime:yyyy/MM/dd} – {item.Reset.LocalDateTime:MM/dd}    ·    已用 {item.Sample.Used:F1}%",
                Tag = item
            });
        }
        HistoryPicker.SelectedIndex = Math.Max(0, Array.FindIndex(entries, e => e.Sample == previous));
    }
    private WeeklyHistory.Entry? SelectedHistory => (HistoryPicker.SelectedItem as ComboBoxItem)?.Tag as WeeklyHistory.Entry;

    private void ResizeHistory(object sender, SizeChangedEventArgs e) => DrawHistoryMeter();
    private void DrawHistoryMeter()
    {
        if (SelectedHistory is not { } entry) return;
        HistoryFill.Width = HistoryTrack.ActualWidth * entry.Sample.Used / 100;
        HistoryMarker.X = Math.Max(0, HistoryTrack.ActualWidth - 2) * entry.Expected / 100;
    }
    private void SelectHistory(object sender, SelectionChangedEventArgs e)
    {
        if (SelectedHistory is not { } entry) return;
        var sample = entry.Sample;
        var delta = sample.Used - entry.Expected;
        var early = entry.Reset < sample.End;
        HistoryStatus.Text = early ? "提前重置" : entry.NextStart == null ? "到期 · 暂计" : "自然到期";
        HistoryUsed.Text = $"{sample.Used:F1}%";
        HistoryDelta.Text = Math.Abs(delta) < 0.05 ? "与预算持平" : $"{(delta > 0 ? "领先" : "落后")}预算 {Math.Abs(delta):F1} 个百分点";
        HistoryTheory.Text = $"理论已用 {entry.Expected:F1}%";
        HistoryRemaining.Text = $"实际剩余 {100 - sample.Used:F1}% · 理论剩余 {100 - entry.Expected:F1}%";
        HistoryStart.Text = $"{sample.Start.LocalDateTime:yyyy-MM-dd HH:mm}";
        HistoryEndTitle.Text = early ? "推算结束" : "窗口结束";
        HistoryEnd.Text = $"{entry.Reset.LocalDateTime:yyyy-MM-dd HH:mm}";
        HistoryNote.Text = early ? $"原定到期 {sample.End.LocalDateTime:MM-dd HH:mm}" :
            entry.NextStart > sample.End ? $"下期开始 {entry.NextStart.Value.LocalDateTime:MM-dd HH:mm}" : "";
        HistorySample.Text = $"最后采样 {sample.SampledAt.LocalDateTime:MM-dd HH:mm}";
        ToolTipService.SetToolTip(HistoryStart, $"{sample.Start.LocalDateTime:yyyy-MM-dd HH:mm:ss}");
        ToolTipService.SetToolTip(HistoryEnd, $"{entry.Reset.LocalDateTime:yyyy-MM-dd HH:mm:ss}");
        ToolTipService.SetToolTip(HistorySample, $"{sample.SampledAt.LocalDateTime:yyyy-MM-dd HH:mm:ss}");
        DrawHistoryMeter();
    }
    private void RenderState()
    {
        Guide.Visibility = guide ? Visibility.Visible : Visibility.Collapsed;
        if (guide || inspection == null) showingHistory = false;
        HistoryButton.Visibility = showingHistory || guide || inspection == null ? Visibility.Collapsed : Visibility.Visible;
        HistoryPanel.Visibility = showingHistory ? Visibility.Visible : Visibility.Collapsed;
        Cards.Visibility = guide || showingHistory ? Visibility.Collapsed : Visibility.Visible;
        Notice.IsOpen = error != null; Notice.Message = error ?? "";
        CliInfo.Text = cliVersion != null ? $"{cliVersion}\n{path}" : loading ? "正在检测…" : "安装命令：npm install -g @openai/codex";
        LoginButton.IsEnabled = cliVersion != null && !loading;
        StartButton.IsEnabled = inspection != null && error == null && !loading;
        RefreshButton.IsEnabled = PickMenu.IsEnabled = PickButton.IsEnabled = RetryButton.IsEnabled = !loading;
        Tick();
    }
    private void Tick()
    {
        var now = DateTimeOffset.Now;
        Status.Text = loading ? "更新中…" : success is not { } updated ? "尚未获取额度" :
            (now-updated).TotalMinutes < 1 ? "刚刚更新" : $"{(int)(now-updated).TotalMinutes} 分钟前更新";
        StatusSpinner.IsActive = loading;
        StatusSpinner.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        StatusDot.Visibility = loading ? Visibility.Collapsed : Visibility.Visible;
        string statusColor = success == null ? "TextFillColorSecondaryBrush" : "SystemFillColorSuccessBrush";
        StatusDot.Fill = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[error != null ? "SystemFillColorCautionBrush" : statusColor];
        var first = inspection?.Snapshot.Cards(inspection.Plan).FirstOrDefault().Window;
        var remaining = first?.Remaining is double r ? $"{Math.Round(r, MidpointRounding.AwayFromZero)}%" : null;
        var difference = first?.UsedPercent - first?.Theory(now);
        var budget = difference is not double d ? null : Math.Abs(d) < 0.05 ? "0.0%" : d.ToString("+0.0;-0.0") + "%";
        var warning = error != null || inspection?.Snapshot.Cards(inspection.Plan).Any(c => c.Window.End <= now) == true;
        var value = settings.MenuBarDisplay switch {
            MenuBarDisplay.IconOnly => "", MenuBarDisplay.Budget => budget, _ => remaining
        } ?? (loading ? "…" : "—");
        if (warning && settings.MenuBarDisplay != MenuBarDisplay.IconOnly) value += " !";
        TrayValue.Text = value;
        TrayValue.Visibility = value.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        string summary = $"剩余 {remaining ?? "—"} · 预算偏差 {budget ?? "—"}";
        tray.Update(first?.Remaining, error ?? $"近星点 {value}\n{summary}", settings.DepletionDirection, value);
        if (!guide && AppWindow.IsVisible)
        {
            Cards.Children.OfType<CreditsFooter>().FirstOrDefault()?.Tick(now);
            var notice = feed.Notice(now);
            foreach (var c in Cards.Children.OfType<QuotaCard>()) c.Tick(now, notice);
        }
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
                    foreach (var card in Cards.Children.OfType<QuotaCard>()) card.SetProgressStyle(next.ProgressStyle);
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
    private void SetupClick(object sender, RoutedEventArgs e) { guide = true; RenderState(); LayoutPanel(); _ = Refresh(); }
    private void StartClick(object sender, RoutedEventArgs e)
    {
        if (inspection == null || !Save(settings with { HasCompletedSetup = true })) return;
        guide = false; RenderState(); LayoutPanel();
    }
    private bool Save(Settings next)
    {
        try { next.Save(); settings = next; return true; }
        catch (Exception e) { error = e.Message; RenderState(); return false; }
    }
    private async void PickClick(object sender, RoutedEventArgs e)
    {
        picking = true;
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".exe"); picker.FileTypeFilter.Add(".cmd");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            if (await picker.PickSingleFileAsync() is { } file && Save(settings with { CliPath = file.Path }))
            { temporaryCli = null; inspection = null; success = null; await Refresh(); }
        }
        catch (Exception ex) { error = ex.Message; RenderState(); }
        finally { picking = false; }
    }
    private void CopyClick(object sender, RoutedEventArgs e)
    {
        var data = new DataPackage(); data.SetText("codex login"); Clipboard.SetContent(data);
    }
    private void LoginClick(object sender, RoutedEventArgs e)
    {
        try { if (path != null) Cli.Login(path); }
        catch (Exception ex) { error = ex.Message; RenderState(); }
    }
    private void RefreshClick(object sender, RoutedEventArgs e) => _ = Refresh();
    private void ExitClick(object sender, RoutedEventArgs e) { closing = true; Close(); }
}

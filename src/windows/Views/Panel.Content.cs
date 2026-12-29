using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Perihel;

public sealed partial class Panel
{
    private static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
    private static Style Shared(string key) => (Style)Application.Current.Resources[key];
    private static TextBlock Caption(string text) => new() { Text = text, Style = Shared("Meta"), FontSize = 12,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private static Grid Pair(FrameworkElement left, FrameworkElement right)
    {
        var grid = new Grid { ColumnSpacing = 6 };
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }
    private IEnumerable<QuotaCard> WindowCards => Cards.Children.OfType<Border>()
        .Select(b => b.Child).OfType<StackPanel>().SelectMany(p => p.Children.OfType<QuotaCard>());

    private void UpdateCards()
    {
        if (ActiveState.Data is not { } data)
        {
            Cards.Children.Clear();
            HistoryPicker.Items.Clear();
            showingHistory = false;
            return;
        }
        var agy = selected == Service.Antigravity;
        var credits = agy ? null : data.Snapshot.RateLimitResetCredits;
        var dates = credits?.SortedExpiries() ?? [];
        var old = Cards.Children.OfType<Border>().ToDictionary(b => (string)b.Tag);
        var footer = Cards.Children.OfType<CreditsFooter>().FirstOrDefault();
        int index = 0;
        void Place(UIElement item)
        {
            int position = Cards.Children.IndexOf(item);
            if (position != index)
            {
                if (position >= 0) Cards.Children.RemoveAt(position);
                Cards.Children.Insert(index, item);
            }
            index++;
        }
        foreach (var (key, group) in ActiveState.Groups)
        {
            var border = old.GetValueOrDefault(key) ?? new Border { Style = Shared("GuideCard"), Tag = key,
                Child = new StackPanel { Spacing = 8 } };
            var stack = (StackPanel)border.Child;
            var windows = stack.Children.OfType<QuotaCard>().ToDictionary(c => c.Key.Slot);
            var rebuild = !windows.Keys.SequenceEqual(group.Windows.Select(p => p.Slot)) || stack.Children.Count == 0;
            if (rebuild) stack.Children.Clear();
            else stack.Children.RemoveAt(0);
            var name = group.LimitName ?? (key == "codex" ? "Codex" : key);
            var title = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center,
                FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTipService.SetToolTip(title, group.Detail ?? key);
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            string? plan = group.PlanType ?? data.Plan ?? ActiveState.Tier;
            var label = Caption(agy ? plan ?? "Antigravity" : Snapshot.Plan(plan));
            label.MaxWidth = 142;
            ToolTipService.SetToolTip(label, label.Text);
            tools.Children.Add(label);
            if (agy ? Both || ActiveState.Groups.Skip(1).Any() : Both && key == ActiveState.Groups.First().Key)
            {
                var pinned = settings.MenuSource == selected && key == ActiveState.ActiveKey(settings.AntigravityGroup);
                var pin = new Button { Style = Shared("ToolButton"), Width = 26, Height = 26,
                    Content = new FontIcon { Glyph = pinned ? "\uE77A" : "\uE718", FontSize = 13 } };
                string hint = pinned ? "当前托盘来源" : "固定到托盘";
                AutomationProperties.SetName(pin, hint + " · " + name);
                ToolTipService.SetToolTip(pin, hint);
                var service = selected;
                pin.Click += (_, _) => Pin(service, key);
                tools.Children.Add(pin);
            }
            stack.Children.Insert(0, Pair(title, tools));
            foreach (var (window, slot) in group.Windows)
            {
                if (!windows.TryGetValue(slot, out var card))
                    card = new QuotaCard((key, slot), window, dates, settings.ProgressStyle);
                else card.UpdateWindow(window, dates);
                if (!rebuild) continue;
                if (stack.Children.Count > 1) stack.Children.Add(new Border { Style = Shared("WindowDivider") });
                stack.Children.Add(card);
            }
            if (stack.Children.Count == 1) stack.Children.Add(Caption("当前账户未返回额度窗口。"));
            Place(border);
        }
        if (index == 0) Place(Caption("当前账户未返回额度窗口。"));
        if (credits != null)
            Place(footer?.Matches(credits.AvailableCount, dates) == true ? footer :
                new CreditsFooter(credits.AvailableCount, dates, footer?.Expanded == true));
        while (Cards.Children.Count > index) Cards.Children.RemoveAt(Cards.Children.Count - 1);
    }

    private void HistoryClick(object sender, RoutedEventArgs e)
    {
        showingHistory = !showingHistory;
        if (showingHistory) RenderHistory();
        RenderState();
        Scroller.ChangeView(null, 0, null, true);
    }
    private void RenderHistory()
    {
        var previous = SelectedHistory?.Sample;
        var entries = ActiveState.History?.VisibleEntries(DateTimeOffset.Now).ToArray() ?? [];
        HistoryEmpty.Visibility = entries.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        HistoryDetail.Visibility = HistoryHint.Visibility = entries.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        HistoryPicker.Visibility = entries.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        HistoryPicker.Items.Clear();
        if (entries.Length == 0)
        {
            HistoryMessage.Text = ActiveState.HistoryWarning ?? "暂无已结束的窗口\n窗口到期或提前重置后，可在这里回看用量。";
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
        bool agy = selected == Service.Antigravity;
        var state = ActiveState;
        var guide = GuideVisible;
        Selector.Visibility = Show(First || Both);
        CodexTab.IsChecked = !agy;
        AgyTab.IsChecked = agy;
        Guide.Visibility = Show(guide);
        if (guide || state.Data == null || agy) showingHistory = false;
        HistoryButton.Visibility = Show(!agy && !showingHistory && !guide && state.Data != null);
        HistoryPanel.Visibility = Show(showingHistory);
        Cards.Visibility = Show(!guide && !showingHistory);
        Notice.Message = actionError ?? state.Error ?? "";
        Notice.IsOpen = Notice.Message.Length > 0;
        Reconnect.Content = state.SignedOut ? "重新登录" : "连接与登录";
        Reconnect.Visibility = RetryAction.Visibility = Show(!guide);
        GuideTitle.Text = agy ? "连接 Antigravity" : "连接 Codex CLI";
        GuideDescription.Text = agy ? "通过本机 agy 读取模型组额度。已登录时可直接重新检测。" : "使用本机 Codex CLI 读取 ChatGPT 订阅额度。";
        CliInfo.Text = state.Version != null ? $"{state.Version}\n{state.Path}" : state.Loading ? "正在检测…" :
            agy ? "请安装 agy 1.5.22 或更高版本。" : "安装命令：npm install -g @openai/codex";
        InstallLink.NavigateUri = new(agy ? "https://antigravity.google/docs/getting-started/?tab=cli" : "https://developers.openai.com/codex/windows/");
        LoginCommand.Text = agy && state.Path is { } path
            ? $"& '{path.Replace("'", "''")}' login"
            : agy ? "agy login" : "codex login";
        Reconnect.IsEnabled = !state.Loading;
        LoginTitle.Text = agy ? "登录 Google 账户" : "登录 ChatGPT 账户";
        LoginButton.IsEnabled = state.Version != null && !state.Loading;
        StartButton.Content = First ? "开始使用" : "返回额度";
        StartButton.IsEnabled = !First || (state.Data != null && state.Error == null && !state.Loading);
        RefreshButton.IsEnabled = RetryAction.IsEnabled = RetryButton.IsEnabled = !state.Loading;
        Tick();
        QueueLayout();
    }
    private void UpdateTabs()
    {
        foreach (var (service, tab, pin, amount) in new[] {
            (Service.Codex, CodexTab, CodexPinned, CodexAmount),
            (Service.Antigravity, AgyTab, AgyPinned, AgyAmount) })
        {
            var pinned = settings.MenuSource == service;
            pin.Visibility = Show(!First && pinned);
            amount.Visibility = Show(!First);
            if (!states.TryGetValue(service, out var state)) continue;
            var key = state.ActiveKey(settings.AntigravityGroup);
            var group = state.Groups.FirstOrDefault(g => g.Key == key).Value;
            var window = group?.Windows.FirstOrDefault().Window;
            amount.Text = state.Error != null ? "⚠" : window?.Remaining is double r ? $"{Math.Round(r, MidpointRounding.AwayFromZero)}%" :
                window?.RemainingCount is int count ? $"{count} 次" : state.Loading ? "…" : "—";
            var source = service == Service.Antigravity && group != null ? $"Antigravity · {group.LimitName ?? key}" : service.ToString();
            CreditsFooter.SetHint(tab, pinned && !First ? $"托盘正在显示 {source}" : $"查看 {source}");
        }
    }
    private void Tick()
    {
        UpdateTabs();
        var now = DateTimeOffset.Now;
        var state = ActiveState;
        Status.Text = state.Loading ? "更新中…" : state.Updated is not { } updated ? "尚未读取" :
            state.Error != null ? updated.LocalDateTime.Date == now.LocalDateTime.Date
                ? $"上次 {updated.LocalDateTime:HH:mm}" : $"上次 {updated.LocalDateTime:M/d}" :
            (now-updated).TotalMinutes < 1 ? "刚刚更新" : (now-updated).TotalHours < 1 ?
            $"{(int)(now-updated).TotalMinutes} 分钟前" : $"{updated.LocalDateTime:M/d HH:mm}";
        CreditsFooter.SetHint(Status, state.Updated is { } date ? $"{selected} · {date.LocalDateTime:G}" : selected.ToString());
        StatusSpinner.IsActive = state.Loading;
        StatusSpinner.Visibility = Show(state.Loading);
        StatusDot.Visibility = Show(!state.Loading);
        StatusDot.Fill = (Brush)Application.Current.Resources[state.Error != null ? "SystemFillColorCautionBrush" :
            state.Data == null ? "TextFillColorSecondaryBrush" : "SystemFillColorSuccessBrush"];
        var source = states[settings.MenuSource];
        var key = source.ActiveKey(settings.AntigravityGroup);
        var group = source.Groups.FirstOrDefault(p => p.Key == key).Value;
        var first = group?.Windows.FirstOrDefault().Window;
        var remaining = first?.Remaining is double r ? $"{Math.Round(r, MidpointRounding.AwayFromZero)}%" : first?.RemainingCount?.ToString();
        var diff = first?.UsedPercent - first?.Theory(now);
        var budget = diff is not double d ? null : Math.Abs(d) < 0.05 ? "0.0%" : d.ToString("+0.0;-0.0") + "%";
        var warning = source.Error != null || source.Expired(now, source.Service == Service.Antigravity ? key : null);
        var value = settings.MenuBarDisplay switch {
            MenuBarDisplay.IconOnly => "", MenuBarDisplay.Budget => budget, _ => remaining
        } ?? (source.Loading ? "…" : "—");
        if (warning && value.Length > 0) value += " !";
        TrayValue.Text = value;
        TrayValue.Visibility = Show(value.Length > 0);
        string summary = $"{source.Service} {group?.LimitName}\n剩余 {remaining ?? "—"} · 预算偏差 {budget ?? "—"}\n{source.Error ?? source.Updated?.LocalDateTime.ToString("G")}";
        CreditsFooter.SetHint(TrayValue, summary);
        tray.Update(first?.Remaining, summary, settings.DepletionDirection, value);
        if (!GuideVisible && AppWindow.IsVisible && !showingHistory)
        {
            Cards.Children.OfType<CreditsFooter>().FirstOrDefault()?.Tick(now);
            var notice = NoticeForSelection();
            foreach (var card in WindowCards) card.Tick(now, notice);
        }
    }
}

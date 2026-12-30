using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Entry = Perihel.WeeklyHistory.Entry;

namespace Perihel;

public sealed partial class Panel
{
    private const int PageSize = 4;
    private Entry[] historyEntries = [];
    private int historyIndex;
    private DateTimeOffset nextHistoryExpiry = DateTimeOffset.MaxValue;
    private Entry? SelectedHistory => historyEntries.ElementAtOrDefault(historyIndex);

    private void ClearHistory()
    {
        historyEntries = [];
        historyIndex = 0;
        HistoryRows.Children.Clear();
        nextHistoryExpiry = DateTimeOffset.MaxValue;
    }

    private void HistoryClick(object sender, RoutedEventArgs e)
    {
        showingHistory = !showingHistory;
        ClearHistory();
        if (showingHistory) RenderHistory();
        RenderState();
        Scroller.ChangeView(null, 0, null, true);
    }

    private void RenderHistory()
    {
        var previous = SelectedHistory?.Sample;
        var now = DateTimeOffset.Now;
        var history = ActiveState.History;
        nextHistoryExpiry = history?.Pending.Values.Where(s => s.End > now)
            .Select(s => s.End).DefaultIfEmpty(DateTimeOffset.MaxValue).Min() ?? DateTimeOffset.MaxValue;
        historyEntries = history?.VisibleEntries(now).ToArray() ?? [];
        var count = historyEntries.Length;
        HistoryEmpty.Visibility = Show(count == 0);
        HistoryDetail.Visibility = HistoryHint.Visibility = Show(count > 0);
        HistoryList.Visibility = Show(count > 1);
        HistoryPager.Visibility = Show(count > PageSize);
        if (count == 0)
        {
            HistoryRows.Children.Clear();
            var sample = history?.Pending.GetValueOrDefault("codex") ?? history?.Pending.Values.FirstOrDefault();
            EmptyTitle.Text = ActiveState.HistoryWarning == null ? "暂无已结束的窗口" : "历史记录不可用";
            HistoryMessage.Text = ActiveState.HistoryWarning ?? (sample == null ? "读取到本期用量后开始记录。" :
                $"本期已用 {sample.Used:F1}%，预计 {sample.End.LocalDateTime:yyyy/M/d HH:mm} 到期。") +
                "\n窗口到期或提前重置后，可在这里回看用量。";
            return;
        }
        SelectHistory(Math.Max(0, Array.FindIndex(historyEntries, e => e.Sample == previous)));
    }

    private void ChangeHistoryPage(object sender, RoutedEventArgs e)
    {
        int page = historyIndex / PageSize + (ReferenceEquals(sender, NewerPage) ? -1 : 1);
        SelectHistory(page * PageSize);
    }

    private static string HistoryTone(Entry entry)
    {
        var delta = entry.Sample.Used - entry.Expected;
        return Math.Abs(delta) < 0.05 ? "HistoryEven" : delta > 0 ? "HistoryAhead" : "HistoryBehind";
    }

    private void SelectHistory(int index)
    {
        if ((uint)index >= historyEntries.Length) return;
        historyIndex = index;
        int page = index / PageSize;
        int count = historyEntries.Length;
        HistoryCount.Text = $"{count} 期";
        HistoryPage.Text = $"{page + 1} / {(count + PageSize - 1) / PageSize}";
        NewerPage.IsEnabled = page > 0;
        OlderPage.IsEnabled = (page + 1) * PageSize < count;
        HistoryRows.Children.Clear();
        for (int i = page * PageSize; i < Math.Min(count, (page + 1) * PageSize); i++)
            HistoryRows.Children.Add(HistoryRow(i));
        ShowHistoryDetail(historyEntries[index]);
        QueueLayout();
    }

    private Button HistoryRow(int index)
    {
        var entry = historyEntries[index];
        var start = entry.Sample.Start.LocalDateTime;
        var end = entry.Reset.LocalDateTime;
        var range = start.Year == DateTime.Now.Year && end.Year == start.Year
            ? $"{start:M/d} – {end:M/d}" : $"{start:yy/M/d} – {end:yy/M/d}";
        string status = entry.NextStart == null ? "暂计" : entry.Reset < entry.Sample.End ? "提前" : "到期";
        bool active = index == historyIndex;
        var row = new Grid { ColumnSpacing = 7 };
        foreach (var width in new[] { 115, 26, 0, 53, 12 })
            row.ColumnDefinitions.Add(new() { Width = width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
        void Add(FrameworkElement item, int column)
        {
            Grid.SetColumn(item, column);
            row.Children.Add(item);
        }
        Add(new TextBlock { Text = range, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal }, 0);
        Add(Caption(status), 1);
        var meter = new Grid { Height = 13, VerticalAlignment = VerticalAlignment.Center };
        var fill = new Border { Style = Shared(HistoryTone(entry) + "Bar"), Height = 5, CornerRadius = new(3), HorizontalAlignment = HorizontalAlignment.Left };
        var mark = new TranslateTransform();
        meter.Children.Add(new Border { Style = Shared("HistoryTrackBar"), Height = 5, CornerRadius = new(3) });
        meter.Children.Add(fill);
        meter.Children.Add(new Border { Style = Shared("HistoryMarkerBar"),
            Width = 2, Height = 11, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = mark });
        meter.SizeChanged += (_, args) => {
            fill.Width = args.NewSize.Width * entry.Sample.Used / 100;
            mark.X = Math.Max(0, args.NewSize.Width - 2) * entry.Expected / 100;
        };
        Add(meter, 2);
        Add(new TextBlock { Text = $"{entry.Sample.Used:F1}%", FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, 3);
        if (active) Add(new FontIcon { Glyph = "\uE73E", FontSize = 11 }, 4);
        var button = new Button { Style = Shared(active ? "SelectedHistoryRow" : "HistoryRow"), Content = row };
        var hint = $"{entry.Sample.Name} · {start:g} – {end:g} · {status} · 已用 {entry.Sample.Used:F1}% · 理论 {entry.Expected:F1}%";
        AutomationProperties.SetName(button, active ? "已选中，" + hint : hint);
        ToolTipService.SetToolTip(button, hint);
        button.Click += (_, _) => {
            SelectHistory(index);
            ((Button)HistoryRows.Children[index % PageSize]).Focus(FocusState.Programmatic);
        };
        return button;
    }

    private void ResizeHistory(object sender, SizeChangedEventArgs e) => DrawHistoryMeter();
    private void DrawHistoryMeter()
    {
        if (SelectedHistory is not { } entry) return;
        HistoryFill.Width = HistoryTrack.ActualWidth * entry.Sample.Used / 100;
        HistoryMarker.X = Math.Max(0, HistoryTrack.ActualWidth - 2) * entry.Expected / 100;
    }
    private void ShowHistoryDetail(Entry entry)
    {
        HistoryDelta.Style = Shared(HistoryTone(entry) + "Text");
        HistoryFill.Style = Shared(HistoryTone(entry) + "Bar");
        HistoryLabel.Text = entry.Sample.Name.StartsWith("Codex · ", StringComparison.OrdinalIgnoreCase) ? "实际已用" : entry.Sample.Name + " · 实际已用";
        ToolTipService.SetToolTip(HistoryLabel, entry.Sample.Name);
        var sample = entry.Sample;
        var delta = sample.Used - entry.Expected;
        var early = entry.Reset < sample.End;
        HistoryStatus.Text = (early ? "提前重置" : "自然到期") + (entry.NextStart == null ? " · 暂计" : "");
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
        var note = early ? sample.End : entry.NextStart;
        ToolTipService.SetToolTip(HistoryNote, note?.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss"));
        DrawHistoryMeter();
    }
}

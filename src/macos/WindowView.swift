import AppKit
import SwiftUI
import Darwin

struct QuotaWindows: View {
    @ObservedObject var resetNews: ResetNewsFeed
    let showsResetNews: Bool
    let resetCredits: [ResetCredit]
    let group: Bucket
    let now: Date
    let progressStyle: ProgressStyle

    var body: some View {
        let windows = group.orderedWindows
        let notice = showsResetNews && windows.contains(where: { $0.1.isWeekly }) ? resetNews.notice(now: now) : nil
        ForEach(windows, id: \.0) { slot, window in
            if slot != windows.first?.0 { Divider() }
            WindowView(notice: window.isWeekly ? notice : nil, resetCredits: resetCredits,
                       window: window, now: now, progressStyle: progressStyle)
        }
        if let notice { ResetNewsView(notice: notice, now: now) }
    }
}

private struct WindowView: View {
    let notice: ResetNewsNotice?
    let resetCredits: [ResetCredit]
    let window: Window
    let now: Date
    let progressStyle: ProgressStyle
    private var forecast: Date? { notice?.reference(in: window, now: now) }
    @ViewState private var showBudgetDetails = false
    private var resetLabel: String {
        guard let end = window.end else { return "暂无重置时间" }
        let time = countdown(end, now).replacingOccurrences(of: " ", with: "")
        return end > now ? time + "后重置" : time
    }
    @ViewBuilder private var budget: some View {
        if let actual = window.usedPercent, let theory = window.theoretical(now) {
            let difference = actual - theory
            let description = abs(difference) < 0.05 ? "预算持平" : String(format: "%@预算 %.1f%%", difference > 0 ? "领先" : "落后", abs(difference))
            if window.supportsBudgetDetails {
                Button { showBudgetDetails.toggle() } label: {
                    HStack(spacing: 4) {
                        Text(description)
                        Image(systemName: showBudgetDetails ? "chevron.up" : "chevron.down")
                            .font(.system(size: 8, weight: .semibold))
                    }.contentShape(Rectangle())
                }.buttonStyle(.plain)
                    .help(showBudgetDetails ? "收起预算计算依据" : "查看实际与理论用量及差值")
                    .accessibilityLabel(description + (showBudgetDetails ? "，收起预算计算依据" : "，展开预算计算依据"))
            } else {
                Text(description)
            }
        }
    }
    private var header: some View {
        HStack(spacing: 8) {
            HStack(alignment: .firstTextBaseline, spacing: 8) {
                HStack(alignment: .firstTextBaseline, spacing: 1) {
                    if let remaining = window.remaining {
                        Text(String(format: "%.1f", remaining))
                        Text("%").font(.system(size: 23, weight: .semibold, design: .rounded))
                    } else {
                        Text(window.remainingText)
                    }
                }
                .font(.system(size: 34, weight: .semibold, design: .rounded))
                .fixedSize()
                .accessibilityElement(children: .ignore)
                .accessibilityLabel(window.remainingText)
                Text((windowLabel(window, compact: true) ?? "额度") + "剩余")
                    .font(.callout).foregroundStyle(.secondary)
            }
            Spacer(minLength: 0)
            VStack(alignment: .trailing, spacing: 4) {
                Text(resetLabel).font(.callout).foregroundStyle(Color.panelText)
                    .help("重置时间：\(dateText(window.end))")
                budget.font(.caption).foregroundStyle(.secondary)
            }.layoutPriority(1)
        }.monospacedDigit().lineLimit(1).minimumScaleFactor(0.85)
    }
    private var timeline: some View {
        VStack(spacing: 4) {
            HStack(spacing: 6) {
                if let start = window.start {
                    Text("开始 \(shortDate(start))").help("推算开始：\(dateText(start))")
                } else if let used = window.usedPercent {
                    Text("实际已用 \(percent(used))")
                }
                Spacer(minLength: 0)
                if let end = window.end {
                    Text("重置 \(shortDate(end))").help("重置时间：\(dateText(end))")
                } else if window.usedPercent != nil {
                    Text("重置时间确定后显示预算")
                }
            }.font(.caption).monospacedDigit().foregroundStyle(.secondary)
                .lineLimit(1).minimumScaleFactor(0.85)
            if let used = window.usedPercent {
                UsageBar(actual: used, theory: window.theoretical(now), window: window,
                         style: window.start == nil ? .continuous : progressStyle, resetCredits: resetCredits,
                         now: now, forecast: forecast)
                    .padding(.top, forecast == nil ? 0 : 6)
            }
        }
    }
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            header
            if !window.fullWithoutReset && (window.usedPercent != nil || window.end != nil) {
                timeline
            }
            if window.supportsBudgetDetails, showBudgetDetails, let actual = window.usedPercent, let theory = window.theoretical(now) {
                Divider().padding(.vertical, 4)
                Grid(horizontalSpacing: 10, verticalSpacing: 6) {
                    GridRow {
                        Text("用量").frame(maxWidth: .infinity, alignment: .leading)
                        Text("已用").frame(width: 60, alignment: .trailing)
                        Text("剩余").frame(width: 60, alignment: .trailing)
                        HStack(spacing: 3) {
                            Text("差值")
                            Image(systemName: "questionmark.circle")
                                .font(.system(size: 10))
                        }.frame(width: 60, alignment: .trailing)
                            .contentShape(Rectangle())
                            .help("差值 = 当前实际已用 − 对应行的理论已用\n正值：领先预算\n负值：落后预算\n单位：百分点")
                            .accessibilityLabel("差值，悬停查看计算说明")
                    }.font(.caption).foregroundStyle(Color.secondary)
                    usageRow("实际", window.usedPercent, window.remaining)
                    usageRow("当前理论", theory, 100 - theory, difference: actual - theory)
                    let midnightTheory = window.theoreticalAtMidnight(now)
                    usageRow("今晚24时理论", midnightTheory, midnightTheory.map { 100 - $0 }, difference: midnightTheory.map { actual - $0 }, explanation: "按系统时区计算今晚 24 时的理论用量。\n沿用当前额度窗口的匀速预算。\n若窗口在此前结束，理论已用记为 100%。")
                    if let forecast, let forecastTheory = window.theoretical(forecast) {
                        usageRow(notice?.theoryTitle ?? "预告时点理论", forecastTheory, 100 - forecastTheory, difference: actual - forecastTheory,
                                 explanation: "按预告参考时间计算当前周窗口的理论用量。\n实际已用减去该值即为差值。\n具体重置安排以公告原文为准。")
                    }
                }.font(.subheadline).monospacedDigit().foregroundStyle(Color.panelText)
            }
        }
        .onAppear { if CommandLine.arguments.contains("--budget-details") { showBudgetDetails = true } }
    }
    func usageRow(_ title: String, _ used: Double?, _ remaining: Double?, difference: Double? = nil, explanation: String? = nil) -> some View {
        GridRow {
            HStack(spacing: 3) {
                Text(title)
                if explanation != nil {
                    Image(systemName: "questionmark.circle")
                        .font(.system(size: 10)).foregroundStyle(.secondary)
                }
            }.frame(maxWidth: .infinity, alignment: .leading)
                .contentShape(Rectangle())
                .help(explanation ?? "")
            Text(percent(used)).frame(width: 60, alignment: .trailing)
            Text(percent(remaining)).frame(width: 60, alignment: .trailing)
            Text(difference.map { abs($0) < 0.05 ? "0.0%" : String(format: "%+.1f%%", $0) } ?? "—")
                .frame(width: 60, alignment: .trailing)
        }
    }
}

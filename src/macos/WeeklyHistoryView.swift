import SwiftUI

struct WeeklyHistoryView: View {
    let history: WeeklyHistory
    let now: Date
    let warning: String?
    let close: () -> Void
    @ViewState private var selection: UUID?
    @Environment(\.colorScheme) private var scheme

    private let pageSize = 4
    private var ink: Color { Color.primary.opacity(0.68) }
    private var teal: Color {
        scheme == .dark ? Color(red: 0.31, green: 0.84, blue: 0.78) : Color(red: 0.02, green: 0.47, blue: 0.44)
    }
    private var amber: Color {
        scheme == .dark ? Color(red: 1, green: 0.73, blue: 0.4) : Color(red: 0.68, green: 0.32, blue: 0.05)
    }
    private func tint(_ delta: Double) -> Color {
        abs(delta) < 0.05 ? ink : delta > 0 ? amber : teal
    }
    private func range(_ start: Date, _ end: Date) -> String {
        let calendar = Calendar.current
        func label(_ date: Date) -> String {
            let prefix = calendar.isDate(date, equalTo: now, toGranularity: .year) ? "" : String(calendar.component(.year, from: date) % 100) + "/"
            return prefix + "\(calendar.component(.month, from: date))/\(calendar.component(.day, from: date))"
        }
        return label(start) + " – " + label(end)
    }

    var body: some View {
        let entries = history.visibleEntries(at: now)
        let index = entries.firstIndex { $0.id == selection } ?? 0
        let offset = index / pageSize * pageSize
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 8) {
                Button(action: close) {
                    Image(systemName: "chevron.left").font(.system(size: 12, weight: .semibold))
                        .frame(width: 24, height: 24).background(Color.primary.opacity(0.07), in: Circle())
                }.buttonStyle(.plain).help("返回额度").accessibilityLabel("返回额度")
                Text("周额度历史").font(.system(size: 16, weight: .semibold))
                Spacer()
                Text("Codex  ·  7 天窗口").foregroundStyle(ink)
            }
            if let warning {
                Label(warning, systemImage: "exclamationmark.triangle").foregroundStyle(amber)
            } else if entries.isEmpty {
                empty
            } else {
                detail(entries[index])
                if entries.count > 1 {
                    VStack(spacing: 0) {
                        HStack(spacing: 6) {
                            Text("全部记录").font(.headline)
                            Text("\(entries.count) 期").foregroundStyle(ink)
                            Spacer()
                            if entries.count > pageSize {
                                pager("chevron.left", "较新一页", offset == 0) { selection = entries[offset - pageSize].id }
                                Text("\(offset / pageSize + 1) / \((entries.count + pageSize - 1) / pageSize)").foregroundStyle(ink)
                                pager("chevron.right", "较早一页", offset + pageSize >= entries.count) { selection = entries[offset + pageSize].id }
                            }
                        }.padding(.bottom, 5)
                        ForEach(entries.dropFirst(offset).prefix(pageSize)) { entry in
                            row(entry, selected: entry.id == entries[index].id)
                        }
                    }
                }
                Text("实际用量取最后一次采样，可能未包含离线消耗。")
                    .font(.caption).foregroundStyle(.secondary)
            }
        }.font(.callout).monospacedDigit()
    }

    private func pager(_ icon: String, _ title: String, _ disabled: Bool, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: icon).font(.system(size: 10, weight: .semibold)).frame(width: 22, height: 22).contentShape(Rectangle())
        }.buttonStyle(.plain).disabled(disabled).help(title).accessibilityLabel(title)
    }

    private var empty: some View {
        VStack(spacing: 10) {
            Image(systemName: "calendar.badge.clock").font(.system(size: 30, weight: .light)).foregroundStyle(teal)
            Text("暂无已结束的窗口").font(.headline)
            if let sample = history.pending["codex"] ?? history.pending.values.first {
                Text("本期已用 \(percent(sample.used))，预计 \(shortDate(sample.end)) 到期。")
                    .foregroundStyle(ink)
            } else {
                Text("读取到本期用量后开始记录。").foregroundStyle(ink)
            }
            Text("窗口到期或提前重置后，可在这里回看用量。").foregroundStyle(ink)
        }.frame(maxWidth: .infinity).padding(.vertical, 25)
            .background(teal.opacity(0.06), in: RoundedRectangle(cornerRadius: 14))
    }

    private func status(_ entry: WeeklyHistory.Entry) -> String {
        entry.nextStart == nil ? "暂计" : entry.reset < entry.sample.end ? "提前" : "到期"
    }

    private func detail(_ entry: WeeklyHistory.Entry) -> some View {
        let sample = entry.sample
        let color = tint(entry.delta)
        let early = entry.reset < sample.end
        return VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text(sample.name == "Codex" ? "实际已用" : sample.name + " · 实际已用")
                    .lineLimit(1).foregroundStyle(ink)
                Spacer()
                Text((early ? "提前重置" : "自然到期") + (entry.nextStart == nil ? " · 暂计" : ""))
                    .foregroundStyle(ink)
            }
            HStack(alignment: .firstTextBaseline, spacing: 2) {
                Text(String(format: "%.1f", sample.used)).font(.system(size: 34, weight: .semibold, design: .rounded))
                Text("%").font(.system(size: 20, weight: .medium, design: .rounded))
                Spacer()
                Text(abs(entry.delta) < 0.05 ? "与预算持平" : (entry.delta > 0 ? "领先预算 " : "落后预算 ") + String(format: "%.1f 个百分点", abs(entry.delta)))
                    .font(.system(size: 13, weight: .semibold)).foregroundStyle(color)
            }.padding(.top, -8)
            meter(entry, color: color, height: 8)
            HStack {
                Capsule().fill(Color.primary).frame(width: 2, height: 11)
                Text("理论已用 " + percent(entry.expected))
                Spacer()
                Text("实际剩余 " + percent(100 - sample.used))
                Text("·")
                Text("理论剩余 " + percent(100 - entry.expected))
            }.foregroundStyle(ink).lineLimit(1).minimumScaleFactor(0.9)
            Divider()
            HStack(spacing: 0) {
                time("窗口开始", sample.start)
                Spacer()
                Image(systemName: "arrow.right").foregroundStyle(.secondary)
                Spacer()
                time(early ? "推算结束" : "窗口结束", entry.reset, trailing: true)
            }
            HStack {
                if early { note("原定到期", sample.end) }
                if let next = entry.nextStart, next > sample.end { note("下期开始", next) }
                Spacer()
                note("最后采样", sample.sampledAt)
            }.font(.caption).foregroundStyle(ink)
        }.padding(14)
            .background(Color.primary.opacity(0.038), in: RoundedRectangle(cornerRadius: 14))
            .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(Color.primary.opacity(0.07)))
    }

    private func time(_ label: String, _ date: Date, trailing: Bool = false) -> some View {
        VStack(alignment: trailing ? .trailing : .leading, spacing: 4) {
            Text(label).foregroundStyle(ink).font(.caption)
            Text(String(dateText(date).prefix(16))).fontWeight(.medium).textSelection(.enabled)
        }.help(dateText(date))
    }

    private func note(_ label: String, _ date: Date) -> some View {
        let formatted = dateText(date).prefix(16)
        let sameYear = Calendar.current.isDate(date, equalTo: now, toGranularity: .year)
        return Text(label + " " + (sameYear ? formatted.dropFirst(5) : formatted))
            .lineLimit(1).minimumScaleFactor(0.85).help(dateText(date))
    }

    private func meter(_ entry: WeeklyHistory.Entry, color: Color, height: CGFloat) -> some View {
        GeometryReader { proxy in
            let width = proxy.size.width
            ZStack(alignment: .leading) {
                Capsule().fill(Color.primary.opacity(0.10)).frame(height: height)
                Capsule().fill(color).frame(width: width * entry.sample.used / 100, height: height)
                Capsule().fill(Color.primary).frame(width: 2, height: height + 6)
                    .offset(x: (width - 2) * entry.expected / 100)
            }
        }.frame(height: height + 6)
            .help("已用 " + percent(entry.sample.used) + " · 竖线为理论已用 " + percent(entry.expected))
            .accessibilityHidden(true)
    }

    private func row(_ entry: WeeklyHistory.Entry, selected: Bool) -> some View {
        Button { selection = entry.id } label: {
            HStack(spacing: 9) {
                Text(range(entry.sample.start, entry.reset)).fontWeight(selected ? .semibold : .regular)
                    .frame(width: 110, alignment: .leading).lineLimit(1).minimumScaleFactor(0.8)
                Text(status(entry)).foregroundStyle(ink).font(.caption)
                meter(entry, color: tint(entry.delta), height: 5)
                Text(percent(entry.sample.used)).fontWeight(.medium).frame(width: 51, alignment: .trailing)
                Image(systemName: "checkmark").font(.system(size: 10, weight: .bold)).opacity(selected ? 1 : 0)
            }.padding(.horizontal, 10).frame(height: 36)
                .background(Color.primary.opacity(selected ? 0.08 : 0), in: RoundedRectangle(cornerRadius: 8))
                .contentShape(Rectangle())
        }.buttonStyle(.plain).accessibilityAddTraits(selected ? .isSelected : [])
    }
}

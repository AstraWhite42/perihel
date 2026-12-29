import AppKit
import SwiftUI
import Darwin

extension Color {
    static let panelText = Color.primary.opacity(0.74)
}

private struct ContentHeightKey: PreferenceKey {
    static var defaultValue: CGFloat = 0
    static func reduce(value: inout CGFloat, nextValue: () -> CGFloat) { value = max(value, nextValue()) }
}
struct UsageInfoView: View {
    var service: Service = .codex
    let close: () -> Void
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Text("额度说明").font(.headline)
                Spacer()
                Button(action: close) { Image(systemName: "xmark").frame(width: 22, height: 22) }
                    .buttonStyle(.borderless).accessibilityLabel("关闭说明")
            }
            section("理论用量", "彩色进度条表示实际已用，竖线表示按时间匀速消耗的理论用量。它是消费节奏参考，不代表额度随时间补充。")
            section("窗口时间", "开始时间由“下次重置时间 − 窗口长度”推算。所有时间使用系统时区：\(TimeZone.current.identifier)。")
            if service == .codex {
                section("重置机会", "橙色菱形标记重置机会到期时间，紫旗标记公开预告时间。可用次数以服务端返回值为准，到期明细可能不完整。")
            } else {
                section("模型组", "同组模型共享额度。悬停组名可查看模型列表。多组时，点击图钉可将该组固定到菜单栏。满额且重置时间未确定时，暂不显示倒计时和预算。")
            }
            Divider()
            VStack(alignment: .leading, spacing: 4) {
                Text("近星点 \(AppVersion.version)（构建 \(AppVersion.build)）").font(.subheadline.weight(.medium))
                Text("作者：白星澈AstraWhite").font(.callout).foregroundStyle(.secondary)
            }
        }.padding(18).frame(width: 320, alignment: .leading)
    }
    private func section(_ title: String, _ body: String) -> some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(title).font(.subheadline.weight(.semibold))
            Text(body).font(.callout).foregroundStyle(.secondary)
                .lineSpacing(4).multilineTextAlignment(.leading)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity, alignment: .leading)
        }
    }
}
struct SetupView: View {
    @ObservedObject var store: Store
    private var service: Service { store.selected }
    private var codex: Bool { service == .codex }
    private var path: String? { CLIReader.locate(service) }
    private var installed: Bool { path != nil }
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("连接 \(service.title)").font(.title3.weight(.semibold))
            Text(codex ? "使用本机 Codex CLI 和 ChatGPT 订阅账户读取额度。" : "使用本机 agy 读取模型组额度。已在 Antigravity 登录时，可直接重新检测。")
                .font(.callout).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            VStack(alignment: .leading, spacing: 9) {
                Label("1 · 安装 \(service.title) CLI", systemImage: installed ? "checkmark.circle.fill" : "circle")
                    .font(.headline)
                if installed {
                    Text(store.current.inspection?.cliVersion ?? (codex ? "已找到 Codex CLI" : "已找到 agy，需要 1.5.22 或更高版本"))
                        .font(.caption).foregroundStyle(.secondary)
                    Text(path ?? "").font(.caption2).foregroundStyle(.secondary)
                        .lineLimit(2).textSelection(.enabled)
                } else if codex {
                    Text("已安装 Homebrew 时，可在终端执行以下命令：")
                        .font(.caption).foregroundStyle(.secondary)
                    command("brew install --cask codex")
                } else {
                    Text("请按官方说明安装 agy 1.5.22 或更高版本。").font(.caption).foregroundStyle(.secondary)
                }
                HStack {
                    Link("安装与更新说明", destination: URL(string: codex ? "https://learn.chatgpt.com/docs/codex/cli" : "https://antigravity.google/docs/getting-started/?tab=cli")!)
                    Spacer()
                    Button("选择已有 CLI…") { store.chooseCLI() }.disabled(store.loading)
                }.font(.caption)
            }.padding(12).background(Color.primary.opacity(0.04), in: RoundedRectangle(cornerRadius: 10))
            VStack(alignment: .leading, spacing: 9) {
                Label(codex ? "2 · 登录 ChatGPT 账户" : "2 · 登录 Google 账户", systemImage: store.snapshot != nil && store.error == nil ? "checkmark.circle.fill" : "circle")
                    .font(.headline)
                Text("完成浏览器授权后，返回这里重新检测。API 密钥不适用于订阅额度查询。")
                    .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                command(path.map { CLIReader.shellQuote($0) + " login" } ?? service.executable + " login")
                Button("打开终端登录…") { store.openLogin() }.disabled(!installed || store.loading)
            }.padding(12).background(Color.primary.opacity(0.04), in: RoundedRectangle(cornerRadius: 10))
            if let error = store.error {
                Label(error, systemImage: "exclamationmark.triangle")
                    .font(.caption).foregroundStyle(.orange).fixedSize(horizontal: false, vertical: true)
            }
            if store.snapshot != nil && store.error == nil {
                Label("已连接，可以查看额度了。", systemImage: "checkmark.circle.fill").font(.callout).foregroundStyle(.green)
            }
            HStack {
                Button(store.loading ? "正在检测…" : "重新检测") { store.refresh() }.disabled(store.loading)
                Spacer()
                Button(store.firstLaunch ? "开始使用" : "返回额度页") { store.finishSetup() }
                    .disabled(store.firstLaunch && (store.snapshot == nil || store.error != nil))
                    .buttonStyle(.borderedProminent)
            }
        }.frame(maxWidth: .infinity, alignment: .leading)
    }
    private func command(_ text: String) -> some View {
        HStack(alignment: .top, spacing: 6) {
            Text(text).font(.system(.caption, design: .monospaced)).textSelection(.enabled)
                .fixedSize(horizontal: false, vertical: true).frame(maxWidth: .infinity, alignment: .leading)
            Button { store.copyCommand(text) } label: { Image(systemName: "doc.on.doc") }
                .buttonStyle(.borderless).help("复制命令")
        }.padding(8).background(Color.primary.opacity(0.05), in: RoundedRectangle(cornerRadius: 6))
    }
}
typealias ViewState<Value> = SwiftUI.State<Value>
struct PanelView: View {
    private static let width: CGFloat = 400
    private static let inset: CGFloat = 16
    private static let scrollerWidth = NSScroller.scrollerWidth(for: .regular, scrollerStyle: .legacy)
    @ObservedObject var store: Store
    @ViewState private var contentHeight: CGFloat = 320
    @ViewState private var showCredits = false
    @ViewState private var showHistory = false
    @ViewState private var showInfo = false
    init(store: Store, expanded: Bool = false) {
        self.store = store
        _showCredits = ViewState(initialValue: expanded)
    }
    private var hasCreditDetails: Bool {
        store.snapshot?.rateLimitResetCredits?.details.isEmpty == false
    }
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 8) {
                Image(nsImage: EnergyMark.image(remaining: store.mainWindow(for: store.selected)?.remaining, direction: store.depletionDirection)).foregroundStyle(Color.accentColor)
                Text("近星点").font(.headline).foregroundStyle(Color.panelText).fixedSize()
                Spacer(minLength: 4)
                HStack(spacing: 4) {
                    if store.loading { ProgressView().controlSize(.mini) }
                    else { Circle().fill(store.error == nil ? Color.green : Color.orange).frame(width: 5, height: 5) }
                    Text(updateText).font(.caption2).foregroundStyle(.secondary)
                        .lineLimit(1).truncationMode(.tail)
                }.help("\(updateText)\n\(dateText(store.updatedAt))")
                if !showHistory && store.selected == .codex && !store.showSetup && store.current.inspection != nil {
                    Button { showHistory.toggle() } label: {
                        toolbarIcon("clock.arrow.circlepath")
                    }.buttonStyle(.plain).help("7 天窗口历史")
                        .accessibilityLabel("7 天窗口历史")
                }
                Button { store.refresh() } label: {
                    toolbarIcon("arrow.clockwise")
                }.buttonStyle(.plain).disabled(store.loading).help("刷新 \(store.selected.title) 额度")
                Button { showInfo.toggle() } label: {
                    toolbarIcon("info.circle")
                }.buttonStyle(.plain)
                    .accessibilityLabel("查看额度说明")
                    .popover(isPresented: $showInfo, arrowEdge: .top) {
                        UsageInfoView(service: store.selected) { showInfo = false }
                    }
                Menu {
                    if !store.firstLaunch {
                        if store.enabled.count == 1 {
                            let other: Service = store.selected == .codex ? .antigravity : .codex
                            Button("启用 \(other.title)") { store.setEnabled(other, true) }
                        } else {
                            Menu("启用的服务") {
                                ForEach(Service.allCases) { service in
                                    Toggle(service.title, isOn: Binding(get: { store.enabled.contains(service) },
                                                                       set: { store.setEnabled(service, $0) }))
                                }
                            }
                        }
                        if store.enabled.count > 1 || store.groups.count > 1 {
                            Menu("菜单栏来源") {
                                if store.enabled.contains(.codex) {
                                    sourceButton("Codex", selected: store.menuSource == .codex) { store.menuSource = .codex }
                                }
                                if store.groups.count > 1 {
                                    ForEach(store.groups, id: \.0) { key, group in
                                        sourceButton("Antigravity · " + (group.limitName ?? key),
                                                     selected: store.menuSource == .antigravity && store.activeGroup?.0 == key) {
                                            store.pinGroup(key)
                                        }
                                    }
                                } else if store.enabled.contains(.antigravity) {
                                    sourceButton("Antigravity", selected: store.menuSource == .antigravity) { store.menuSource = .antigravity }
                                }
                            }
                        }
                        Divider()
                    }
                    Picker("主题", selection: $store.theme) {
                        ForEach(AppTheme.allCases) { theme in Text(theme.title).tag(theme) }
                    }.pickerStyle(.menu)
                    Divider()
                    Picker("能量格熄灭方向", selection: $store.depletionDirection) {
                        ForEach(DepletionDirection.allCases) { direction in Text(direction.title).tag(direction) }
                    }.pickerStyle(.menu)
                    Picker("菜单栏显示", selection: $store.menuBarDisplay) {
                        ForEach(MenuBarDisplay.allCases) { mode in Text(mode.title).tag(mode) }
                    }.pickerStyle(.menu)
                    Picker("进度条分段", selection: $store.progressStyle) {
                        ForEach(ProgressStyle.allCases) { style in
                            Text(style.title).tag(style)
                        }
                    }.pickerStyle(.menu)
                    Divider()
                    Button("\(store.selected.title) 连接与登录…") { store.showSetup = true; store.refresh() }
                    Button("选择 \(store.selected.title) CLI…") { store.chooseCLI() }.disabled(store.loading)
                    Divider()
                    Button("退出 近星点") { NSApp.terminate(nil) }
                } label: { Color.clear.frame(width: 24, height: 24) }
                    .menuStyle(.borderlessButton).menuIndicator(.hidden)
                    .frame(width: 24, height: 24)
                    .overlay { toolbarIcon("gearshape").allowsHitTesting(false) }
                    .accessibilityLabel("设置").help("设置")
            }
            if store.firstLaunch || store.enabled.count > 1 {
                ServicePicker(store: store)
            }
            let service = store.selected
            ScrollView {
                content
                    .frame(width: Self.width - 2 * Self.inset)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .fixedSize(horizontal: false, vertical: true)
                    .background(GeometryReader { geometry in
                        Color.clear.preference(key: ContentHeightKey.self, value: geometry.size.height)
                    })
            }
            // Let the scroller use the trailing margin without resizing the cards.
            .padding(.trailing, -Self.scrollerWidth)
            .frame(height: min(contentHeight, 560))
            .onPreferenceChange(ContentHeightKey.self) { height in
                guard service == store.selected else { return }
                if height > 0 && abs(contentHeight - height) > 0.5 { contentHeight = height }
            }
            .id(service.rawValue + String(showHistory))
            .onChange(of: service) { _ in showHistory = false }
            .onChange(of: store.panelSession) { _ in showHistory = false }

        }.padding(Self.inset).frame(width: Self.width)
        .onChange(of: hasCreditDetails) { available in
            if !available { showCredits = false }
        }
        .background {
            if store.theme == .readable {
                Color(nsColor: .windowBackgroundColor).ignoresSafeArea()
            }
        }
    }
    private func sourceButton(_ title: String, selected: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            if selected { Label(title, systemImage: "checkmark") } else { Text(title) }
        }
    }
    private func toolbarIcon(_ name: String) -> some View {
        Image(systemName: name)
            .font(.system(size: 13, weight: .regular))
            .symbolRenderingMode(.monochrome)
            .foregroundStyle(Color.primary.opacity(0.65))
            .frame(width: 24, height: 24)
            .contentShape(Rectangle())
    }
    private var updateText: String {
        if store.loading { return "正在刷新…" }
        guard let date = store.updatedAt else { return "尚未获取额度" }
        let minutes = max(0, Int(store.now.timeIntervalSince(date) / 60))
        let relative = minutes == 0 ? "刚刚更新" : "\(minutes) 分钟前更新"
        return store.error == nil ? relative : "上次成功：\(shortDate(date))"
    }
    private func groupCard(_ key: String, _ group: Bucket, snapshot: Snapshot) -> some View {
        let codex = store.selected == .codex
        let name = group.limitName ?? (key == "codex" ? "Codex" : key)
        let rawPlan = group.planType ?? store.current.planType
        let tier = codex ? planName(rawPlan) : rawPlan
        let canPin = codex ? store.enabled.count > 1 && key == snapshot.buckets.first?.0
                           : store.enabled.count > 1 || store.groups.count > 1
        let pinned = store.menuSource == store.selected && (codex || store.activeGroup?.0 == key)
        return VStack(alignment: .leading, spacing: 9) {
            HStack(spacing: 6) {
                Text(name).font(.headline).foregroundStyle(Color.panelText).help(group.detail ?? name)
                if let tier {
                    Text("· " + tier).font(.callout).foregroundStyle(.secondary)
                }
                Spacer(minLength: 4)
                Text(TimeZone.current.identifier).font(.caption2).foregroundStyle(.secondary)
                    .lineLimit(1).truncationMode(.middle)
                if canPin {
                    Button {
                        if codex { store.menuSource = .codex } else { store.pinGroup(key) }
                    } label: {
                        Image(systemName: pinned ? "pin.fill" : "pin")
                            .foregroundStyle(pinned ? Color.accentColor : Color.secondary)
                            .frame(width: 22, height: 20).contentShape(Rectangle())
                    }.buttonStyle(.plain)
                        .help(pinned ? "菜单栏正在显示 " + name : "在菜单栏显示 " + name)
                        .accessibilityLabel(pinned ? "已固定 " + name : "将 " + name + " 固定到菜单栏")
                }
            }
            QuotaWindows(resetNews: store.resetNews, showsResetNews: codex && key == "codex",
                         resetCredits: snapshot.rateLimitResetCredits?.details ?? [],
                         group: group, now: store.now, progressStyle: store.progressStyle)
        }.padding(.horizontal, 14).padding(.vertical, 12)
            .background(Color.primary.opacity(0.04), in: RoundedRectangle(cornerRadius: 12))
    }
    private func refreshNotice(_ failure: QuotaError) -> some View {
        HStack(alignment: .top, spacing: 9) {
            Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.orange)
            VStack(alignment: .leading, spacing: 8) {
                Text(failure.message).font(.callout).foregroundStyle(Color.panelText)
                    .fixedSize(horizontal: false, vertical: true).textSelection(.enabled)
                HStack(spacing: 8) {
                    if store.snapshot != nil {
                        Text("正在显示上次的额度").font(.caption).foregroundStyle(.secondary)
                    }
                    Spacer(minLength: 0)
                    if failure.issue == .loginRequired {
                        Button("重新登录…") { store.openLogin() }
                            .help("打开终端登录 \(store.selected.title)")
                    } else if failure.issue != nil || store.snapshot == nil {
                        Button("连接与登录…") { store.showSetup = true }
                    }
                    Button(store.loading ? "正在重试…" : "重试") { store.refresh() }
                }.controlSize(.small).disabled(store.loading)
            }
        }.padding(12).background(Color.orange.opacity(0.08), in: RoundedRectangle(cornerRadius: 12))
    }
    @ViewBuilder private var content: some View {
        VStack(alignment: .leading, spacing: 12) {
            if !store.showSetup, let failure = store.current.failure {
                refreshNotice(failure)
            }
            if store.showSetup {
                SetupView(store: store)
            } else if showHistory && store.selected == .codex && store.current.inspection != nil {
                WeeklyHistoryView(history: store.history, now: store.now, warning: store.historyWarning) { showHistory = false }
                    .id(store.current.inspection?.historyKey)
            } else if let snapshot = store.snapshot {
                let groups = store.selected == .antigravity ? store.groups : snapshot.buckets
                ForEach(groups, id: \.0) { key, group in
                    groupCard(key, group, snapshot: snapshot)
                }
                .id(store.panelSession)
                if groups.isEmpty { Text("当前账户未返回额度窗口。").foregroundStyle(.secondary) }
                if let resets = snapshot.rateLimitResetCredits {
                    creditsFooter(resets)
                }
            } else if store.error == nil {
                Text("正在读取 \(store.selected.title) 额度…").foregroundStyle(.secondary).padding(.vertical, 24)
            }
        }.frame(maxWidth: .infinity, alignment: .leading)
    }

    private func creditsFooter(_ resets: Resets) -> some View {
        let credits = resets.details
        let count = HStack {
            Text("可用重置").font(.subheadline.weight(.medium))
            Text(resets.availableCount.map { "\($0) 次" } ?? "暂无数据").font(.subheadline.weight(.semibold))
        }.foregroundStyle(Color.panelText)
        return VStack(alignment: .leading, spacing: 8) {
            if credits.isEmpty {
                count.frame(maxWidth: .infinity, alignment: .leading)
            } else {
                Button { showCredits.toggle() } label: {
                    HStack {
                        count
                        Spacer()
                        if let nearest = credits.compactMap(\.expiresAt).min() {
                            let expiry = Date(timeIntervalSince1970: nearest)
                            Text("最近到期 \(creditExpirySummary(expiry, now: store.now))")
                                .font(.caption).foregroundStyle(.secondary)
                                .monospacedDigit().lineLimit(1).minimumScaleFactor(0.85)
                                .help("到期时间：\(dateText(expiry))\n\(creditTimeRemaining(expiry, now: store.now))")
                        }
                        Image(systemName: showCredits ? "chevron.up" : "chevron.down")
                            .foregroundStyle(.secondary).frame(width: 20, height: 20)
                    }.frame(maxWidth: .infinity).contentShape(Rectangle())
                }.buttonStyle(.plain)
                    .help(showCredits ? "收起到期明细" : "展开到期明细")
                    .accessibilityLabel(showCredits ? "收起重置机会明细" : "展开重置机会明细")
                if showCredits {
                    Divider()
                    let sorted = credits.sorted { ($0.expiresAt ?? .infinity) < ($1.expiresAt ?? .infinity) }
                    ForEach(Array(sorted.enumerated()), id: \.offset) { index, credit in
                        HStack {
                            Text("重置机会 \(index + 1)").foregroundStyle(.secondary)
                            Spacer()
                            let expiry = credit.expiresAt.map(Date.init(timeIntervalSince1970:))
                            Text(expiry.map { creditExpirySummary($0, now: store.now) } ?? "未提供到期时间")
                                .foregroundStyle(Color.panelText)
                                .lineLimit(1).minimumScaleFactor(0.85)
                                .help("到期时间：\(dateText(expiry))\n\(creditTimeRemaining(expiry, now: store.now))")
                        }.font(.caption).monospacedDigit()
                    }
                }
            }
        }.padding(.horizontal, 2)
    }
}

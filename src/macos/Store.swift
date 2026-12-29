import AppKit
import SwiftUI

enum Service: String, CaseIterable, Identifiable {
    case codex, antigravity
    var id: String { rawValue }
    var title: String { self == .codex ? "Codex" : "Antigravity" }
    var executable: String { self == .codex ? "codex" : "agy" }
    var pathKey: String { self == .codex ? "cliPath" : "agyPath" }
    func inspect() throws -> Inspection {
        switch self {
        case .codex: return try CLIReader.inspect()
        case .antigravity: return try AntigravityReader.inspect()
        }
    }
}

struct ServiceState {
    var inspection: Inspection?
    var updatedAt: Date?
    var failure: QuotaError?
    var error: String? { failure?.message }
    var request: UUID?
    var lastAttempt = Date.distantPast
    var tier: String?
    var tierRequest: UUID?
    var nextTierCheck = Date.distantPast
    var planType: String? { inspection?.planType ?? tier }

    mutating func clearTier() {
        tier = nil
        tierRequest = nil
        nextTierCheck = .distantPast
    }

    var loading: Bool { request != nil }
    var snapshot: Snapshot? { inspection?.snapshot }
}

final class Store: ObservableObject {
    @Published private(set) var enabled: Set<Service>
    @Published private(set) var selected: Service {
        didSet { if selected != oldValue { manualSetup = false } }
    }
    @Published private var manualSetup = false
    @Published private(set) var firstLaunch: Bool
    @Published private(set) var states: [Service: ServiceState] = [:]
    @Published var menuSource: Service {
        didSet { settings.set(menuSource.rawValue, forKey: "menuSource"); onChange?() }
    }
    @Published var antigravityGroup: String {
        didSet { settings.set(antigravityGroup, forKey: "antigravityGroup"); onChange?() }
    }
    @Published var now = Date()
    @Published var panelSession = UUID()
    var current: ServiceState { states[selected] ?? ServiceState() }
    var snapshot: Snapshot? { current.snapshot }
    var updatedAt: Date? { current.updatedAt }
    var loading: Bool { current.loading }
    var error: String? { current.error }
    var showSetup: Bool {
        get { firstLaunch || manualSetup }
        set { manualSetup = newValue }
    }
    var groups: [(String, Bucket)] {
        let items = states[.antigravity]?.snapshot?.buckets ?? []
        return items.sorted { left, right in
            func isGemini(_ group: (String, Bucket)) -> Bool {
                group.1.groupID == "gemini" || group.0.lowercased().hasPrefix("gemini")
            }
            return isGemini(left) && !isGemini(right)
        }
    }
    var activeGroup: (String, Bucket)? {
        let items = groups
        return items.first { $0.1.groupID == antigravityGroup || $0.0 == antigravityGroup } ?? items.first
    }
    func pinGroup(_ key: String) {
        guard let group = groups.first(where: { $0.0 == key }) else { return }
        antigravityGroup = group.1.groupID ?? key
        menuSource = .antigravity
    }
    func menuHasExpiredWindow(at date: Date) -> Bool {
        if menuSource == .antigravity { return activeGroup?.1.hasExpiredWindow(at: date) ?? false }
        return states[menuSource]?.snapshot?.hasExpiredWindow(at: date) ?? false
    }
    func mainWindow(for service: Service) -> Window? {
        service == .antigravity ? activeGroup?.1.orderedWindows.first?.1 : states[service]?.snapshot?.mainWindow
    }
    @Published var menuBarDisplay: MenuBarDisplay {
        didSet {
            settings.set(menuBarDisplay.rawValue, forKey: "menuBarDisplay")
            onChange?()
        }
    }
    @Published var depletionDirection: DepletionDirection {
        didSet { settings.set(depletionDirection.rawValue, forKey: "depletionDirection"); onChange?() }
    }
    @Published var progressStyle: ProgressStyle {
        didSet { settings.set(progressStyle.rawValue, forKey: "progressStyle") }
    }
    @Published var theme: AppTheme {
        didSet { settings.set(theme.rawValue, forKey: "theme") }
    }
    var onChange: (() -> Void)?
    @Published private(set) var history = WeeklyHistory()
    @Published private(set) var historyWarning: String?
    private func updateHistory(_ inspection: Inspection, at date: Date) {
        guard let key = inspection.historyKey else {
            history = WeeklyHistory()
            historyWarning = "无法识别当前账户，已暂停记录。"
            return
        }
        do {
            var next = WeeklyHistory()
            if let data = settings.data(forKey: key) {
                next = try JSONDecoder().decode(WeeklyHistory.self, from: data)
            }
            next.observe(inspection.snapshot, at: date)
            settings.set(try JSONEncoder().encode(next), forKey: key)
            history = next
            historyWarning = nil
        } catch {
            history = WeeklyHistory()
            historyWarning = "无法读写历史记录，原数据已保留。"
        }
    }
    private let settings: UserDefaults
    private var timer: Timer?
    @Published private(set) var resetNews: ResetNewsFeed
    private let automaticRefresh: Bool
    init(automaticRefresh: Bool = true, settings: UserDefaults = .standard) {
        self.settings = settings
        self.automaticRefresh = automaticRefresh
        let fresh = !settings.bool(forKey: "hasCompletedSetup")
        firstLaunch = fresh
        var services = Set((settings.stringArray(forKey: "services") ?? []).compactMap(Service.init(rawValue:)))
        if services.isEmpty {
            services = fresh && CLIReader.locate() == nil && CLIReader.locate(.antigravity) != nil ? [.antigravity] : [.codex]
        }
        let source = Service(rawValue: settings.string(forKey: "menuSource") ?? "") ?? .codex
        let initial = services.contains(source) ? source : (services.contains(.codex) ? Service.codex : .antigravity)
        enabled = services
        selected = initial
        menuSource = initial
        antigravityGroup = settings.string(forKey: "antigravityGroup") ?? ""
        resetNews = ResetNewsFeed(automaticRefresh: automaticRefresh && services.contains(.codex))
        menuBarDisplay = MenuBarDisplay.load(from: settings)
        depletionDirection = settings.string(forKey: "depletionDirection").flatMap(DepletionDirection.init(rawValue:)) ?? .counterclockwise
        progressStyle = settings.string(forKey: "progressStyle").flatMap(ProgressStyle.init(rawValue:)) ?? .calendarDays
        theme = settings.string(forKey: "theme").flatMap(AppTheme.init(rawValue:)) ?? .system
        guard automaticRefresh else { return }
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
            guard let self else { return }
            self.now = Date()
            for service in self.enabled {
                let state = self.states[service] ?? ServiceState()
                let expired = state.snapshot?.hasExpiredWindow(at: self.now) ?? false
                if self.now.timeIntervalSince(state.lastAttempt) >= (expired ? 30 : 120) { self.refresh(service) }
            }
            self.onChange?()
        }
    }
    deinit { timer?.invalidate() }

    func select(_ service: Service) {
        guard selected != service else { return }
        if firstLaunch {
            setServices([service])
        } else {
            guard enabled.contains(service) else { return }
            selected = service
        }
        if automaticRefresh { refresh(service, minimumInterval: 15) }
    }
    func setEnabled(_ service: Service, _ value: Bool) {
        guard !firstLaunch, enabled.contains(service) != value else { return }
        if value {
            setServices(enabled.union([service]))
            select(service)
        } else if enabled.count > 1 {
            setServices(enabled.subtracting([service]))
        }
    }
    private func setServices(_ services: Set<Service>) {
        let changeFeed = enabled.contains(.codex) != services.contains(.codex)
        enabled = services
        states = states.filter { services.contains($0.key) }
        if !services.contains(menuSource) { menuSource = services.contains(.codex) ? .codex : .antigravity }
        if !services.contains(selected) { selected = menuSource }
        if !services.contains(.codex) { history = WeeklyHistory() }
        if changeFeed { resetNews = ResetNewsFeed(automaticRefresh: automaticRefresh && services.contains(.codex)) }
        if !firstLaunch { settings.set(services.map(\.rawValue), forKey: "services") }
        onChange?()
    }

    func refreshAll(minimumInterval: TimeInterval = 0) {
        for service in enabled { refresh(service, minimumInterval: minimumInterval) }
    }
    func refresh() { refresh(selected) }
    private func refresh(_ service: Service, minimumInterval: TimeInterval = 0) {
        var state = states[service] ?? ServiceState()
        guard !state.loading, Date().timeIntervalSince(state.lastAttempt) >= minimumInterval else { return }
        let request = UUID()
        state.request = request
        state.lastAttempt = Date()
        states[service] = state
        onChange?()
        DispatchQueue.global(qos: .utility).async { [weak self] in
            let result = Result { try service.inspect() }
            DispatchQueue.main.async { [weak self] in
                guard let self, self.states[service]?.request == request else { return }
                self.receive(result, for: service)
            }
        }
    }
    func receive(_ result: Result<Inspection, Error>, for service: Service) {
        guard enabled.contains(service) else { return }
        var state = states[service] ?? ServiceState()
        state.request = nil
        switch result {
        case .success(let inspection):
            if service == .antigravity {
                let previous = state.snapshot?.buckets.map { $0.0 }
                if previous != inspection.snapshot.buckets.map({ $0.0 }) || state.inspection?.cliVersion != inspection.cliVersion {
                    state.clearTier()
                }
            }
            state.inspection = inspection
            let receivedAt = Date()
            state.updatedAt = receivedAt
            state.failure = nil
            if service == .codex { updateHistory(inspection, at: receivedAt) }
        case .failure(let error):
            state.failure = error as? QuotaError ?? QuotaError(message: error.localizedDescription)
            // A signed-out account's quota must not be shown for the next login.
            if state.failure?.issue == .loginRequired {
                if service == .codex { history = WeeklyHistory() }
                state.clearTier()
                state.inspection = nil
                state.updatedAt = nil
            }
        }
        states[service] = state
        if service == .antigravity, let id = state.snapshot?.rateLimitsByLimitId?[antigravityGroup]?.groupID {
            antigravityGroup = id
        }
        onChange?()
        if automaticRefresh && service == .antigravity && state.error == nil { refreshTierIfNeeded() }
    }

    private func refreshTierIfNeeded() {
        guard var state = states[.antigravity], state.inspection != nil,
              state.tierRequest == nil, Date() >= state.nextTierCheck,
              let path = CLIReader.locate(.antigravity) else { return }
        let id = UUID()
        state.tierRequest = id
        states[.antigravity] = state
        DispatchQueue.global(qos: .utility).async { [weak self] in
            let tier = AntigravityPlan.read(path: path)
            DispatchQueue.main.async { [weak self] in
                guard let self, var current = self.states[.antigravity], current.tierRequest == id else { return }
                current.tierRequest = nil
                current.tier = tier
                current.nextTierCheck = Date().addingTimeInterval(tier == nil ? 600 : 1800)
                self.states[.antigravity] = current
            }
        }
    }
    func endPanelSession() {
        manualSetup = false
        panelSession = UUID()
    }
    func finishSetup() {
        if firstLaunch {
            guard snapshot != nil, error == nil else { return }
            settings.set(true, forKey: "hasCompletedSetup")
            settings.set(enabled.map(\.rawValue), forKey: "services")
            firstLaunch = false
        }
        showSetup = false
    }
    func copyCommand(_ command: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(command, forType: .string)
    }
    private func reportActionFailure(_ failure: QuotaError, for service: Service) {
        guard enabled.contains(service) else { return }
        states[service, default: ServiceState()].failure = failure
        onChange?()
    }
    func openLogin() {
        let service = selected
        if service == .antigravity { states[.antigravity]?.clearTier() }
        guard let path = CLIReader.locate(service) else {
            reportActionFailure(QuotaError(message: "请先安装或选择 CLI。", issue: .missingCLI), for: service)
            return
        }
        do {
            let directory = FileManager.default.temporaryDirectory.appendingPathComponent(AppVersion.bundleIdentifier, isDirectory: true)
            try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
            let file = directory.appendingPathComponent("\(service.title)-login.command")
            let searchPath = CLIReader.environment(for: path)["PATH"] ?? "/usr/bin:/bin"
            let script = "#!/bin/zsh\nexport PATH=\(CLIReader.shellQuote(searchPath))\n\(CLIReader.shellQuote(path)) login\nprint '\n完成后返回近星点，刷新额度。'\n"
            try script.write(to: file, atomically: true, encoding: .utf8)
            try FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: file.path)
            let configuration = NSWorkspace.OpenConfiguration()
            NSWorkspace.shared.open([file], withApplicationAt: URL(fileURLWithPath: "/System/Applications/Utilities/Terminal.app"), configuration: configuration) { _, failure in
                if let failure {
                    DispatchQueue.main.async {
                        self.reportActionFailure(QuotaError(message: failure.localizedDescription), for: service)
                    }
                }
            }
        } catch { reportActionFailure(QuotaError(message: error.localizedDescription), for: service) }
    }
    func chooseCLI() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = false; panel.allowsMultipleSelection = false
        panel.message = "选择 \(selected.title) CLI 可执行文件"
        NSApp.activate(ignoringOtherApps: true)
        if panel.runModal() == .OK, let url = panel.url {
            guard FileManager.default.isExecutableFile(atPath: url.path) else {
                reportActionFailure(QuotaError(message: "所选文件不可执行。", issue: .incompatibleCLI), for: selected)
                return
            }
            let service = selected
            settings.set(url.path, forKey: service.pathKey)
            states[service] = ServiceState()
            refresh()
        }
    }
}

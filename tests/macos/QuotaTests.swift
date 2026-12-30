import AppKit

@main
struct QuotaTests {
    static func main() throws {
        let now = parseISODate("2026-01-01T00:00:00Z")!
        try testWeeklyHistory(Date(timeIntervalSince1970: floor(Date().timeIntervalSince1970) - 604800))
        func read(_ groups: String) throws -> Snapshot {
            let json = #"{"status":"SUCCESS","command":{"name":"usage","data":{"groups":\#(groups)}}}"#
            return try AntigravityReader.snapshot(from: Data(json.utf8), now: now)
        }

        let quotas = try read("""
        [
          {"name":"Claude and GPT models","buckets":[
            {"window":"weekly","remaining_fraction":1,"reset_time":"1970-01-01T00:00:00Z"}
          ]},
          {"name":"Gemini Models","buckets":[
            {"window":"5h","remaining_fraction":0,"reset_time":"2026-01-01T01:00:00.000Z"},
            {"window":"weekly","remaining_fraction":0.75,"reset_time":"2026-01-04T12:00:00Z"},
            {"name":"Extra","remaining_count":8}
          ]}
        ]
        """)
        let group = quotas.rateLimitsByLimitId!["Gemini Models"]!
        let weekly = group.orderedWindows[0].1
        let short = group.orderedWindows[1].1
        precondition(weekly.isWeekly && weekly.remaining == 75 && weekly.theoretical(now) == 50)
        precondition(short.windowDurationMins == 300 && short.remaining == 0 && !short.supportsBudgetDetails)
        precondition(short.theoretical(now) == 80)
        precondition(group.orderedWindows[2].1.remainingText == "8 次")
        precondition(quotas.rateLimitResetCredits == nil && !quotas.hasExpiredWindow(at: now))
        precondition(quotas.hasExpiredWindow(at: now.addingTimeInterval(3600)))
        let expiry = now.addingTimeInterval(3600)
        let credits = [ResetCredit(expiresAt: expiry.timeIntervalSince1970)]
        let available = Resets(availableCount: 1, credits: credits)
        let consumed = Resets(availableCount: 0, credits: credits)
        precondition(weekly.resetExpiryDates(available.details) == [expiry])
        precondition(consumed.details.isEmpty && weekly.resetExpiryDates(consumed.details).isEmpty)
        precondition(Resets(availableCount: 0, credits: []).details.isEmpty)
        precondition(Resets(availableCount: 1, credits: nil).details.isEmpty)
        precondition(Resets(availableCount: nil, credits: credits).details.count == 1)
        let unused = try read("""
        [{"name":"Gemini","buckets":[
          {"window":"weekly","remaining_fraction":1,"reset_time":"2026-01-08T00:00:00Z"},
          {"window":"5h","remaining_fraction":1,"reset_time":"2026-01-01T02:00:00Z"}
        ]}]
        """)
        precondition(unused.mainWindow?.remaining == 100 && unused.mainWindow?.end == nil)
        precondition(unused.mainWindow?.theoretical(now) == nil && unused.buckets[0].1.secondary?.end != nil)
        for invalid in ["[]", "null", #"[{"name":"Gemini","buckets":[{}]}]"#,
                        #"[{"name":"Gemini","buckets":[{"remaining_fraction":1.1}]}]"#] {
            do { _ = try read(invalid); preconditionFailure("Invalid report accepted") } catch is QuotaError {}
        }
        let starter = AntigravityPlan.label("Antigravity Starter Quota")
        precondition(starter == "Starter" && AntigravityPlan.label(" Pro ") == "Pro")
        precondition(AntigravityPlan.label("  ") == nil && AntigravityPlan.label("a\nb") == nil)
        precondition(windowTitle("Gemini", weekly, plan: starter, service: .antigravity) == "Gemini · Starter · 7 天窗口")
        precondition(windowTitle("Gemini", weekly, plan: "pro", service: .antigravity) == "Gemini · pro · 7 天窗口")
        precondition(windowTitle("Gemini", weekly, plan: nil, service: .antigravity) == "Gemini · 7 天窗口")
        precondition(windowTitle("Codex", weekly, plan: "pro", service: .codex) == "Codex · Pro 200 · 7 天窗口")
        precondition(CLIReader.requiresLogin("HTTP 401 Unauthorized"))
        precondition(CLIReader.requiresLogin("Please sign in again"))
        precondition(!CLIReader.requiresLogin("Timeout contacting login server on port 4012"))
        try checkStatusLine()

        let suite = "org.sourcepowered.perihel.tests." + UUID().uuidString
        let settings = UserDefaults(suiteName: suite)!
        defer { settings.removePersistentDomain(forName: suite) }
        let agy = Inspection(snapshot: quotas, cliVersion: "agy 1.5.32", planType: nil)
        let fresh = Store(automaticRefresh: false, settings: settings)
        fresh.select(.antigravity)
        precondition(fresh.firstLaunch && fresh.showSetup && fresh.enabled == [.antigravity])
        fresh.receive(.failure(QuotaError(message: "missing", issue: .missingCLI)), for: .antigravity)
        fresh.finishSetup()
        precondition(fresh.firstLaunch && fresh.showSetup)
        fresh.receive(.success(agy), for: .antigravity)
        precondition(fresh.showSetup && fresh.error == nil)
        fresh.finishSetup()
        let restored = Store(automaticRefresh: false, settings: settings)
        precondition(restored.menuSource == .antigravity && restored.selected == .antigravity && !restored.showSetup)
        if #available(macOS 14.0, *) {
            _ = NSApplication.shared
            let delegate = AppDelegate(store: restored)
            for theme in AppTheme.allCases {
                restored.theme = theme
                precondition(delegate.makePopover().hasFullSizeContent, "The background must reach the popover arrow in both themes")
            }
        }

        settings.removePersistentDomain(forName: suite)
        settings.set(true, forKey: "hasCompletedSetup")
        settings.set("budget", forKey: "menuBarDisplay")
        let store = Store(automaticRefresh: false, settings: settings)
        precondition(store.enabled == [.codex] && store.menuBarDisplay == .budget && !store.showSetup)
        let codex = try JSONDecoder().decode(Snapshot.self, from: Data("""
        {"rateLimits":{"primary":{"usedPercent":30,"windowDurationMins":300},
                       "secondary":{"usedPercent":40,"windowDurationMins":10080}},
         "rateLimitResetCredits":{"availableCount":2}}
        """.utf8))
        let codexInspection = Inspection(snapshot: codex, cliVersion: "codex-cli", planType: "plus")
        store.receive(.success(codexInspection), for: .codex)
        store.setEnabled(.antigravity, true)
        store.receive(.success(agy), for: .antigravity)
        precondition(store.selected == .antigravity && store.menuSource == .codex)
        precondition(store.mainWindow(for: .antigravity)?.remaining == 75)
        let pools = try read("""
        [
          {"name":"Claude and GPT models","description":"Models within this group: Claude Opus 5.5, Claude Sonnet 5.5","buckets":[
            {"id":"3p-weekly","window":"weekly","remaining_fraction":1},
            {"id":"3p-5h","window":"5h","remaining_fraction":1}
          ]},
          {"name":"Gemini Models","buckets":[
            {"id":"gemini-5h","window":"5h","remaining_fraction":0.96,"reset_time":"2026-01-01T01:00:00Z"},
            {"id":"gemini-weekly","window":"weekly","remaining_fraction":0.56,"reset_time":"2026-01-04T12:00:00Z"}
          ]}
        ]
        """)
        let pro = Inspection(snapshot: pools, cliVersion: "agy 1.6.0", planType: "Pro")
        store.receive(.success(pro), for: .antigravity)
        precondition(store.groups.map { $0.1.limitName } == ["Gemini", "Claude"])
        precondition(store.groups.map { $0.1.groupID } == ["gemini", "3p"])
        precondition(store.groups.map { $0.1.orderedWindows.count } == [2, 2])
        precondition(store.groups[1].1.orderedWindows.allSatisfy { $0.1.fullWithoutReset })
        let afterReset = now.addingTimeInterval(3601)
        store.pinGroup("Gemini Models")
        precondition(store.menuSource == .antigravity && store.menuHasExpiredWindow(at: afterReset))
        precondition(store.mainWindow(for: .antigravity)?.isWeekly == true)
        store.pinGroup("Claude and GPT models")
        precondition(store.antigravityGroup == "3p" && !store.menuHasExpiredWindow(at: afterReset))
        precondition(store.mainWindow(for: .antigravity)?.remaining == 100)
        precondition(store.mainWindow(for: .antigravity)?.end == nil)
        precondition(store.groups[0].1.limitName == "Gemini")
        let restarted = Store(automaticRefresh: false, settings: settings)
        let renamed = try read("""
        [{"name":"Partners","description":"Models within this group: Claude Opus, GPT 5","buckets":[
            {"id":"3p-weekly","window":"weekly","remaining_fraction":0.5}]},
         {"name":"Gemini","buckets":[{"id":"gemini-weekly","window":"weekly","remaining_fraction":1}]}]
        """)
        restarted.receive(.success(Inspection(snapshot: renamed, cliVersion: "agy 1.6.0", planType: nil)), for: .antigravity)
        precondition(restarted.menuSource == .antigravity && restarted.activeGroup?.1.limitName == "Claude 与 GPT")
        precondition(restarted.mainWindow(for: .antigravity)?.remaining == 50)
        restarted.antigravityGroup = "Claude and GPT models"
        restarted.receive(.success(pro), for: .antigravity)
        precondition(restarted.antigravityGroup == "3p")
        restarted.receive(.success(Inspection(snapshot: unused, cliVersion: "agy 1.6.0", planType: nil)), for: .antigravity)
        precondition(restarted.activeGroup?.1.limitName == "Gemini" && restarted.antigravityGroup == "3p")
        for (service, inspection) in [(Service.antigravity, pro), (.codex, codexInspection)] {
            store.select(service)
            let other: Service = service == .codex ? .antigravity : .codex
            let lastSuccess = store.updatedAt
            precondition(lastSuccess != nil)
            for issue: SetupIssue? in [nil, .missingCLI, .incompatibleCLI] {
                store.receive(.failure(QuotaError(message: "offline", issue: issue)), for: service)
                precondition(store.snapshot != nil && store.updatedAt == lastSuccess)
                precondition(store.error == "offline" && store.current.failure?.issue == issue && !store.showSetup)
            }
            store.select(other)
            store.receive(.failure(QuotaError(message: "login", issue: .loginRequired)), for: service)
            precondition(store.snapshot != nil && store.error == nil && !store.showSetup)
            store.select(service)
            precondition(!store.showSetup && store.current.failure?.issue == .loginRequired)
            precondition(store.snapshot == nil && store.updatedAt == nil && store.current.planType == nil)
            store.receive(.success(inspection), for: service)
            precondition(store.snapshot != nil && store.current.failure == nil && !store.showSetup)
            store.showSetup = true
            store.receive(.failure(QuotaError(message: "login", issue: .loginRequired)), for: service)
            store.finishSetup()
            precondition(!store.showSetup && store.snapshot == nil)
            store.showSetup = true
            store.receive(.success(inspection), for: service)
            precondition(store.showSetup && store.error == nil)
            store.finishSetup()
            precondition(!store.showSetup)
            store.showSetup = true
            store.select(other)
            store.select(service)
            precondition(!store.showSetup)
            store.showSetup = true
            store.endPanelSession()
            precondition(!store.showSetup)
        }
        store.select(.codex)
        precondition(!store.showSetup && store.error == nil && store.snapshot?.mainWindow?.remaining == 60)
        precondition(store.snapshot?.rateLimitResetCredits?.availableCount == 2 && store.menuSource == .antigravity)
        store.setEnabled(.antigravity, false)
        store.receive(.success(agy), for: .antigravity)
        store.setEnabled(.codex, false)
        precondition(store.enabled == [.codex] && store.menuSource == .codex && store.states[.antigravity] == nil)
        print("Quota and service tests passed")
    }

    private static func checkStatusLine() throws {
        let cli = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: cli) }
        let script = #"""
        #!/bin/sh
        [ "$1" = --settings ] && [ -t 0 ] || exit 1
        cmd=$(printf '%s' "$2" | /usr/bin/plutil -extract statusLine.command raw -o - -) || exit 1
        printf '{}' | /bin/sh -c "$cmd"
        printf '{"plan_tier":"Antigravity Starter Quota"}' | /bin/sh -c "$cmd"
        exec /bin/sleep 3
        """#
        try script.write(to: cli, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: cli.path)
        precondition(AntigravityPlan.read(path: cli.path, timeout: 2) == "Starter")
        try "#!/bin/sh\nexec /bin/sleep 3\n".write(to: cli, atomically: false, encoding: .utf8)
        let start = ProcessInfo.processInfo.systemUptime
        precondition(AntigravityPlan.read(path: cli.path, timeout: 0.25) == nil)
        precondition(ProcessInfo.processInfo.systemUptime - start < 2)
    }

    static func testWeeklyHistory(_ start: Date) throws {
        let week: TimeInterval = 604800
        let end = start.addingTimeInterval(week)
        let mid = start.addingTimeInterval(week / 2)
        func snapshot(_ used: Double, _ deadline: Date?, cards: Int = 1) -> Snapshot {
            let short = Window(usedPercent: 0, windowDurationMins: 300, resetsAt: nil)
            let weekly = Window(usedPercent: used, windowDurationMins: 10080, resetsAt: deadline?.timeIntervalSince1970)
            return Snapshot(rateLimits: Bucket(limitName: nil, primary: short, secondary: weekly, planType: nil),
                            rateLimitsByLimitId: nil, rateLimitResetCredits: Resets(availableCount: cards, credits: nil))
        }
        var history = WeeklyHistory()
        let shortOnly = Window(usedPercent: 50, windowDurationMins: 300, resetsAt: mid.timeIntervalSince1970)
        let shortSnapshot = Snapshot(rateLimits: Bucket(limitName: nil, primary: shortOnly, secondary: nil, planType: nil),
                                     rateLimitsByLimitId: nil, rateLimitResetCredits: nil)
        history.observe(shortSnapshot, at: mid.addingTimeInterval(-60))
        precondition(history.pending.isEmpty && history.entries.isEmpty)
        history.observe(snapshot(38, end), at: start)
        history.observe(snapshot(71, end, cards: 0), at: mid.addingTimeInterval(-60))
        precondition(history.entries.isEmpty)
        history.observe(shortSnapshot, at: mid)
        precondition(history.pending["codex"]?.used == 71 && history.entries.isEmpty)
        let data = try JSONEncoder().encode(history)
        var restored = try JSONDecoder().decode(WeeklyHistory.self, from: data)
        restored.observe(snapshot(0, end), at: end.addingTimeInterval(120))
        precondition(restored.entries.isEmpty)
        precondition(restored.visibleEntries(at: end).first?.reset == end)
        restored.observe(snapshot(0, end.addingTimeInterval(week)), at: end.addingTimeInterval(180))
        precondition(restored.pending["codex"]?.used == 71 && restored.entries.isEmpty)
        let delayed = end.addingTimeInterval(7200)
        restored.observe(snapshot(4, delayed.addingTimeInterval(week)), at: delayed.addingTimeInterval(3600))
        precondition(restored.pending.count == 1 && restored.entries.count == 1)
        let natural = restored.entries[0]
        precondition(natural.reset == end && natural.nextStart == delayed && natural.expected == 100 && natural.delta == -29)
        precondition(natural.sample.start == start && natural.sample.end == end && natural.sample.used == 71)
        var full = try JSONDecoder().decode(WeeklyHistory.self, from: data)
        let zero = snapshot(0, mid.addingTimeInterval(week))
        full.observe(zero, at: mid.addingTimeInterval(1))
        full.observe(zero, at: mid.addingTimeInterval(30))
        let provisional = full.visibleEntries(at: mid.addingTimeInterval(30))
        precondition(full.entries.isEmpty && provisional.count == 1)
        precondition(provisional[0].nextStart == nil && provisional[0].reset == mid)
        precondition(provisional[0].sample.used == 71 && provisional[0].expected == 50)
        let persisted = try JSONEncoder().encode(full)
        full = try JSONDecoder().decode(WeeklyHistory.self, from: persisted)
        precondition(full.visibleEntries(at: mid.addingTimeInterval(60)).count == 1)
        let confirmed = mid.addingTimeInterval(120)
        full.observe(snapshot(1, confirmed.addingTimeInterval(week)), at: confirmed)
        let final = full.visibleEntries(at: confirmed)
        precondition(final.count == 1 && final[0].id == provisional[0].id && final[0].nextStart == confirmed)
        precondition(final[0].reset == confirmed && full.pending["codex"]?.used == 1)
        full.observe(snapshot(2, confirmed.addingTimeInterval(week - 1)), at: confirmed.addingTimeInterval(120))
        full.observe(snapshot(3, confirmed.addingTimeInterval(week + 1)), at: confirmed.addingTimeInterval(240))
        precondition(full.entries.count == 1 && full.pending["codex"]?.used == 3)
        var initial = WeeklyHistory()
        initial.observe(zero, at: mid)
        precondition(initial.visibleEntries(at: mid).isEmpty)
        let next = snapshot(2, mid.addingTimeInterval(week))
        history.observe(next, at: mid.addingTimeInterval(60))
        history.observe(next, at: mid.addingTimeInterval(80))
        precondition(history.entries.count == 1 && history.entries[0].reset == mid)
        precondition(history.entries[0].expected == 50 && history.entries[0].delta == 21)
        history.observe(snapshot(0, nil), at: mid.addingTimeInterval(120))
        history.observe(snapshot(0, nil), at: mid.addingTimeInterval(140))
        precondition(history.entries.count == 1 && history.pending.count == 1)
        let second = mid.addingTimeInterval(600)
        history.observe(snapshot(3, second.addingTimeInterval(week)), at: second.addingTimeInterval(900))
        precondition(history.entries.count == 2 && history.entries[0].reset == second)
        var unchanged = WeeklyHistory()
        unchanged.observe(snapshot(80, end), at: start)
        unchanged.observe(snapshot(0, end, cards: 0), at: mid)
        precondition(unchanged.entries.isEmpty)
        precondition(unchanged.visibleEntries(at: end).first?.expected == 100)
        unchanged.observe(next, at: end.addingTimeInterval(60))
        precondition(unchanged.visibleEntries(at: end.addingTimeInterval(60)).count == 1)
        precondition(unchanged.entries.count == 1 && unchanged.entries[0].delta == 30)
        precondition(unchanged.entries[0].reset == mid)
        var boundary = WeeklyHistory()
        boundary.observe(snapshot(100, end), at: mid)
        boundary.observe(snapshot(5, end.addingTimeInterval(week)), at: end.addingTimeInterval(90))
        precondition(boundary.entries.count == 1 && boundary.entries[0].reset == end && boundary.entries[0].delta == 0)

        let suite = "perihel.tests.history." + UUID().uuidString
        let settings = UserDefaults(suiteName: suite)!
        defer { settings.removePersistentDomain(forName: suite) }
        let a = WeeklyHistory.storageKey(id: "a", email: nil)!
        let b = WeeklyHistory.storageKey(id: "b", email: nil)!
        settings.set(data, forKey: a)
        let store = Store(automaticRefresh: false, settings: settings)
        func refresh(_ key: String) {
            store.receive(.success(Inspection(snapshot: next, cliVersion: "", planType: nil, historyKey: key)), for: .codex)
        }
        refresh(a)
        precondition(store.history.entries.count == 1)
        refresh(b)
        precondition(store.history.entries.isEmpty)
        refresh(a)
        precondition(store.history.entries.count == 1 && store.history.entries[0].reset == mid)
        store.receive(.failure(QuotaError(message: "", issue: .loginRequired)), for: .codex)
        precondition(store.history.entries.isEmpty)
    }
}

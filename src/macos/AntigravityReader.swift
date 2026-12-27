import Foundation
import Darwin

enum AntigravityReader {
    private struct Report: Decodable {
        let status: String
        let command: Command?
        struct Command: Decodable {
            let name: String
            let data: Payload?
        }
        struct Payload: Decodable { let groups: [Group]? }
        struct Group: Decodable {
            let name: String
            let description: String?
            let buckets: [Limit]?
        }
        struct Limit: Decodable {
            let id: String?
            let window: String?
            var groupID: String? {
                guard let id, let window, !window.isEmpty else { return nil }
                let suffix = "-" + window
                guard id.hasSuffix(suffix), id.count > suffix.count else { return nil }
                return String(id.dropLast(suffix.count))
            }
            let name: String?
            let remaining_fraction: Double?
            let remaining_count: Int?
            let reset_time: String?

            var minutes: Double? {
                switch window?.lowercased() {
                case "weekly", "7d": return 10080
                case "5h", "five_hour", "five_hours", "five-hour", "5_hour": return 300
                default:
                    if name?.lowercased().replacingOccurrences(of: "-", with: " ").hasPrefix("5 hour") == true { return 300 }
                    return nil
                }
            }
            func makeWindow(now: Date) throws -> Window {
                let fraction = remaining_fraction
                guard fraction.map({ (0...1).contains($0) }) ?? ((remaining_count ?? -1) >= 0) else {
                    throw QuotaError(message: "Antigravity 返回的剩余额度无效，请更新 agy 后重试。")
                }
                var reset = reset_time.flatMap(parseISODate)?.timeIntervalSince1970
                if let end = reset {
                    // Unused limits can have an epoch placeholder or a moving full-length window.
                    if end <= 0 || (fraction == 1 && minutes.map { end - now.timeIntervalSince1970 >= $0 * 60 - 90 } == true) {
                        reset = nil
                    }
                }
                return Window(usedPercent: fraction.map { 100 * (1 - $0) }, windowDurationMins: minutes,
                              resetsAt: reset, remainingCount: remaining_count, limitLabel: minutes == nil ? name : nil)
            }
        }
    }

    static func snapshot(from data: Data, now: Date = Date()) throws -> Snapshot {
        guard let report = try? JSONDecoder().decode(Report.self, from: data),
              report.status == "SUCCESS", report.command?.name == "usage",
              let groups = report.command?.data?.groups else {
            throw QuotaError(message: "无法读取 Antigravity 额度，请检查网络和登录状态，或更新 agy。")
        }
        var buckets = [String: Bucket]()
        for group in groups {
            let limits = try (group.buckets ?? []).map { try $0.makeWindow(now: now) }
            guard !limits.isEmpty else { continue }
            let name = group.name.trimmingCharacters(in: .whitespacesAndNewlines)
            let ids = Set((group.buckets ?? []).compactMap(\.groupID))
            let groupID = ids.count == 1 ? ids.first : nil
            let models = group.description?.replacingOccurrences(of: #"(?i)^models within this group:\s*"#, with: "", options: .regularExpression)
            var label = name.replacingOccurrences(of: #"(?i) models$"#, with: "", options: .regularExpression)
                .replacingOccurrences(of: "Claude and GPT", with: "Claude 与 GPT")
            if groupID == "3p" || label == "Claude 与 GPT" {
                let families = (models ?? "").split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces).lowercased() }
                if families.isEmpty {
                    label = "第三方模型"
                } else {
                    if families.allSatisfy({ $0.hasPrefix("claude") }) { label = "Claude" }
                    else if families.allSatisfy({ $0.hasPrefix("gpt") }) { label = "GPT" }
                    else if families.allSatisfy({ $0.hasPrefix("claude") || $0.hasPrefix("gpt") }) { label = "Claude 与 GPT" }
                    else { label = "第三方模型" }
                }
            }
            buckets[name] = Bucket(limitName: label, primary: limits.first, secondary: limits.dropFirst().first,
                                   planType: nil, additional: Array(limits.dropFirst(2)), detail: models, groupID: groupID)
        }
        guard !buckets.isEmpty else { throw QuotaError(message: "当前 Antigravity 账户未返回模型额度。") }
        return Snapshot(rateLimits: nil, rateLimitsByLimitId: buckets, rateLimitResetCredits: nil)
    }

    static func inspect() throws -> Inspection {
        guard let path = CLIReader.locate(.antigravity) else {
            throw QuotaError(message: "尚未找到 agy，请安装 Antigravity CLI 或选择已有的 CLI。", issue: .missingCLI)
        }
        let version = try run(path, ["--version"], timeout: 5)
        let number = String(decoding: version.data, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
        guard version.code == 0, number.range(of: #"^\d+\.\d+\.\d+$"#, options: .regularExpression) != nil,
              number.compare("1.5.22", options: .numeric) != .orderedAscending else {
            throw QuotaError(message: "请选择 1.5.22 或更高版本的 Antigravity CLI（agy）。", issue: .incompatibleCLI)
        }
        let result = try run(path, ["usage", "--json"], timeout: 30)
        if result.code != 0 {
            if let status = try? run(path, ["login", "--status"], timeout: 5), status.code == 1 {
                throw QuotaError(message: "请先在 Antigravity 中登录 Google 账户。", issue: .loginRequired)
            }
            throw QuotaError(message: "Antigravity 查询失败，请检查网络和登录方式。Gemini API 密钥不支持订阅额度查询。")
        }
        return Inspection(snapshot: try snapshot(from: result.data), cliVersion: "agy " + number, planType: nil)
    }

    private static func run(_ path: String, _ arguments: [String], timeout: TimeInterval) throws -> (code: Int32, data: Data) {
        let process = Process(), pipe = Pipe()
        process.executableURL = URL(fileURLWithPath: path)
        process.currentDirectoryURL = FileManager.default.homeDirectoryForCurrentUser
        process.arguments = arguments
        process.environment = CLIReader.environment(for: path)
        process.standardInput = FileHandle.nullDevice
        process.standardOutput = pipe
        process.standardError = FileHandle.nullDevice
        try process.run()
        defer {
            if process.isRunning { kill(process.processIdentifier, SIGKILL) }
            process.waitUntilExit()
            try? pipe.fileHandleForReading.close()
        }
        let deadline = ProcessInfo.processInfo.systemUptime + timeout
        var data = Data()
        var eof = false
        while ProcessInfo.processInfo.systemUptime < deadline {
            if eof {
                if !process.isRunning {
                    guard process.terminationReason == .exit else {
                        throw QuotaError(message: "Antigravity CLI 异常退出，请稍后重试。")
                    }
                    return (process.terminationStatus, data)
                }
                usleep(10_000)
                continue
            }
            var fd = pollfd(fd: pipe.fileHandleForReading.fileDescriptor, events: Int16(POLLIN), revents: 0)
            let ready = poll(&fd, 1, 200)
            if ready < 0 {
                if errno == EINTR { continue }
                throw QuotaError(message: "无法读取 Antigravity CLI 输出。")
            }
            guard ready > 0 else { continue }
            let chunk = pipe.fileHandleForReading.availableData
            eof = chunk.isEmpty
            data.append(chunk)
            guard data.count <= 1_000_000 else { throw QuotaError(message: "Antigravity 响应过大。") }
        }
        throw QuotaError(message: "Antigravity 查询超时，请检查网络后重试。")
    }
}

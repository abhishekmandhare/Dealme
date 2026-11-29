import SwiftUI

struct HomeView: View {
    @Environment(ServerSettings.self) private var settings
    @State private var overview: Overview?
    @State private var error: String?
    @State private var busy = false

    var body: some View {
        NavigationStack {
            List {
                if let error {
                    Label(error, systemImage: "exclamationmark.triangle").foregroundStyle(.red)
                }
                if let overview {
                    piholeSection(overview.pihole)
                    storageSection(overview.storage)
                    systemSection(overview.system)
                    alertsSection(overview.alerts)
                } else if error == nil {
                    ProgressView().frame(maxWidth: .infinity)
                }
            }
            .navigationTitle("TrueNAS")
            .refreshable { await load() }
            .task { await load() }
        }
    }

    // MARK: Pi-hole

    @ViewBuilder
    private func piholeSection(_ section: Part<PiholeStatus>) -> some View {
        SwiftUI.Section("Pi-hole") {
            if let s = section.value {
                HStack {
                    Image(systemName: s.blockingEnabled ? "shield.fill" : "shield.slash")
                        .foregroundStyle(s.blockingEnabled ? .green : .orange)
                    VStack(alignment: .leading) {
                        Text(s.blockingEnabled ? "Blocking ads" : "Blocking paused")
                        if let secs = s.secondsUntilReEnable {
                            Text("Back on in \(Duration.seconds(secs).formatted(.units(allowed: [.hours, .minutes, .seconds], width: .abbreviated)))")
                                .font(.caption).foregroundStyle(.secondary)
                        }
                    }
                    Spacer()
                    if busy { ProgressView() }
                }
                if s.blockingEnabled {
                    HStack {
                        ForEach([5, 30, 60], id: \.self) { m in
                            Button("Off \(m)m") { Task { await setPihole(enabled: false, minutes: m) } }
                                .buttonStyle(.bordered)
                        }
                        Button("Off", role: .destructive) { Task { await setPihole(enabled: false, minutes: nil) } }
                            .buttonStyle(.bordered)
                    }
                    .disabled(busy)
                } else {
                    Button("Turn blocking back on") { Task { await setPihole(enabled: true, minutes: nil) } }
                        .buttonStyle(.borderedProminent)
                        .disabled(busy)
                }
            } else {
                SectionError(message: section.error)
            }
        }
    }

    // MARK: Storage

    @ViewBuilder
    private func storageSection(_ section: Part<StorageReport>) -> some View {
        SwiftUI.Section("Storage") {
            if let r = section.value {
                ForEach(r.pools) { p in
                    UsageRow(title: p.name,
                             subtitle: "\(p.freeBytes.bytesString) free of \(p.sizeBytes.bytesString)",
                             percent: p.usedPercent,
                             badge: p.healthy ? nil : p.status)
                }
                ForEach(r.datasets) { d in
                    UsageRow(title: d.id,
                             subtitle: "\(d.usedBytes.bytesString) used · \(d.availableBytes.bytesString) free",
                             percent: d.usedPercent, badge: nil)
                }
            } else {
                SectionError(message: section.error)
            }
        }
    }

    // MARK: System

    @ViewBuilder
    private func systemSection(_ section: Part<SystemSummary>) -> some View {
        SwiftUI.Section("System") {
            if let s = section.value {
                LabeledContent("Host", value: s.hostname)
                LabeledContent("Version", value: s.version)
                LabeledContent("Memory", value: s.physicalMemoryBytes.bytesString)
                LabeledContent("Uptime", value: Duration.seconds(s.uptimeSeconds)
                    .formatted(.units(allowed: [.days, .hours, .minutes], width: .abbreviated)))
                if !s.loadAverage.isEmpty {
                    LabeledContent("Load", value: s.loadAverage.map { String(format: "%.2f", $0) }.joined(separator: "  "))
                }
            } else {
                SectionError(message: section.error)
            }
        }
    }

    @ViewBuilder
    private func alertsSection(_ section: Part<[TrueNasAlert]>) -> some View {
        SwiftUI.Section("Alerts") {
            if let alerts = section.value?.filter({ !$0.dismissed }) {
                if alerts.isEmpty {
                    Label("No active alerts", systemImage: "checkmark.circle").foregroundStyle(.green)
                }
                ForEach(alerts) { a in
                    Label(a.message, systemImage: a.level == "INFO" ? "info.circle" : "exclamationmark.triangle.fill")
                        .foregroundStyle(a.level == "INFO" ? Color.primary : .orange)
                }
            } else {
                SectionError(message: section.error)
            }
        }
    }

    // MARK: Actions

    private func load() async {
        guard let client = settings.client else { return }
        do {
            overview = try await client.overview()
            error = nil
        } catch {
            self.error = error.localizedDescription
        }
    }

    private func setPihole(enabled: Bool, minutes: Int?) async {
        guard let client = settings.client else { return }
        busy = true
        defer { busy = false }
        do {
            _ = try await client.setPihole(enabled: enabled, minutes: minutes)
            await load()
        } catch {
            self.error = error.localizedDescription
        }
    }
}

struct UsageRow: View {
    let title: String
    let subtitle: String
    let percent: Double
    let badge: String?

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack {
                Text(title).font(.headline)
                if let badge { Text(badge).font(.caption).foregroundStyle(.red) }
                Spacer()
                Text("\(Int(percent.rounded()))%").monospacedDigit().foregroundStyle(.secondary)
            }
            ProgressView(value: min(max(percent, 0), 100), total: 100)
                .tint(percent > 90 ? .red : percent > 75 ? .orange : .accentColor)
            Text(subtitle).font(.caption).foregroundStyle(.secondary)
        }
        .padding(.vertical, 2)
    }
}

struct SectionError: View {
    let message: String?
    var body: some View {
        Label(message ?? "Unavailable", systemImage: "xmark.octagon").foregroundStyle(.secondary)
    }
}

import SwiftUI

struct AppsView: View {
    @Environment(ServerSettings.self) private var settings
    @State private var apps: [TrueNasApp] = []
    @State private var error: String?
    @State private var pending: TrueNasApp?

    var body: some View {
        NavigationStack {
            List {
                if let error {
                    Label(error, systemImage: "exclamationmark.triangle").foregroundStyle(.red)
                }
                ForEach(apps) { app in
                    HStack {
                        Circle().fill(app.state == "RUNNING" ? .green : .gray).frame(width: 10, height: 10)
                        VStack(alignment: .leading) {
                            Text(app.name).font(.headline)
                            Text(app.state.capitalized).font(.caption).foregroundStyle(.secondary)
                        }
                        Spacer()
                        Button(app.state == "RUNNING" ? "Stop" : "Start") { pending = app }
                            .buttonStyle(.bordered)
                            .tint(app.state == "RUNNING" ? .red : .green)
                    }
                }
            }
            .navigationTitle("Apps")
            .refreshable { await load() }
            .task { await load() }
            .confirmationDialog(
                pending.map { "\($0.state == "RUNNING" ? "Stop" : "Start") \($0.name)?" } ?? "",
                isPresented: Binding(get: { pending != nil }, set: { if !$0 { pending = nil } }),
                titleVisibility: .visible
            ) {
                if let app = pending {
                    Button(app.state == "RUNNING" ? "Stop" : "Start", role: app.state == "RUNNING" ? .destructive : nil) {
                        Task { await toggle(app) }
                    }
                }
            }
        }
    }

    private func load() async {
        guard let client = settings.client else { return }
        do {
            apps = try await client.apps().sorted { $0.name < $1.name }
            error = nil
        } catch {
            self.error = error.localizedDescription
        }
    }

    private func toggle(_ app: TrueNasApp) async {
        guard let client = settings.client else { return }
        do {
            try await client.setApp(app.name, running: app.state != "RUNNING")
            try? await Task.sleep(for: .seconds(2)) // TrueNAS runs start/stop as a background job
            await load()
        } catch {
            self.error = error.localizedDescription
        }
    }
}

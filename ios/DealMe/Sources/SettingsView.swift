import SwiftUI

struct SettingsView: View {
    @Environment(ServerSettings.self) private var settings
    var isOnboarding = false

    @State private var url = ""
    @State private var key = ""
    @State private var testResult: String?
    @State private var testing = false

    var body: some View {
        Form {
            Section {
                TextField("http://truenas:5001", text: $url)
                    .keyboardType(.URL)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()
                SecureField("API key (DEALME_API_KEY)", text: $key)
            } header: {
                Text("Server")
            } footer: {
                Text("Use your TrueNAS Tailscale name or IP so this works away from home.")
            }

            Section {
                Button(testing ? "Testing…" : "Test connection") { Task { await test() } }
                    .disabled(testing || url.isEmpty || key.isEmpty)
                if let testResult { Text(testResult).font(.footnote) }
                Button("Save") {
                    settings.serverURL = url
                    settings.apiKey = key
                }
                .disabled(url.isEmpty || key.isEmpty)
            }
        }
        .navigationTitle(isOnboarding ? "Connect to DealMe" : "Settings")
        .onAppear {
            url = settings.serverURL
            key = settings.apiKey
        }
    }

    private func test() async {
        testing = true
        defer { testing = false }
        let trimmed = url.trimmingCharacters(in: .whitespaces)
        guard let base = URL(string: trimmed.contains("://") ? trimmed : "http://\(trimmed)") else {
            testResult = "Invalid URL"
            return
        }
        do {
            let o = try await APIClient(baseURL: base, apiKey: key).overview()
            testResult = "✅ Connected" + (o.system.value.map { " to \($0.hostname)" } ?? "")
        } catch {
            testResult = "❌ \(error.localizedDescription)"
        }
    }
}

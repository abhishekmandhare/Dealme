import SwiftUI

@main
struct DealMeApp: App {
    @State private var settings = ServerSettings()

    var body: some Scene {
        WindowGroup {
            RootView()
                .environment(settings)
        }
    }
}

struct RootView: View {
    @Environment(ServerSettings.self) private var settings

    var body: some View {
        if settings.isConfigured {
            TabView {
                HomeView()
                    .tabItem { Label("Home", systemImage: "server.rack") }
                AppsView()
                    .tabItem { Label("Apps", systemImage: "square.stack.3d.up") }
                DealsView()
                    .tabItem { Label("Deals", systemImage: "tag") }
                SettingsView()
                    .tabItem { Label("Settings", systemImage: "gear") }
            }
        } else {
            NavigationStack { SettingsView(isOnboarding: true) }
        }
    }
}

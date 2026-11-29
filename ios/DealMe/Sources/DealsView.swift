import SwiftUI

struct DealsView: View {
    @Environment(ServerSettings.self) private var settings
    @State private var deals: [Opportunity] = []
    @State private var error: String?

    var body: some View {
        NavigationStack {
            List {
                if let error {
                    Label(error, systemImage: "exclamationmark.triangle").foregroundStyle(.red)
                }
                ForEach(deals) { deal in
                    Link(destination: URL(string: deal.url) ?? URL(string: "about:blank")!) {
                        VStack(alignment: .leading, spacing: 4) {
                            Text(deal.title).font(.subheadline).foregroundStyle(.primary).lineLimit(3)
                            HStack {
                                Text(deal.source).font(.caption).foregroundStyle(.secondary)
                                Spacer()
                                if let pct = deal.discountPercent {
                                    Text("-\(Int(pct))%").font(.caption.bold()).foregroundStyle(.green)
                                }
                                if let v = deal.value {
                                    Text(v, format: .currency(code: "AUD")).font(.caption.bold())
                                }
                            }
                        }
                    }
                }
            }
            .navigationTitle("Deals")
            .refreshable { await load() }
            .task { await load() }
        }
    }

    private func load() async {
        guard let client = settings.client else { return }
        do {
            deals = try await client.deals()
            error = nil
        } catch {
            self.error = error.localizedDescription
        }
    }
}

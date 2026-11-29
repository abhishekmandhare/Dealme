import Foundation
import Observation
import Security

/// Server URL (UserDefaults) + API key (Keychain).
@Observable
final class ServerSettings {
    private static let urlKey = "serverURL"
    private static let keychainAccount = "dealme-api-key"

    var serverURL: String {
        didSet { UserDefaults.standard.set(serverURL, forKey: Self.urlKey) }
    }

    var apiKey: String {
        didSet { Keychain.save(apiKey, account: Self.keychainAccount) }
    }

    init() {
        serverURL = UserDefaults.standard.string(forKey: Self.urlKey) ?? ""
        apiKey = Keychain.load(account: Self.keychainAccount) ?? ""
    }

    var isConfigured: Bool { baseURL != nil && !apiKey.isEmpty }

    var baseURL: URL? {
        let trimmed = serverURL.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        let withScheme = trimmed.contains("://") ? trimmed : "http://\(trimmed)"
        return URL(string: withScheme)
    }

    var client: APIClient? {
        guard let baseURL, !apiKey.isEmpty else { return nil }
        return APIClient(baseURL: baseURL, apiKey: apiKey)
    }
}

enum Keychain {
    static func save(_ value: String, account: String) {
        let query: [String: Any] = [kSecClass as String: kSecClassGenericPassword,
                                    kSecAttrAccount as String: account]
        SecItemDelete(query as CFDictionary)
        guard !value.isEmpty else { return }
        var add = query
        add[kSecValueData as String] = Data(value.utf8)
        add[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlock
        SecItemAdd(add as CFDictionary, nil)
    }

    static func load(account: String) -> String? {
        let query: [String: Any] = [kSecClass as String: kSecClassGenericPassword,
                                    kSecAttrAccount as String: account,
                                    kSecReturnData as String: true,
                                    kSecMatchLimit as String: kSecMatchLimitOne]
        var item: CFTypeRef?
        guard SecItemCopyMatching(query as CFDictionary, &item) == errSecSuccess,
              let data = item as? Data else { return nil }
        return String(data: data, encoding: .utf8)
    }
}

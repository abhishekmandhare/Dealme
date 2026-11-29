import Foundation

struct APIError: LocalizedError {
    let message: String
    var errorDescription: String? { message }
}

/// Thin async client for dealme-api. Sends the key as `Authorization: Bearer`.
struct APIClient {
    let baseURL: URL
    let apiKey: String

    private static let decoder = JSONDecoder()

    func overview() async throws -> Overview { try await get("api/system/overview") }
    func apps() async throws -> [TrueNasApp] { try await get("api/system/apps") }
    func deals() async throws -> [Opportunity] { try await get("api/opportunities") }

    func setPihole(enabled: Bool, minutes: Int?) async throws -> PiholeStatus {
        struct Body: Encodable { let enabled: Bool; let minutes: Int? }
        return try await send("api/system/pihole", method: "POST", body: Body(enabled: enabled, minutes: minutes))
    }

    func setApp(_ name: String, running: Bool) async throws {
        let path = "api/system/apps/\(name.addingPercentEncoding(withAllowedCharacters: .urlPathAllowed) ?? name)/\(running ? "start" : "stop")"
        let _: EmptyResponse = try await send(path, method: "POST", body: Optional<String>.none)
    }

    // MARK: - Plumbing

    private struct EmptyResponse: Decodable {}
    private struct ErrorBody: Decodable { let error: String }

    private func get<T: Decodable>(_ path: String) async throws -> T {
        try await send(path, method: "GET", body: Optional<String>.none)
    }

    private func send<T: Decodable, B: Encodable>(_ path: String, method: String, body: B?) async throws -> T {
        var req = URLRequest(url: baseURL.appendingPathComponent(path))
        req.httpMethod = method
        req.timeoutInterval = 30
        req.setValue("Bearer \(apiKey)", forHTTPHeaderField: "Authorization")
        if let body {
            req.setValue("application/json", forHTTPHeaderField: "Content-Type")
            req.httpBody = try JSONEncoder().encode(body)
        }

        let (data, response) = try await URLSession.shared.data(for: req)
        guard let http = response as? HTTPURLResponse else { throw APIError(message: "No response") }
        guard (200..<300).contains(http.statusCode) else {
            let msg = (try? Self.decoder.decode(ErrorBody.self, from: data))?.error
            throw APIError(message: msg ?? "HTTP \(http.statusCode)")
        }
        if T.self == EmptyResponse.self { return EmptyResponse() as! T }
        return try Self.decoder.decode(T.self, from: data)
    }
}

import Foundation

// Mirrors dealme-api /api/system/* (camelCase JSON).

struct PiholeStatus: Codable {
    let blockingEnabled: Bool
    let secondsUntilReEnable: Int?
}

struct PoolUsage: Codable, Identifiable {
    var id: String { name }
    let name: String
    let status: String
    let healthy: Bool
    let sizeBytes: Int64
    let usedBytes: Int64
    let freeBytes: Int64
    let usedPercent: Double
}

struct DatasetUsage: Codable, Identifiable {
    let id: String
    let pool: String
    let usedBytes: Int64
    let availableBytes: Int64
    let totalBytes: Int64
    let usedPercent: Double
}

struct StorageReport: Codable {
    let pools: [PoolUsage]
    let datasets: [DatasetUsage]
}

struct SystemSummary: Codable {
    let hostname: String
    let version: String
    let physicalMemoryBytes: Int64
    let uptimeSeconds: Int64
    let loadAverage: [Double]
}

struct TrueNasAlert: Codable, Identifiable {
    var id: String { level + message }
    let level: String
    let message: String
    let dismissed: Bool
}

struct TrueNasApp: Codable, Identifiable {
    var id: String { name }
    let name: String
    let state: String
    let version: String?
}

/// A section of /overview: either the value, or `{ "error": "..." }`.
enum Part<T: Decodable>: Decodable {
    case value(T)
    case failed(String)

    private struct ErrorBody: Decodable { let error: String }

    init(from decoder: Decoder) throws {
        if let err = try? ErrorBody(from: decoder) {
            self = .failed(err.error)
        } else {
            self = .value(try T(from: decoder))
        }
    }

    var value: T? { if case .value(let v) = self { v } else { nil } }
    var error: String? { if case .failed(let e) = self { e } else { nil } }
}

struct Overview: Decodable {
    let pihole: Part<PiholeStatus>
    let storage: Part<StorageReport>
    let system: Part<SystemSummary>
    let alerts: Part<[TrueNasAlert]>
}

struct Opportunity: Codable, Identifiable {
    let id: String
    let source: String
    let status: String
    let title: String
    let value: Double?
    let originalValue: Double?
    let discountPercent: Double?
    let url: String
    let createdAt: String
}

extension Int64 {
    var bytesString: String { ByteCountFormatter.string(fromByteCount: self, countStyle: .binary) }
}

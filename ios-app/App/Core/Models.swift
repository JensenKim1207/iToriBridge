import Foundation

/// GET /api/bridges → bridges[].devices[] (itoribridge-server lib/bridges.ts).
struct BridgeDevice: Decodable, Identifiable, Hashable {
    let deviceId: String
    let name: String?
    let model: String?
    let iosVersion: String?
    let online: Bool?
    let mode: String?
    let address: String?
    var id: String { deviceId }
}

struct Bridge: Decodable, Identifiable, Hashable {
    let bridgeId: String
    let pcName: String
    let host: String
    let port: Int?
    let online: Bool?
    let appVersion: String?
    let devices: [BridgeDevice]?
    var id: String { bridgeId }

    var isOnline: Bool { online == true }
    var streamPort: UInt16 { UInt16(clamping: port ?? 49152) }

    /// "Tailscale" for 100.64.0.0/10, "와이파이" for private LAN ranges, otherwise "인터넷".
    var networkLabel: String {
        let p = host.split(separator: ".").compactMap { Int($0) }
        guard p.count == 4 else { return "인터넷" }
        if p[0] == 100, (64 ... 127).contains(p[1]) { return "Tailscale" }
        if p[0] == 10 || (p[0] == 192 && p[1] == 168) || (p[0] == 172 && (16 ... 31).contains(p[1])) { return "와이파이" }
        return "인터넷"
    }
}

struct BridgesResponse: Decodable {
    let bridges: [Bridge]
    let maxDevices: Int?
    let plan: String?
}

struct MeResponse: Decodable {
    struct User: Decodable { let email: String? }
    let user: User?
    let maxDevices: Int?
    let plan: String?
}

/// One sub-iPhone to open in the ITB3 remote view.
struct RemoteTarget: Identifiable, Hashable {
    let host: String
    let port: UInt16
    let deviceId: String
    let deviceName: String
    var id: String { host + ":" + String(port) + "/" + deviceId }
}

enum AppInfo {
    static var version: String { Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "2.0.0" }
    static var build: String { Bundle.main.object(forInfoDictionaryKey: "CFBundleVersion") as? String ?? "200" }
}

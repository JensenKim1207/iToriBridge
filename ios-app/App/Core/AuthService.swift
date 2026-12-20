import Foundation
import SwiftUI

/// Account + server API for https://itoribridge.vercel.app (same API as the PC app).
///   POST /api/auth/login | /api/auth/register  { email, password } -> { token, user }
///   GET  /api/auth/me        Bearer -> { user, maxDevices, plan }
///   GET  /api/bridges        Bearer -> { bridges[ { host, port, online, devices[] } ], maxDevices, plan }
///   POST /api/session/heartbeat  Bearer { platform: "ios", app_version } every 60 s
@MainActor
final class AuthService: ObservableObject {
    static let serverURL = URL(string: "https://itoribridge.vercel.app")!

    struct Session: Codable, Equatable {
        var token: String
        var email: String
    }

    enum Failure: Error, Equatable {
        case invalidCredentials, blocked, emailTaken, invalidEmail, weakPassword, rateLimited, unauthorized, network, server

        var message: String {
            switch self {
            case .invalidCredentials: return "이메일 또는 비밀번호가 맞지 않습니다."
            case .blocked: return "관리자가 이 계정을 차단했습니다. 관리자에게 문의해 주세요."
            case .emailTaken: return "이미 가입된 이메일입니다. 로그인해 주세요."
            case .invalidEmail: return "이메일 주소를 정확히 입력해 주세요."
            case .weakPassword: return "비밀번호는 8자 이상으로 입력해 주세요."
            case .rateLimited: return "시도가 너무 많습니다. 잠시 후 다시 시도해 주세요."
            case .unauthorized: return "로그인이 만료되었습니다. 다시 로그인해 주세요."
            case .network: return "서버에 연결할 수 없습니다. 인터넷 연결을 확인해 주세요."
            case .server: return "서버에서 오류가 났습니다. 잠시 후 다시 시도해 주세요."
            }
        }
    }

    @Published private(set) var session: Session?
    @Published var isBlocked = false
    @Published private(set) var totalSeconds = 0
    @Published private(set) var maxDevices: Int?
    @Published private(set) var plan: String?

    private static let account = "auth-session.v1"
    private let http: URLSession
    private var heartbeatTask: Task<Void, Never>?

    init() {
        let config = URLSessionConfiguration.ephemeral
        config.timeoutIntervalForRequest = 15
        config.httpCookieStorage = nil
        config.urlCache = nil
        http = URLSession(configuration: config)
        // Keychain, kSecAttrAccessibleWhenUnlockedThisDeviceOnly (never in backups).
        session = KeychainStore.decode(Session.self, account: Self.account)
    }

    var token: String? { session?.token }

    /// "체험판 · 최대 1대" / "최대 N대 허용"
    var planBadge: String? {
        guard let n = maxDevices else { return nil }
        if plan == "trial" || n <= 1 { return "체험판 · 최대 \(max(n, 1))대" }
        return "최대 \(n)대 허용"
    }

    // MARK: Sign in

    func signIn(email: String, password: String) async -> Failure? {
        await authenticate("api/auth/login", email: email, password: password)
    }

    func signUp(email: String, password: String) async -> Failure? {
        await authenticate("api/auth/register", email: email, password: password)
    }

    func signOut() {
        stopHeartbeat()
        KeychainStore.remove(Self.account)
        session = nil
        totalSeconds = 0
        maxDevices = nil
        plan = nil
    }

    private struct AuthResponse: Decodable {
        struct User: Decodable { let email: String }
        let token: String
        let user: User
    }

    private struct ErrorResponse: Decodable { let error: String }
    private struct HeartbeatResponse: Decodable { let duration_sec: Int }

    private func authenticate(_ path: String, email: String, password: String) async -> Failure? {
        let trimmed = email.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard trimmed.contains("@"), trimmed.contains(".") else { return .invalidEmail }
        guard password.count >= 8 else { return .weakPassword }
        do {
            let (data, status) = try await request("POST", path, body: ["email": trimmed, "password": password], token: nil)
            guard (200 ..< 300).contains(status) else {
                let f = Self.map(status, data)
                if f == .blocked { isBlocked = true }
                return f
            }
            let decoded = try JSONDecoder().decode(AuthResponse.self, from: data)
            let value = Session(token: decoded.token, email: decoded.user.email)
            KeychainStore.encode(value, account: Self.account)
            session = value
            isBlocked = false
            await refreshMe()
            return nil
        } catch {
            return .network
        }
    }

    // MARK: Account / bridges

    func refreshMe() async {
        guard let token else { return }
        guard let res = try? await request("GET", "api/auth/me", body: nil, token: token) else { return }
        let (data, status) = res
        if (200 ..< 300).contains(status), let me = try? JSONDecoder().decode(MeResponse.self, from: data) {
            maxDevices = me.maxDevices
            plan = me.plan
        } else {
            handleAuthFailure(Self.map(status, data))
        }
    }

    func fetchBridges() async -> Result<[Bridge], Failure> {
        guard let token else { return .failure(.unauthorized) }
        do {
            let (data, status) = try await request("GET", "api/bridges", body: nil, token: token)
            guard (200 ..< 300).contains(status) else {
                let f = Self.map(status, data)
                handleAuthFailure(f)
                return .failure(f)
            }
            let decoded = try JSONDecoder().decode(BridgesResponse.self, from: data)
            if let n = decoded.maxDevices { maxDevices = n }
            if let p = decoded.plan { plan = p }
            return .success(decoded.bridges)
        } catch is DecodingError {
            return .failure(.server)
        } catch {
            return .failure(.network)
        }
    }

    private func handleAuthFailure(_ f: Failure) {
        switch f {
        case .blocked: isBlocked = true; signOut()
        case .unauthorized: signOut()
        default: break
        }
    }

    // MARK: Heartbeat

    func startHeartbeat() {
        guard heartbeatTask == nil, session != nil else { return }
        heartbeatTask = Task { [weak self] in
            while !Task.isCancelled {
                guard let self, let token = self.token else { return }
                if let res = try? await self.request("POST", "api/session/heartbeat", body: ["platform": "ios", "app_version": AppInfo.version], token: token) {
                    let (data, status) = res
                    if (200 ..< 300).contains(status) {
                        if let hb = try? JSONDecoder().decode(HeartbeatResponse.self, from: data) { self.totalSeconds = hb.duration_sec }
                    } else {
                        let f = Self.map(status, data)
                        if f == .blocked || f == .unauthorized {
                            self.heartbeatTask = nil
                            self.handleAuthFailure(f)
                            return
                        }
                    }
                }
                try? await Task.sleep(for: .seconds(60))
            }
        }
    }

    func stopHeartbeat() {
        heartbeatTask?.cancel()
        heartbeatTask = nil
    }

    // MARK: HTTP

    private func request(_ method: String, _ path: String, body: [String: String]?, token: String?) async throws -> (Data, Int) {
        var req = URLRequest(url: Self.serverURL.appendingPathComponent(path))
        req.httpMethod = method
        req.setValue("application/json", forHTTPHeaderField: "Accept")
        if let body {
            req.setValue("application/json", forHTTPHeaderField: "Content-Type")
            req.httpBody = try JSONSerialization.data(withJSONObject: body)
        }
        if let token { req.setValue("Bearer " + token, forHTTPHeaderField: "Authorization") }
        let (data, response) = try await http.data(for: req)
        guard let r = response as? HTTPURLResponse else { throw URLError(.badServerResponse) }
        return (data, r.statusCode)
    }

    private static func map(_ status: Int, _ data: Data) -> Failure {
        switch (try? JSONDecoder().decode(ErrorResponse.self, from: data))?.error {
        case "ACCOUNT_BLOCKED": return .blocked
        case "INVALID_CREDENTIALS": return .invalidCredentials
        case "EMAIL_TAKEN": return .emailTaken
        case "INVALID_EMAIL": return .invalidEmail
        case "WEAK_PASSWORD": return .weakPassword
        case "RATE_LIMITED": return .rateLimited
        case "UNAUTHORIZED": return .unauthorized
        default:
            if status == 401 { return .unauthorized }
            if status == 403 { return .blocked }
            return .server
        }
    }
}

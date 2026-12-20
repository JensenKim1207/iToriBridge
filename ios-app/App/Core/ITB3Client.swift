import Foundation
import Network

/// ITB3 v2.0 live-stream client — itoribridge-design/ITB3_SPEC.md, byte for byte.
///
/// Handshake:  C→P "ITB3" u32be(len) JSON{token, deviceId, client, codecs}
///             P→C "ITB3OK" u32be(len) JSON{width, height, codec, deviceName, …}  |  "ITB3ER" u32be(len) JSON{code, message}
/// Frames:     u8 type, u32be length, payload
///             P→C 0x01 HEVC Annex-B AU, 0x02 JPEG/PNG, 0x03 status JSON, 0x04 pong
///             C→P 0x10 touch, 0x11 button, 0x12 keyboard, 0x13 keyframe request, 0x14 ping
/// All socket work runs on one serial queue; events are delivered on the main queue.
final class ITB3Client: @unchecked Sendable {
    enum FrameType: UInt8 {
        case hevc = 0x01, still = 0x02, status = 0x03, pong = 0x04
        case touch = 0x10, button = 0x11, keyboard = 0x12, keyframe = 0x13, ping = 0x14
    }

    struct Accept: Decodable {
        var width: Int?
        var height: Int?
        var codec: String?
        var deviceName: String?
        var deviceId: String?
        var orientation: String?
        var state: String?
        var server: String?
    }

    struct Status: Decodable {
        var deviceId: String?
        var state: String?
        var width: Int?
        var height: Int?
        var orientation: String?
        var codec: String?
        var message: String?
    }

    private struct Reject: Decodable {
        var code: String?
        var message: String?
    }

    enum Event {
        case accepted(Accept)
        case rejected(code: String, message: String)
        case hevc(Data)
        case still(Data)
        case status(Status)
        case pong
        case closed(String)
    }

    static let maxHandshakeJSON = 4096
    static let maxServerPayload = 16 * 1024 * 1024
    static let maxClientPayload = 64 * 1024
    static let pingInterval: TimeInterval = 10

    /// Called on the main queue.
    var onEvent: ((Event) -> Void)?

    private let queue = DispatchQueue(label: "com.jensenkim.itoribridge.itb3", qos: .userInteractive)
    private var connection: NWConnection?
    private var buffer = Data()
    private var readOffset = 0
    private var accepted = false
    private var finished = false
    private var pingTimer: DispatchSourceTimer?
    private var pingSeq: UInt32 = 0

    // MARK: Public API (any thread)

    func connect(host: String, port: UInt16, token: String, deviceId: String) {
        queue.async { [self] in
            teardown()
            finished = false
            let tcp = NWProtocolTCP.Options()
            tcp.noDelay = true
            tcp.connectionTimeout = 8
            tcp.enableKeepalive = true
            tcp.keepaliveIdle = 15
            let params = NWParameters(tls: nil, tcp: tcp)
            params.serviceClass = .interactiveVideo
            let conn = NWConnection(host: NWEndpoint.Host(host),
                                    port: NWEndpoint.Port(rawValue: port) ?? 49152,
                                    using: params)
            connection = conn
            conn.stateUpdateHandler = { [weak self, weak conn] state in
                guard let self, let conn, conn === self.connection, !self.finished else { return }
                switch state {
                case .ready:
                    self.sendHello(token: token, deviceId: deviceId)
                    self.receiveLoop(conn)
                case let .waiting(error), let .failed(error):
                    self.finish("PC에 연결할 수 없습니다.\nPC 프로그램이 켜져 있는지, 와이파이 또는 Tailscale 연결을 확인해 주세요.\n(\(error.localizedDescription))")
                default:
                    break
                }
            }
            conn.start(queue: queue)
        }
    }

    func disconnect() {
        queue.async { [self] in
            finished = true
            teardown()
        }
    }

    /// phase 0 down, 1 move, 2 up, 3 cancel; x/y 0…65535 over the displayed image.
    func sendTouch(phase: Int, x: Int, y: Int) {
        sendJSON(.touch, ["phase": phase, "x": min(max(x, 0), 65535), "y": min(max(y, 0), 65535), "id": 0])
    }

    /// "home" | "lock" | "volUp" | "volDown" | "rotate" | "back"
    func sendButton(_ name: String) { sendJSON(.button, ["button": name]) }

    func sendText(_ text: String) {
        guard !text.isEmpty else { return }
        sendJSON(.keyboard, ["text": text])
    }

    func requestKeyframe() {
        queue.async { [self] in sendFrame(.keyframe, Data()) }
    }

    // MARK: Internals (queue)

    private func teardown() {
        pingTimer?.cancel()
        pingTimer = nil
        connection?.stateUpdateHandler = nil
        connection?.cancel()
        connection = nil
        buffer = Data()
        readOffset = 0
        accepted = false
    }

    private func finish(_ message: String) {
        guard !finished else { return }
        finished = true
        teardown()
        emit(.closed(message))
    }

    private func emit(_ event: Event) {
        DispatchQueue.main.async { [weak self] in self?.onEvent?(event) }
    }

    private static func be32(_ v: UInt32) -> Data {
        Data([UInt8((v >> 24) & 0xFF), UInt8((v >> 16) & 0xFF), UInt8((v >> 8) & 0xFF), UInt8(v & 0xFF)])
    }

    private func sendHello(token: String, deviceId: String) {
        let body: [String: Any] = [
            "token": token,
            "deviceId": deviceId,
            "client": "ios/" + AppInfo.version,
            "codecs": ["hevc", "jpeg", "png"],
        ]
        guard let json = try? JSONSerialization.data(withJSONObject: body), json.count >= 1, json.count <= Self.maxHandshakeJSON else {
            finish("로그인 정보가 올바르지 않습니다. 다시 로그인해 주세요.")
            return
        }
        var packet = Data("ITB3".utf8)
        packet.append(Self.be32(UInt32(json.count)))
        packet.append(json)
        connection?.send(content: packet, completion: .contentProcessed { [weak self] error in
            if let error { self?.finish("PC로 보내지 못했습니다. (\(error.localizedDescription))") }
        })
    }

    private func sendJSON(_ type: FrameType, _ object: [String: Any]) {
        guard let data = try? JSONSerialization.data(withJSONObject: object) else { return }
        queue.async { [self] in sendFrame(type, data) }
    }

    private func sendFrame(_ type: FrameType, _ payload: Data) {
        guard accepted, !finished, let conn = connection, payload.count <= Self.maxClientPayload else { return }
        var packet = Data([type.rawValue])
        packet.append(Self.be32(UInt32(payload.count)))
        packet.append(payload)
        conn.send(content: packet, completion: .idempotent)
    }

    private func startPing() {
        pingTimer?.cancel()
        let timer = DispatchSource.makeTimerSource(queue: queue)
        timer.schedule(deadline: .now() + Self.pingInterval, repeating: Self.pingInterval)
        timer.setEventHandler { [weak self] in
            guard let self else { return }
            self.pingSeq &+= 1
            self.sendFrame(.ping, Self.be32(self.pingSeq))
        }
        timer.resume()
        pingTimer = timer
    }

    private func receiveLoop(_ conn: NWConnection) {
        conn.receive(minimumIncompleteLength: 1, maximumLength: 1 << 20) { [weak self] data, _, isComplete, error in
            guard let self, conn === self.connection, !self.finished else { return }
            if let data, !data.isEmpty {
                self.buffer.append(data)
                self.parse()
            }
            if self.finished { return }
            if let error {
                self.finish("연결이 끊어졌습니다. (\(error.localizedDescription))")
                return
            }
            if isComplete {
                self.finish(self.accepted ? "PC가 연결을 종료했습니다." : "PC가 응답 없이 연결을 닫았습니다.\nPC 프로그램을 v2.0으로 업데이트했는지 확인해 주세요.")
                return
            }
            self.receiveLoop(conn)
        }
    }

    // MARK: Parsing

    private var available: Int { buffer.count - readOffset }

    private func byte(_ i: Int) -> UInt8 { buffer[buffer.startIndex + readOffset + i] }

    private func u32(_ i: Int) -> Int {
        (Int(byte(i)) << 24) | (Int(byte(i + 1)) << 16) | (Int(byte(i + 2)) << 8) | Int(byte(i + 3))
    }

    private func take(_ from: Int, _ count: Int) -> Data {
        let s = buffer.startIndex + readOffset + from
        return Data(buffer[s ..< s + count])
    }

    private func parse() {
        if !accepted {
            guard available >= 10 else { return }
            let magic = take(0, 6)
            let n = u32(6)
            guard n <= Self.maxHandshakeJSON else { finish("PC 응답이 올바르지 않습니다."); return }
            guard available >= 10 + n else { return }
            let json = take(10, n)
            readOffset += 10 + n
            if magic == Data("ITB3OK".utf8) {
                accepted = true
                emit(.accepted((try? JSONDecoder().decode(Accept.self, from: json)) ?? Accept()))
                sendFrame(.keyframe, Data())
                startPing()
            } else if magic == Data("ITB3ER".utf8) {
                let r = try? JSONDecoder().decode(Reject.self, from: json)
                let code = r?.code ?? "INTERNAL"
                let msg = (r?.message?.isEmpty == false ? r?.message : nil) ?? Self.message(for: code)
                finished = true
                teardown()
                emit(.rejected(code: code, message: msg))
                return
            } else {
                finish("PC 프로그램 버전이 맞지 않습니다.\nPC 프로그램을 v2.0 이상으로 업데이트해 주세요.")
                return
            }
        }

        while !finished, available >= 5 {
            let type = byte(0)
            let n = u32(1)
            guard (0x01 ... 0x04).contains(type) else { finish("PC에서 알 수 없는 데이터를 받았습니다."); return }
            guard n <= Self.maxServerPayload else { finish("PC에서 너무 큰 데이터를 받았습니다."); return }
            guard available >= 5 + n else { break }
            let payload = take(5, n)
            readOffset += 5 + n
            switch type {
            case FrameType.hevc.rawValue: emit(.hevc(payload))
            case FrameType.still.rawValue: emit(.still(payload))
            case FrameType.status.rawValue:
                if let s = try? JSONDecoder().decode(Status.self, from: payload) { emit(.status(s)) }
            default: emit(.pong)
            }
        }

        if readOffset == buffer.count {
            buffer.removeAll(keepingCapacity: true)
            readOffset = 0
        } else if readOffset > 4 << 20 {
            buffer.removeSubrange(buffer.startIndex ..< buffer.startIndex + readOffset)
            readOffset = 0
        }
    }

    /// Korean fallback when the PC sends no message (ITB3_SPEC §2 codes).
    static func message(for code: String) -> String {
        switch code {
        case "BAD_REQUEST": return "요청 형식이 올바르지 않습니다. 앱을 최신 버전으로 업데이트해 주세요."
        case "UNAUTHORIZED": return "로그인이 만료되었습니다. 다시 로그인해 주세요."
        case "ACCOUNT_MISMATCH": return "PC 프로그램과 다른 계정입니다. PC와 같은 계정으로 로그인해 주세요."
        case "ACCOUNT_BLOCKED": return "관리자가 이 계정을 차단했습니다."
        case "SERVER_UNREACHABLE": return "PC가 서버에 연결하지 못했습니다. PC의 인터넷 연결을 확인해 주세요."
        case "UNKNOWN_DEVICE": return "이 PC에 페어링되지 않은 서브폰입니다. PC 프로그램에서 페어링해 주세요."
        case "DEVICE_LIMIT": return "계정에서 허용된 대수를 넘었습니다. 요금제를 확인해 주세요."
        case "BUSY": return "PC에 접속한 사람이 너무 많습니다. 잠시 후 다시 시도해 주세요."
        case "BRIDGE_STOPPED": return "PC 프로그램의 연결이 멈춰 있습니다. PC에서 시작을 눌러 주세요."
        default: return "PC에서 오류가 났습니다. 잠시 후 다시 시도해 주세요."
        }
    }
}

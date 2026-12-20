import SwiftUI
import UIKit

/// One ITB3 session to one sub-iPhone: owns the socket client and the canvas.
@MainActor
final class RemoteSession: ObservableObject {
    enum Phase: Equatable {
        case connecting
        case waiting(String)
        case live
        case failed(String)
    }

    @Published private(set) var phase: Phase = .connecting
    @Published private(set) var deviceName: String
    @Published private(set) var orientation = "portrait"

    let target: RemoteTarget
    let canvas = RemoteCanvasView(frame: .zero)
    private let client = ITB3Client()
    private let token: String
    private var codec = "png"

    init(target: RemoteTarget, token: String) {
        self.target = target
        self.token = token
        self.deviceName = target.deviceName
        let client = self.client
        canvas.onTouch = { phase, x, y in client.sendTouch(phase: phase, x: x, y: y) }
        canvas.video.needsKeyframe = { client.requestKeyframe() }
        client.onEvent = { [weak self] event in
            MainActor.assumeIsolated { self?.handle(event) }
        }
    }

    func connect() {
        phase = .connecting
        canvas.resetPicture()
        client.connect(host: target.host, port: target.port, token: token, deviceId: target.deviceId)
    }

    func disconnect() { client.disconnect() }

    /// App came back to the foreground: ask for a fresh keyframe/screenshot, or reconnect.
    func resume() {
        if case .failed = phase { connect() } else { client.requestKeyframe() }
    }

    func press(_ button: String) { client.sendButton(button) }
    func sendText(_ text: String) { client.sendText(text) }

    private func handle(_ event: ITB3Client.Event) {
        switch event {
        case let .accepted(a):
            if let n = a.deviceName, !n.isEmpty { deviceName = n }
            if let w = a.width, let h = a.height, w > 0, h > 0 { canvas.contentSize = CGSize(width: w, height: h) }
            if let c = a.codec { codec = c }
            if let o = a.orientation { orientation = o }
            phase = .waiting("화면을 불러오는 중…")
        case let .hevc(data):
            if canvas.enqueueVideo(data) { phase = .live }
        case let .still(data):
            guard let image = UIImage(data: data) else { return }
            let videoFresh = codec == "hevc" && CACurrentMediaTime() - canvas.lastVideoAt < 1.5
            canvas.showStill(image, preferVideo: videoFresh)
            phase = .live
        case let .status(s):
            if let c = s.codec {
                if c == "hevc", codec != "hevc" { client.requestKeyframe() }
                codec = c
            }
            if let o = s.orientation { orientation = o }
            if let w = s.width, let h = s.height, w > 0, h > 0, codec != "hevc" || canvas.video.videoSize == .zero {
                canvas.contentSize = CGSize(width: w, height: h)
            }
            switch s.state {
            case "offline":
                phase = .waiting(s.message ?? "서브폰이 오프라인입니다.\n서브폰 잠금을 풀고 PC 연결을 확인해 주세요.")
            case "connecting":
                if phase != .live { phase = .waiting(s.message ?? "PC가 서브폰에 연결하는 중…") }
            default:
                if case .waiting = phase, canvas.lastVideoAt > 0 { phase = .live }
            }
        case .pong:
            break
        case let .rejected(_, message):
            phase = .failed(message)
        case let .closed(message):
            phase = .failed(message)
        }
    }
}

import AVFoundation
import SwiftUI
import UIKit

/// Full-screen remote picture: HEVC layer over a still-image view, both fitted to the image aspect.
/// Single-finger touches are normalized to 0…65535 over the rendered image rect (ITB3 0x10).
final class RemoteCanvasView: UIView {
    let video = HEVCRenderer()
    private let imageView = UIImageView()
    private let videoHost = UIView()
    private var activeTouch: UITouch?
    private(set) var lastVideoAt: CFTimeInterval = 0

    /// phase, x, y
    var onTouch: ((Int, Int, Int) -> Void)?

    var contentSize: CGSize = .zero {
        didSet { if contentSize != oldValue { setNeedsLayout() } }
    }

    override init(frame: CGRect) {
        super.init(frame: frame)
        backgroundColor = .black
        isMultipleTouchEnabled = false
        imageView.contentMode = .scaleToFill
        imageView.isUserInteractionEnabled = false
        videoHost.isUserInteractionEnabled = false
        videoHost.isHidden = true
        videoHost.layer.addSublayer(video.layer)
        addSubview(imageView)
        addSubview(videoHost)
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    var displayRect: CGRect {
        var size = contentSize
        if size.width <= 0 || size.height <= 0 { size = imageView.image?.size ?? .zero }
        guard size.width > 0, size.height > 0, bounds.width > 0, bounds.height > 0 else { return bounds }
        return AVMakeRect(aspectRatio: size, insideRect: bounds)
    }

    override func layoutSubviews() {
        super.layoutSubviews()
        let r = displayRect
        imageView.frame = r
        videoHost.frame = r
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        video.layer.frame = videoHost.bounds
        CATransaction.commit()
    }

    func enqueueVideo(_ annexB: Data) -> Bool {
        guard video.enqueue(annexB: annexB) else { return false }
        lastVideoAt = CACurrentMediaTime()
        if video.videoSize.width > 0 { contentSize = video.videoSize }
        if videoHost.isHidden { videoHost.isHidden = false }
        return true
    }

    func showStill(_ image: UIImage, preferVideo: Bool) {
        imageView.image = image
        if preferVideo, !videoHost.isHidden { return } // keep live video on top; still stays underneath
        videoHost.isHidden = true
        contentSize = CGSize(width: image.size.width * image.scale, height: image.size.height * image.scale)
        setNeedsLayout()
    }

    func resetPicture() {
        video.reset()
        videoHost.isHidden = true
        lastVideoAt = 0
    }

    // MARK: Touch

    override func touchesBegan(_ touches: Set<UITouch>, with event: UIEvent?) {
        guard activeTouch == nil, let t = touches.first else { return }
        activeTouch = t
        send(0, t)
    }

    override func touchesMoved(_ touches: Set<UITouch>, with event: UIEvent?) {
        guard let t = activeTouch, touches.contains(t) else { return }
        send(1, t)
    }

    override func touchesEnded(_ touches: Set<UITouch>, with event: UIEvent?) {
        guard let t = activeTouch, touches.contains(t) else { return }
        send(2, t)
        activeTouch = nil
    }

    override func touchesCancelled(_ touches: Set<UITouch>, with event: UIEvent?) {
        guard let t = activeTouch, touches.contains(t) else { return }
        send(3, t)
        activeTouch = nil
    }

    private func send(_ phase: Int, _ touch: UITouch) {
        let r = displayRect
        guard r.width > 0, r.height > 0 else { return }
        let p = touch.location(in: self)
        let nx = min(max((p.x - r.minX) / r.width, 0), 1)
        let ny = min(max((p.y - r.minY) / r.height, 0), 1)
        onTouch?(phase, Int((nx * 65535).rounded()), Int((ny * 65535).rounded()))
    }
}

struct RemoteCanvas: UIViewRepresentable {
    let canvas: RemoteCanvasView
    func makeUIView(context: Context) -> RemoteCanvasView { canvas }
    func updateUIView(_ uiView: RemoteCanvasView, context: Context) {}
}

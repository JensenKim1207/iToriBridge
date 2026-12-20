import SwiftUI
import UIKit

/// Edge-to-edge remote screen with one 36 pt draggable floating menu button.
struct ITB3RemoteView: View {
    @StateObject private var session: RemoteSession
    @Environment(\.dismiss) private var dismiss
    @Environment(\.scenePhase) private var scenePhase
    @State private var showMenu = false
    @State private var showKeyboard = false
    @State private var typed = ""
    @State private var buttonPosition: CGPoint?
    @GestureState private var dragOffset: CGSize = .zero

    init(target: RemoteTarget, token: String) {
        _session = StateObject(wrappedValue: RemoteSession(target: target, token: token))
    }

    var body: some View {
        GeometryReader { geo in
            ZStack {
                Color.black
                RemoteCanvas(canvas: session.canvas)
                statusOverlay
                floatingButton(in: geo.size)
            }
        }
        .ignoresSafeArea()
        .statusBarHidden(true)
        .persistentSystemOverlays(.hidden)
        .onAppear {
            UIApplication.shared.isIdleTimerDisabled = true
            session.connect()
        }
        .onDisappear {
            UIApplication.shared.isIdleTimerDisabled = false
            session.disconnect()
        }
        .onChange(of: scenePhase) { _, phase in
            if phase == .active { session.resume() }
        }
        .sheet(isPresented: $showMenu) {
            ControlSheet(deviceName: session.deviceName) { action in
                showMenu = false
                switch action {
                case .button(let name): session.press(name)
                case .keyboard:
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.35) { showKeyboard = true }
                case .disconnect:
                    session.disconnect()
                    dismiss()
                }
            }
            .presentationDetents([.height(300)])
            .presentationDragIndicator(.visible)
        }
        .alert("키보드 입력", isPresented: $showKeyboard) {
            TextField("보낼 글자", text: $typed)
                .textInputAutocapitalization(.never)
                .autocorrectionDisabled()
            Button("보내기") { session.sendText(typed); typed = "" }
            Button("보내고 엔터") { session.sendText(typed + "\n"); typed = "" }
            Button("취소", role: .cancel) { typed = "" }
        } message: {
            Text("영문·숫자·기호만 보낼 수 있습니다.\n한글은 서브폰 화면의 키보드를 눌러 입력해 주세요.")
        }
    }

    // MARK: Overlay

    @ViewBuilder
    private var statusOverlay: some View {
        switch session.phase {
        case .live:
            EmptyView()
        case .connecting:
            StatusCard(title: session.deviceName, message: "연결하는 중…", spinner: true)
                .allowsHitTesting(false)
        case let .waiting(message):
            StatusCard(title: session.deviceName, message: message, spinner: true)
                .allowsHitTesting(false)
        case let .failed(message):
            VStack(spacing: 14) {
                Image(systemName: "exclamationmark.triangle.fill")
                    .font(.system(size: 28))
                    .foregroundStyle(.yellow)
                Text(session.deviceName).font(.headline).foregroundStyle(.white)
                Text(message)
                    .font(.subheadline)
                    .foregroundStyle(.white.opacity(0.85))
                    .multilineTextAlignment(.center)
                HStack(spacing: 10) {
                    Button("닫기") { dismiss() }
                        .buttonStyle(.bordered)
                        .tint(.white)
                    Button("다시 연결") { session.connect() }
                        .buttonStyle(.borderedProminent)
                        .tint(Theme.accent)
                }
                .padding(.top, 4)
            }
            .padding(24)
            .frame(maxWidth: 320)
            .background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Color.black.opacity(0.72)))
        }
    }

    // MARK: Floating button

    private func floatingButton(in size: CGSize) -> some View {
        let base = buttonPosition ?? CGPoint(x: size.width - 30, y: size.height * 0.42)
        let point = clamp(CGPoint(x: base.x + dragOffset.width, y: base.y + dragOffset.height), in: size)
        return Image(systemName: "line.3.horizontal")
            .font(.system(size: 15, weight: .semibold))
            .foregroundStyle(.white.opacity(0.95))
            .frame(width: 36, height: 36)
            .background(Circle().fill(Color.black.opacity(0.38)))
            .overlay(Circle().stroke(Color.white.opacity(0.45), lineWidth: 1))
            .contentShape(Circle())
            .gesture(
                DragGesture(minimumDistance: 4)
                    .updating($dragOffset) { value, state, _ in state = value.translation }
                    .onEnded { value in
                        buttonPosition = clamp(CGPoint(x: base.x + value.translation.width, y: base.y + value.translation.height), in: size)
                    }
            )
            .onTapGesture { showMenu = true }
            .accessibilityLabel("메뉴")
            .position(point)
    }

    private func clamp(_ p: CGPoint, in size: CGSize) -> CGPoint {
        CGPoint(x: min(max(p.x, 24), max(size.width - 24, 24)),
                y: min(max(p.y, 44), max(size.height - 44, 44)))
    }
}

private struct StatusCard: View {
    let title: String
    let message: String
    let spinner: Bool

    var body: some View {
        VStack(spacing: 12) {
            if spinner { ProgressView().tint(.white) }
            Text(title).font(.headline).foregroundStyle(.white)
            Text(message)
                .font(.subheadline)
                .foregroundStyle(.white.opacity(0.85))
                .multilineTextAlignment(.center)
        }
        .padding(22)
        .frame(maxWidth: 300)
        .background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Color.black.opacity(0.6)))
    }
}

/// Compact Korean control sheet opened from the floating button.
struct ControlSheet: View {
    enum Action {
        case button(String)
        case keyboard
        case disconnect
    }

    let deviceName: String
    let onAction: (Action) -> Void

    private struct Item: Identifiable {
        let id: String
        let title: String
        let icon: String
        let action: Action
        var destructive = false
    }

    private var items: [Item] {
        [
            Item(id: "back", title: "뒤로", icon: "chevron.backward", action: .button("back")),
            Item(id: "home", title: "홈", icon: "house", action: .button("home")),
            Item(id: "lock", title: "잠금", icon: "lock", action: .button("lock")),
            Item(id: "volUp", title: "소리 크게", icon: "speaker.wave.3", action: .button("volUp")),
            Item(id: "volDown", title: "소리 작게", icon: "speaker.wave.1", action: .button("volDown")),
            Item(id: "rotate", title: "회전", icon: "rotate.right", action: .button("rotate")),
            Item(id: "keyboard", title: "키보드 입력", icon: "keyboard", action: .keyboard),
            Item(id: "disconnect", title: "연결 끊기", icon: "xmark.circle", action: .disconnect, destructive: true),
        ]
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(deviceName)
                .font(.subheadline.weight(.semibold))
                .foregroundStyle(Theme.inkSecondary)
                .padding(.horizontal, 4)
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 4), spacing: 10) {
                ForEach(items) { item in
                    Button { onAction(item.action) } label: {
                        VStack(spacing: 6) {
                            Image(systemName: item.icon).font(.system(size: 20, weight: .medium))
                            Text(item.title).font(.caption).lineLimit(1).minimumScaleFactor(0.8)
                        }
                        .frame(maxWidth: .infinity, minHeight: 68)
                        .foregroundStyle(item.destructive ? Theme.negative : Theme.ink)
                        .background(RoundedRectangle(cornerRadius: 12, style: .continuous).fill(Color(.secondarySystemBackground)))
                    }
                    .buttonStyle(.plain)
                }
            }
        }
        .padding(.horizontal, 18)
        .padding(.top, 22)
        .frame(maxHeight: .infinity, alignment: .top)
    }
}

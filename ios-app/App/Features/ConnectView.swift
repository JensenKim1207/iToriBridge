import SwiftUI

/// v2.0 main screen: PCs signed in with this account and their paired sub-iPhones. One tap opens the remote view.
@MainActor
final class BridgeListModel: ObservableObject {
    @Published private(set) var bridges: [Bridge] = []
    @Published private(set) var loaded = false
    @Published private(set) var error: String?

    func refresh(_ auth: AuthService) async {
        switch await auth.fetchBridges() {
        case let .success(list):
            bridges = list
            error = nil
        case let .failure(f):
            if f != .unauthorized { error = f.message }
        }
        loaded = true
    }
}

struct ConnectView: View {
    @EnvironmentObject private var auth: AuthService
    @StateObject private var model = BridgeListModel()
    @State private var target: RemoteTarget?
    @State private var showManual = false

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    HStack {
                        Text("PC에서 페어링된 내 아이폰")
                            .font(.footnote)
                            .foregroundStyle(Theme.inkSecondary)
                        Spacer()
                        if let badge = auth.planBadge { PlanBadge(text: badge, trial: auth.plan == "trial") }
                    }
                    .padding(.horizontal, 4)

                    if let error = model.error {
                        Text(error)
                            .font(.footnote)
                            .foregroundStyle(Theme.negative)
                            .padding(.horizontal, 4)
                    }

                    if !model.loaded {
                        HStack { Spacer(); ProgressView(); Spacer() }.padding(.vertical, 40)
                    } else if model.bridges.isEmpty {
                        EmptyBridgesCard()
                    } else {
                        ForEach(model.bridges) { bridge in
                            BridgeCard(bridge: bridge) { device, index in
                                open(bridge, device, index)
                            }
                        }
                    }

                    InfoBox()

                    Button { showManual = true } label: {
                        HStack {
                            Text("고급 · 직접 주소 입력").font(.subheadline)
                            Spacer()
                            Image(systemName: "chevron.right").font(.footnote)
                        }
                        .foregroundStyle(Theme.inkSecondary)
                        .padding(.horizontal, 6)
                        .padding(.vertical, 10)
                    }
                    .buttonStyle(.plain)

                    Text("서브폰 추가·페어링은 PC 프로그램에서 진행해 주세요.")
                        .font(.caption)
                        .foregroundStyle(Theme.inkSecondary.opacity(0.8))
                        .frame(maxWidth: .infinity)
                        .padding(.top, 6)
                }
                .padding(16)
            }
            .background(Theme.background.ignoresSafeArea())
            .navigationTitle("연결")
            .refreshable { await model.refresh(auth) }
            .task {
                while !Task.isCancelled {
                    await model.refresh(auth)
                    try? await Task.sleep(for: .seconds(10))
                }
            }
        }
        .fullScreenCover(item: $target) { t in
            ITB3RemoteView(target: t, token: auth.token ?? "")
        }
        .sheet(isPresented: $showManual) {
            ManualConnectSheet { t in
                showManual = false
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.35) { target = t }
            }
        }
    }

    private func open(_ bridge: Bridge, _ device: BridgeDevice, _ index: Int) {
        target = RemoteTarget(host: bridge.host, port: bridge.streamPort, deviceId: device.deviceId,
                              deviceName: device.displayName(index: index))
    }
}

extension BridgeDevice {
    func displayName(index: Int) -> String {
        if let n = name, !n.isEmpty { return n }
        if let m = model, !m.isEmpty { return m }
        return "서브폰 \(index + 1)"
    }
}

private struct PlanBadge: View {
    let text: String
    let trial: Bool
    var body: some View {
        Text(text)
            .font(.caption.weight(.semibold))
            .foregroundStyle(trial ? Color(hex: 0xB45309) : Theme.accent)
            .padding(.horizontal, 9)
            .padding(.vertical, 4)
            .background(Capsule().fill(trial ? Color(hex: 0xFEF3C7) : Theme.accentSoft))
    }
}

private struct BridgeCard: View {
    let bridge: Bridge
    let onOpen: (BridgeDevice, Int) -> Void

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 12) {
                ZStack {
                    RoundedRectangle(cornerRadius: 6, style: .continuous).fill(Theme.deviceDark)
                    Image(systemName: "desktopcomputer").font(.system(size: 16)).foregroundStyle(.white)
                }
                .frame(width: 36, height: 30)
                VStack(alignment: .leading, spacing: 3) {
                    Text(bridge.pcName).font(.headline).foregroundStyle(Theme.ink)
                    HStack(spacing: 5) {
                        Circle().fill(bridge.isOnline ? Theme.positive : Theme.inkSecondary).frame(width: 7, height: 7)
                        Text(bridge.isOnline
                             ? "온라인 · \(bridge.networkLabel) · \(bridge.host):\(bridge.streamPort)"
                             : "오프라인 · PC 프로그램이 꺼져 있습니다")
                            .font(.caption)
                            .foregroundStyle(bridge.isOnline ? Theme.positive : Theme.inkSecondary)
                            .lineLimit(1)
                            .minimumScaleFactor(0.8)
                    }
                }
                Spacer()
            }
            .padding(14)

            let devices = bridge.devices ?? []
            if devices.isEmpty {
                Divider()
                Text("이 PC에 페어링된 서브폰이 없습니다.")
                    .font(.footnote)
                    .foregroundStyle(Theme.inkSecondary)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(14)
            }
            ForEach(Array(devices.enumerated()), id: \.element.deviceId) { index, device in
                Divider().padding(.leading, 14)
                DeviceRow(index: index, device: device, available: bridge.isOnline && device.online == true) {
                    onOpen(device, index)
                }
            }
        }
        .background(RoundedRectangle(cornerRadius: Theme.corner, style: .continuous).fill(Theme.surface))
    }
}

private struct DeviceRow: View {
    let index: Int
    let device: BridgeDevice
    let available: Bool
    let onOpen: () -> Void

    var body: some View {
        Button(action: onOpen) {
            HStack(spacing: 12) {
                Text("\(index + 1).")
                    .font(.subheadline.weight(.semibold))
                    .foregroundStyle(Theme.inkSecondary)
                    .frame(width: 20, alignment: .trailing)
                RoundedRectangle(cornerRadius: 4, style: .continuous)
                    .fill(Theme.deviceDark)
                    .frame(width: 20, height: 34)
                VStack(alignment: .leading, spacing: 3) {
                    Text(device.displayName(index: index))
                        .font(.body.weight(.semibold))
                        .foregroundStyle(Theme.ink)
                        .lineLimit(1)
                    HStack(spacing: 5) {
                        Circle().fill(available ? Theme.positive : Theme.inkSecondary).frame(width: 7, height: 7)
                        Text(available ? "연결 가능" : "오프라인")
                            .font(.caption)
                            .foregroundStyle(available ? Theme.positive : Theme.inkSecondary)
                        if let m = device.model, !m.isEmpty, m != device.name {
                            Text("· \(m)").font(.caption).foregroundStyle(Theme.inkSecondary).lineLimit(1)
                        }
                    }
                }
                Spacer()
                Text("접속")
                    .font(.subheadline.weight(.semibold))
                    .foregroundStyle(.white)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 8)
                    .background(RoundedRectangle(cornerRadius: 8, style: .continuous)
                        .fill(available ? Theme.accent : Theme.inkSecondary.opacity(0.35)))
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 12)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .disabled(!available)
    }
}

private struct EmptyBridgesCard: View {
    var body: some View {
        VStack(spacing: 8) {
            Image(systemName: "desktopcomputer").font(.system(size: 28)).foregroundStyle(Theme.inkSecondary)
            Text("아직 연결된 PC가 없습니다").font(.headline).foregroundStyle(Theme.ink)
            Text("PC 프로그램에 같은 계정으로 로그인하면\n여기에 자동으로 나타납니다.")
                .font(.footnote)
                .foregroundStyle(Theme.inkSecondary)
                .multilineTextAlignment(.center)
        }
        .frame(maxWidth: .infinity)
        .padding(.vertical, 28)
        .background(RoundedRectangle(cornerRadius: Theme.corner, style: .continuous).fill(Theme.surface))
    }
}

private struct InfoBox: View {
    var body: some View {
        (Text("메인폰에서는 ") + Text("페어링이 필요 없습니다.").bold()
            + Text("\n같은 계정으로 로그인하면 PC에서 페어링한 아이폰이 자동으로 보입니다."))
            .font(.footnote)
            .foregroundStyle(Color(hex: 0x1E3A8A))
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(14)
            .background(RoundedRectangle(cornerRadius: Theme.corner, style: .continuous).fill(Theme.accentSoft))
            .overlay(RoundedRectangle(cornerRadius: Theme.corner, style: .continuous).stroke(Theme.accentBorder, lineWidth: 1))
    }
}

/// Advanced: type the PC address and sub-iPhone id by hand.
private struct ManualConnectSheet: View {
    let onConnect: (RemoteTarget) -> Void
    @Environment(\.dismiss) private var dismiss
    @AppStorage("manual.host") private var host = ""
    @AppStorage("manual.port") private var port = "49152"
    @AppStorage("manual.deviceId") private var deviceId = ""

    private var valid: Bool {
        !host.trimmingCharacters(in: .whitespaces).isEmpty
            && UInt16(port) != nil
            && deviceId.range(of: "^[A-Za-z0-9._:-]{1,128}$", options: .regularExpression) != nil
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    TextField("PC 주소 (예: 100.x.x.x)", text: $host)
                        .keyboardType(.URL)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                    TextField("포트", text: $port).keyboardType(.numberPad)
                    TextField("서브폰 기기 ID", text: $deviceId)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                } footer: {
                    Text("보통은 필요 없습니다. PC 목록이 보이지 않을 때만 PC 프로그램에 표시된 주소와 기기 ID를 입력해 주세요.")
                }
            }
            .navigationTitle("직접 주소 입력")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("닫기") { dismiss() } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("접속") {
                        onConnect(RemoteTarget(host: host.trimmingCharacters(in: .whitespaces), port: UInt16(port) ?? 49152,
                                               deviceId: deviceId, deviceName: "서브폰"))
                    }
                    .disabled(!valid)
                }
            }
        }
    }
}

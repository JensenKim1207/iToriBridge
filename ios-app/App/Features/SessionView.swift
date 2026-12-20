import SwiftUI

struct SessionView: View {
    @EnvironmentObject private var auth: AuthService
    @State private var confirmSignOut = false

    var body: some View {
        NavigationStack {
            List {
                Section("계정") {
                    LabeledContent("이메일", value: auth.session?.email ?? "-")
                    LabeledContent("요금제", value: auth.planBadge ?? "확인 중…")
                    LabeledContent("누적 사용 시간", value: Self.duration(auth.totalSeconds))
                }
                Section("앱 정보") {
                    LabeledContent("버전", value: "\(AppInfo.version) (\(AppInfo.build))")
                    LabeledContent("서버", value: "itoribridge.vercel.app")
                }
                Section {
                    Button("로그아웃", role: .destructive) { confirmSignOut = true }
                }
            }
            .navigationTitle("세션")
            .refreshable { await auth.refreshMe() }
            .confirmationDialog("로그아웃할까요?", isPresented: $confirmSignOut, titleVisibility: .visible) {
                Button("로그아웃", role: .destructive) { auth.signOut() }
                Button("취소", role: .cancel) {}
            }
        }
    }

    static func duration(_ seconds: Int) -> String {
        let h = seconds / 3600
        let m = (seconds % 3600) / 60
        return h > 0 ? "\(h)시간 \(m)분" : "\(m)분"
    }
}

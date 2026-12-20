import SwiftUI

struct GuideView: View {
    private let steps: [(String, String)] = [
        ("1. PC 프로그램 켜기", "PC(윈도우)에서 iToriBridge v2.0을 켜고 같은 계정으로 로그인합니다."),
        ("2. 서브폰 페어링", "서브폰 추가·페어링은 PC 프로그램에서 진행합니다. 메인폰에서는 할 일이 없습니다."),
        ("3. 접속", "「연결」 탭에서 서브폰의 「접속」을 한 번 누르면 바로 화면이 열립니다."),
        ("4. 조작", "화면을 그대로 누르고 끌면 서브폰이 움직입니다. 오른쪽의 작은 ≡ 버튼을 누르면 뒤로·홈·잠금·소리·회전·키보드 메뉴가 열립니다. 버튼은 끌어서 옮길 수 있습니다."),
        ("5. 밖에서 쓰기", "LTE에서는 PC와 메인폰을 같은 Tailscale에 연결해 주세요. 회사 와이파이에서는 그대로 됩니다."),
    ]

    var body: some View {
        NavigationStack {
            List {
                ForEach(steps, id: \.0) { step in
                    VStack(alignment: .leading, spacing: 6) {
                        Text(step.0).font(.headline)
                        Text(step.1).font(.subheadline).foregroundStyle(Theme.inkSecondary)
                    }
                    .padding(.vertical, 4)
                }
                Section {
                    Text("화면이 멈추면 ≡ 메뉴에서 「연결 끊기」 후 다시 접속해 주세요. 서브폰은 잠금이 풀려 있어야 합니다.")
                        .font(.footnote)
                        .foregroundStyle(Theme.inkSecondary)
                }
            }
            .navigationTitle("안내")
        }
    }
}

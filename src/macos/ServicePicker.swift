import SwiftUI

struct ServicePicker: View {
    @ObservedObject var store: Store
    @Environment(\.colorScheme) private var scheme
    @ViewState private var hovered: Service?

    var body: some View {
        HStack(spacing: 3) {
            ForEach(Service.allCases) { service in
                let selected = service == store.selected
                let pinned = !store.firstLaunch && service == store.menuSource
                let source = service == .antigravity ? [service.title, store.activeGroup?.1.limitName].compactMap { $0 }.joined(separator: " · ") : service.title
                let state = store.states[service]
                let amount = MenuBarDisplay.remaining.text(window: store.mainWindow(for: service), now: store.now)
                Button {
                    store.select(service)
                } label: {
                    HStack(spacing: 6) {
                        if pinned {
                            Image(systemName: "pin.fill").font(.system(size: 10))
                                .foregroundStyle(Color.accentColor)
                        }
                        Text(service.title).font(.callout.weight(.medium))
                            .foregroundStyle(selected || hovered == service ? Color.panelText : Color.secondary)
                        if !store.firstLaunch {
                            if state?.error != nil {
                                Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.orange)
                            } else if let amount {
                                Text(amount).monospacedDigit().foregroundStyle(.secondary)
                            } else if state?.loading == true {
                                ProgressView().controlSize(.mini)
                            }
                        }
                    }
                    .lineLimit(1).frame(maxWidth: .infinity).frame(height: 28)
                    .contentShape(Rectangle())
                    .background {
                        if selected {
                            RoundedRectangle(cornerRadius: 7)
                                .fill(Color.white.opacity(scheme == .light ? 0.95 : 0.16))
                                .shadow(color: .black.opacity(0.10), radius: 1.5, y: 1)
                        } else if hovered == service {
                            RoundedRectangle(cornerRadius: 7).fill(Color.primary.opacity(0.04))
                        }
                    }
                }
                .buttonStyle(.plain)
                .contextMenu {
                    if !store.firstLaunch {
                        Button("在菜单栏显示 \(service.title)") { store.menuSource = service }.disabled(pinned)
                    }
                }
                .onHover { over in hovered = over ? service : nil }
                .accessibilityAddTraits(selected ? .isSelected : [])
                .help(pinned ? "菜单栏正在显示 \(source)，可在设置中更改来源" : "查看 \(source)")
            }
        }.font(.caption).padding(3)
            .background(Color.primary.opacity(0.065), in: RoundedRectangle(cornerRadius: 10))
    }
}

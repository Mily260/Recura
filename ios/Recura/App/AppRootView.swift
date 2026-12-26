import SwiftUI

enum RecuraTab: String, CaseIterable, Identifiable, Hashable {
    case dashboard
    case subscriptions
    case calendar
    case settings

    var id: String { rawValue }

    var titleKey: LocalizedStringKey {
        switch self {
        case .dashboard: "nav_dashboard"
        case .subscriptions: "nav_subscriptions"
        case .calendar: "nav_calendar"
        case .settings: "nav_settings"
        }
    }

    var systemImage: String {
        switch self {
        case .dashboard: "chart.bar.doc.horizontal"
        case .subscriptions: "rectangle.stack"
        case .calendar: "calendar"
        case .settings: "gearshape"
        }
    }
}

struct AppRootView: View {
    @Binding var themeMode: ThemeMode
    @Binding var privacyMode: Bool
    @State private var selectedTab: RecuraTab = .dashboard

    var body: some View {
        TabView(selection: $selectedTab) {
            Tab(value: RecuraTab.dashboard) {
                NavigationStack {
                    DashboardShellView(privacyMode: privacyMode)
                        .ledgerToolbar(privacyMode: $privacyMode, showAddButton: true)
                }
            } label: {
                Label(RecuraTab.dashboard.titleKey, systemImage: RecuraTab.dashboard.systemImage)
            }

            Tab(value: RecuraTab.subscriptions) {
                NavigationStack {
                    LedgerPlaceholderView(
                        titleKey: "nav_subscriptions",
                        bodyKey: "subscriptions_empty_body"
                    )
                    .ledgerToolbar(privacyMode: $privacyMode, showAddButton: true)
                }
            } label: {
                Label(RecuraTab.subscriptions.titleKey, systemImage: RecuraTab.subscriptions.systemImage)
            }

            Tab(value: RecuraTab.calendar) {
                NavigationStack {
                    LedgerPlaceholderView(
                        titleKey: "nav_calendar",
                        bodyKey: "calendar_empty_body"
                    )
                    .ledgerToolbar(privacyMode: $privacyMode, showAddButton: false)
                }
            } label: {
                Label(RecuraTab.calendar.titleKey, systemImage: RecuraTab.calendar.systemImage)
            }

            Tab(value: RecuraTab.settings) {
                NavigationStack {
                    SettingsShellView(themeMode: $themeMode, privacyMode: $privacyMode)
                }
            } label: {
                Label(RecuraTab.settings.titleKey, systemImage: RecuraTab.settings.systemImage)
            }
        }
        .recuraTabBarMinimizeOnScroll()
    }
}

private extension View {
    func ledgerToolbar(privacyMode: Binding<Bool>, showAddButton: Bool) -> some View {
        toolbar {
            ToolbarItem(placement: .topBarLeading) {
                HStack(spacing: 8) {
                    RecuraMonogramBadge(size: 26)
                    Text("app_name")
                        .font(RecuraTypography.brandTitle)
                        .foregroundStyle(RecuraColors.text)
                }
            }

            ToolbarItemGroup(placement: .topBarTrailing) {
                Button {
                    privacyMode.wrappedValue.toggle()
                } label: {
                    Image(systemName: privacyMode.wrappedValue ? "eye.slash" : "eye")
                }
                .accessibilityLabel(
                    Text(privacyMode.wrappedValue ? "action_privacy_mode_show" : "action_privacy_mode_hide")
                )

                if showAddButton {
                    // shortcut: add-subscription sheet wires in Step 9.4; disabled in Step 9.1 shell.
                    Button {} label: {
                        Image(systemName: "plus")
                    }
                    .disabled(true)
                    .accessibilityLabel(Text("action_add_subscription"))
                }
            }
        }
    }
}

private struct DashboardShellView: View {
    let privacyMode: Bool

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 20) {
                VStack(alignment: .leading, spacing: 6) {
                    Text("dashboard_monthly_label")
                        .font(RecuraTypography.sectionHeader)
                        .foregroundStyle(RecuraColors.textSecondary)
                        .textCase(.uppercase)

                    MaskedMoneyText(
                        formattedAmount: "—",
                        isPrivate: privacyMode,
                        font: RecuraTypography.heroAmount
                    )

                    StatusPill(text: "shell_connect_pending_badge", tone: .accent)
                }

                HairlineDivider()

                Text("shell_dashboard_body")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(20)
        }
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationBarTitleDisplayMode(.inline)
    }
}

private struct LedgerPlaceholderView: View {
    let titleKey: LocalizedStringKey
    let bodyKey: LocalizedStringKey

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                Text(titleKey)
                    .font(RecuraTypography.screenTitle)
                    .foregroundStyle(RecuraColors.text)

                HairlineDivider()

                Text(bodyKey)
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(20)
        }
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationBarTitleDisplayMode(.inline)
    }
}

private struct SettingsShellView: View {
    @Binding var themeMode: ThemeMode
    @Binding var privacyMode: Bool

    var body: some View {
        List {
            Section("settings_appearance_section") {
                Picker("settings_theme_label", selection: $themeMode) {
                    ForEach(ThemeMode.allCases) { mode in
                        Text(mode.localizationKey).tag(mode)
                    }
                }
                .pickerStyle(.segmented)

                Toggle("settings_privacy_mode_title", isOn: $privacyMode)
            }
            .listRowBackground(RecuraColors.surface)

            Section("settings_account_section") {
                Text("shell_settings_next_steps")
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.textSecondary)
            }
            .listRowBackground(RecuraColors.surface)
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("nav_settings")
    }
}

#Preview("Warm Ledger Light") {
    AppRootView(themeMode: .constant(.light), privacyMode: .constant(false))
        .tint(RecuraColors.accent)
        .preferredColorScheme(.light)
}

#Preview("Warm Ledger Dark") {
    AppRootView(themeMode: .constant(.dark), privacyMode: .constant(false))
        .tint(RecuraColors.accent)
        .preferredColorScheme(.dark)
}

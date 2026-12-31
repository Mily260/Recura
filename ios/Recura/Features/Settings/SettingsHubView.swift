import SwiftUI

enum SettingsDestination: String, CaseIterable, Hashable, Sendable {
    case profile
    case budgets
    case categories
    case paymentMethods
    case notifications
    case apiTokens
    case oidcAdmin
    case dataPortability
}

struct SettingsDetailRouterView: View {
    let destination: SettingsDestination
    let user: UserProfileDTO
    let serverConfig: ServerConfig
    let ledgerStore: LedgerStore
    let settingsStore: SettingsStore
    var privacyMode: Bool = false
    let onUserUpdated: (UserProfileDTO) -> Void

    var body: some View {
        switch destination {
        case .profile:
            ProfileSettingsView(
                user: user,
                store: settingsStore,
                onUserUpdated: onUserUpdated
            )
        case .budgets:
            BudgetsSettingsView(
                ledgerStore: ledgerStore,
                settingsStore: settingsStore,
                baseCurrencyFallback: user.baseCurrency,
                privacyMode: privacyMode
            )
        case .categories:
            CategoriesSettingsView(ledgerStore: ledgerStore, settingsStore: settingsStore)
        case .paymentMethods:
            PaymentMethodsSettingsView(ledgerStore: ledgerStore, settingsStore: settingsStore)
        case .notifications:
            NotificationsSettingsView(store: settingsStore)
        case .apiTokens:
            ApiTokensSettingsView(store: settingsStore)
        case .oidcAdmin:
            OidcAdminSettingsView(serverUrl: serverConfig.baseUrl, store: settingsStore)
        case .dataPortability:
            DataPortabilityView(store: settingsStore)
        }
    }
}

struct SettingsHubView: View {
    let user: UserProfileDTO
    let serverConfig: ServerConfig
    let ledgerStore: LedgerStore
    let settingsStore: SettingsStore
    @Binding var themeMode: ThemeMode
    @Binding var privacyMode: Bool
    let biometricAvailable: Bool
    @Binding var biometricLockEnabled: Bool
    @Binding var localRemindersEnabled: Bool
    var isSplitLayout: Bool = false
    var selectedDestination: SettingsDestination? = nil
    var onSelectDestination: ((SettingsDestination) -> Void)? = nil
    let onUserUpdated: (UserProfileDTO) -> Void
    let onSignOut: () -> Void
    let onChangeServer: () -> Void

    @State private var showSignOutConfirm = false

    var body: some View {
        List {
            Section("settings_account_section") {
                VStack(alignment: .leading, spacing: 6) {
                    HStack(spacing: 8) {
                        Text(user.email)
                            .font(.body.weight(.semibold))
                            .foregroundStyle(RecuraColors.text)
                            .lineLimit(1)
                        if user.isAdmin {
                            StatusPill(text: "badge_admin", tone: .accent)
                        }
                    }

                    Text(serverConfig.baseUrl)
                        .font(RecuraTypography.monoTechnical)
                        .foregroundStyle(RecuraColors.textSecondary)
                        .lineLimit(1)
                        .truncationMode(.middle)
                }
                .padding(.vertical, 2)
            }
            .listRowBackground(RecuraColors.surface)

            Section("settings_appearance_section") {
                Picker("settings_theme_label", selection: $themeMode) {
                    ForEach(ThemeMode.allCases) { mode in
                        Text(mode.localizationKey).tag(mode)
                    }
                }
                .pickerStyle(.segmented)

                Toggle("settings_privacy_mode_title", isOn: $privacyMode)
                    .tint(RecuraColors.accent)

                if biometricAvailable {
                    Toggle("settings_biometric_lock_title", isOn: $biometricLockEnabled)
                        .tint(RecuraColors.accent)
                }

                Toggle("settings_local_reminders_title", isOn: $localRemindersEnabled)
                    .tint(RecuraColors.accent)
            }
            .listRowBackground(RecuraColors.surface)

            Section("settings_manage_section") {
                destinationRow(
                    .profile,
                    title: "settings_item_profile",
                    subtitle: "\(user.baseCurrency) · \(user.timezone)",
                    systemImage: "person.crop.circle"
                )
                destinationRow(
                    .budgets,
                    title: "settings_item_budgets",
                    systemImage: "gauge.medium"
                )
                destinationRow(
                    .categories,
                    title: "settings_item_categories",
                    badge: "\(ledgerStore.categories.count)",
                    systemImage: "tag"
                )
                destinationRow(
                    .paymentMethods,
                    title: "settings_item_payment_methods",
                    badge: "\(ledgerStore.paymentMethods.count)",
                    systemImage: "creditcard"
                )
                destinationRow(
                    .notifications,
                    title: "settings_item_notifications",
                    systemImage: "bell.badge"
                )
                destinationRow(
                    .apiTokens,
                    title: "settings_item_api_tokens",
                    systemImage: "key"
                )
                if user.isAdmin {
                    destinationRow(
                        .oidcAdmin,
                        title: "settings_item_oidc_admin",
                        systemImage: "person.badge.shield.checkmark"
                    )
                    VStack(alignment: .leading, spacing: 6) {
                        Text("settings_admin_web_only_title")
                            .font(.subheadline.weight(.medium))
                            .foregroundStyle(RecuraColors.text)
                        Text("settings_admin_web_only_body")
                            .font(.caption)
                            .foregroundStyle(RecuraColors.textSecondary)
                        if let webAdminUrl = URL(
                            string: "\(serverConfig.baseUrl.trimmingCharacters(in: CharacterSet(charactersIn: "/")))/settings"
                        ) {
                            Link(destination: webAdminUrl) {
                                Label("settings_admin_open_web", systemImage: "safari")
                                    .font(.caption.weight(.medium))
                            }
                            .foregroundStyle(RecuraColors.accent)
                            .padding(.top, 2)
                        }
                    }
                    .padding(.vertical, 4)
                    .listRowBackground(RecuraColors.surface)
                }
                destinationRow(
                    .dataPortability,
                    title: "settings_item_data",
                    systemImage: "arrow.up.arrow.down.circle"
                )
            }

            Section {
                Button("action_change_server", action: onChangeServer)
                    .foregroundStyle(RecuraColors.text)
                Button("action_sign_out", role: .destructive) {
                    showSignOutConfirm = true
                }
            }
            .listRowBackground(RecuraColors.surface)
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("nav_settings")
        .alert("confirm_sign_out_title", isPresented: $showSignOutConfirm) {
            Button("action_sign_out", role: .destructive, action: onSignOut)
            Button("action_cancel", role: .cancel) {}
        } message: {
            Text("confirm_sign_out_message")
        }
    }

    @ViewBuilder
    private func destinationRow(
        _ destination: SettingsDestination,
        title: LocalizedStringKey,
        subtitle: String? = nil,
        badge: String? = nil,
        systemImage: String
    ) -> some View {
        let isSelected = isSplitLayout && selectedDestination == destination
        if isSplitLayout {
            Button {
                onSelectDestination?(destination)
            } label: {
                settingsRow(title: title, subtitle: subtitle, badge: badge, systemImage: systemImage)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .listRowBackground(isSelected ? RecuraColors.accentSoft : RecuraColors.surface)
        } else {
            NavigationLink(value: destination) {
                settingsRow(title: title, subtitle: subtitle, badge: badge, systemImage: systemImage)
            }
            .listRowBackground(RecuraColors.surface)
        }
    }

    private func settingsRow(
        title: LocalizedStringKey,
        subtitle: String? = nil,
        badge: String? = nil,
        systemImage: String
    ) -> some View {
        HStack(spacing: 12) {
            Image(systemName: systemImage)
                .font(.body)
                .foregroundStyle(RecuraColors.accent)
                .frame(width: 24)

            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .foregroundStyle(RecuraColors.text)
                if let subtitle {
                    Text(subtitle)
                        .font(.caption)
                        .foregroundStyle(RecuraColors.textSecondary)
                        .lineLimit(1)
                }
            }

            Spacer()

            if let badge {
                Text(badge)
                    .font(.subheadline.monospacedDigit())
                    .foregroundStyle(RecuraColors.textMuted)
            }
        }
    }
}

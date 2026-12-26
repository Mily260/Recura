import SwiftUI

enum SettingsDestination: Hashable {
    case profile
    case categories
    case paymentMethods
    case notifications
    case apiTokens
    case oidcAdmin
    case dataPortability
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

                // shortcut: local reminder scheduling via UNUserNotificationCenter wires in Step 9.6.
                Toggle("settings_local_reminders_title", isOn: $localRemindersEnabled)
                    .tint(RecuraColors.accent)
            }
            .listRowBackground(RecuraColors.surface)

            Section("settings_manage_section") {
                NavigationLink(value: SettingsDestination.profile) {
                    settingsRow(
                        title: "settings_item_profile",
                        subtitle: "\(user.baseCurrency) · \(user.timezone)",
                        systemImage: "person.crop.circle"
                    )
                }

                NavigationLink(value: SettingsDestination.categories) {
                    settingsRow(
                        title: "settings_item_categories",
                        badge: "\(ledgerStore.categories.count)",
                        systemImage: "tag"
                    )
                }

                NavigationLink(value: SettingsDestination.paymentMethods) {
                    settingsRow(
                        title: "settings_item_payment_methods",
                        badge: "\(ledgerStore.paymentMethods.count)",
                        systemImage: "creditcard"
                    )
                }

                NavigationLink(value: SettingsDestination.notifications) {
                    settingsRow(
                        title: "settings_item_notifications",
                        systemImage: "bell.badge"
                    )
                }

                NavigationLink(value: SettingsDestination.apiTokens) {
                    settingsRow(
                        title: "settings_item_api_tokens",
                        systemImage: "key"
                    )
                }

                if user.isAdmin {
                    NavigationLink(value: SettingsDestination.oidcAdmin) {
                        settingsRow(
                            title: "settings_item_oidc_admin",
                            systemImage: "person.badge.shield.checkmark"
                        )
                    }
                }

                NavigationLink(value: SettingsDestination.dataPortability) {
                    settingsRow(
                        title: "settings_item_data",
                        systemImage: "arrow.up.arrow.down.circle"
                    )
                }
            }
            .listRowBackground(RecuraColors.surface)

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
        .navigationDestination(for: SettingsDestination.self) { destination in
            switch destination {
            case .profile:
                ProfileSettingsView(
                    user: user,
                    store: settingsStore,
                    onUserUpdated: onUserUpdated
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
        .alert("confirm_sign_out_title", isPresented: $showSignOutConfirm) {
            Button("action_sign_out", role: .destructive, action: onSignOut)
            Button("action_cancel", role: .cancel) {}
        } message: {
            Text("confirm_sign_out_message")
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

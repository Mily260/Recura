import SwiftUI

struct NotificationsSettingsView: View {
    let store: SettingsStore

    @State private var editingChannel: NotificationChannelDTO?
    @State private var showEditor = false
    @State private var pendingDelete: NotificationChannelDTO?

    var body: some View {
        List {
            if let error = store.errorMessage {
                Section {
                    Label(error, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }
                .listRowBackground(RecuraColors.dangerSoft)
            } else if let status = store.statusMessage {
                Section {
                    Label(status, systemImage: "checkmark.circle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.accent)
                }
                .listRowBackground(RecuraColors.accentSoft)
            }

            Section("notifications_server_caps_section") {
                LabeledContent("notifications_smtp_label") {
                    StatusPill(
                        text: store.notificationConfig.smtpConfigured ? "ical_status_enabled" : "ical_status_disabled",
                        tone: store.notificationConfig.smtpConfigured ? .accent : .neutral
                    )
                }
                LabeledContent("notifications_lan_webhooks_label") {
                    StatusPill(
                        text: store.notificationConfig.allowLanHttpWebhooks ? "ical_status_enabled" : "ical_status_disabled",
                        tone: store.notificationConfig.allowLanHttpWebhooks ? .warning : .neutral
                    )
                }
            }
            .listRowBackground(RecuraColors.surface)

            Section {
                Toggle(
                    "notifications_monthly_summary_toggle",
                    isOn: Binding(
                        get: { store.summaryPreferences.monthlySummaryEnabled },
                        set: { newValue in
                            Task {
                                await store.updateSummaryPreferences(
                                    monthly: newValue,
                                    yearly: store.summaryPreferences.yearlySummaryEnabled
                                )
                            }
                        }
                    )
                )
                .tint(RecuraColors.accent)
                .disabled(store.isSavingSummaryPreferences)

                Toggle(
                    "notifications_yearly_summary_toggle",
                    isOn: Binding(
                        get: { store.summaryPreferences.yearlySummaryEnabled },
                        set: { newValue in
                            Task {
                                await store.updateSummaryPreferences(
                                    monthly: store.summaryPreferences.monthlySummaryEnabled,
                                    yearly: newValue
                                )
                            }
                        }
                    )
                )
                .tint(RecuraColors.accent)
                .disabled(store.isSavingSummaryPreferences)
            } header: {
                Text("notifications_summaries_section")
            } footer: {
                Text("notifications_summaries_footer")
            }
            .listRowBackground(RecuraColors.surface)

            Section("notifications_channels_section") {
                if store.notificationChannels.isEmpty {
                    Text("notifications_empty_body")
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                } else {
                    ForEach(store.notificationChannels) { channel in
                        VStack(alignment: .leading, spacing: 8) {
                            HStack {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(channelTitle(channel))
                                        .font(.body.weight(.medium))
                                        .foregroundStyle(RecuraColors.text)
                                    Text(channelSubtitle(channel))
                                        .font(.caption)
                                        .foregroundStyle(RecuraColors.textSecondary)
                                        .lineLimit(1)
                                }
                                Spacer()
                                StatusPill(
                                    text: channel.isEnabled ? "ical_status_enabled" : "ical_status_disabled",
                                    tone: channel.isEnabled ? .accent : .neutral
                                )
                            }

                            HStack(spacing: 12) {
                                Button("notifications_test_button") {
                                    Task { await store.testNotificationChannel(id: channel.id) }
                                }
                                .font(.caption.weight(.semibold))
                                .foregroundStyle(RecuraColors.accent)
                                .buttonStyle(.borderless)
                                .disabled(store.isBusy)

                                if channel.type != "WebPush" {
                                    Button("action_edit") {
                                        editingChannel = channel
                                        showEditor = true
                                    }
                                    .font(.caption.weight(.semibold))
                                    .foregroundStyle(RecuraColors.text)
                                    .buttonStyle(.borderless)
                                    .disabled(store.isBusy)
                                }

                                Spacer()

                                Button("action_delete", role: .destructive) {
                                    pendingDelete = channel
                                }
                                .font(.caption.weight(.semibold))
                                .buttonStyle(.borderless)
                                .disabled(store.isBusy)
                            }
                        }
                        .padding(.vertical, 4)
                    }
                }
            }
            .listRowBackground(RecuraColors.surface)
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("settings_item_notifications")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                Button {
                    editingChannel = nil
                    showEditor = true
                } label: {
                    Image(systemName: "plus")
                }
                .accessibilityLabel(Text("notifications_add_title"))
            }
        }
        .sheet(isPresented: $showEditor) {
            NotificationChannelEditorSheet(editing: editingChannel, store: store)
        }
        .alert(
            "confirm_delete_channel_title",
            isPresented: Binding(get: { pendingDelete != nil }, set: { if !$0 { pendingDelete = nil } }),
            presenting: pendingDelete
        ) { ch in
            Button("action_delete", role: .destructive) {
                pendingDelete = nil
                Task { await store.deleteNotificationChannel(id: ch.id) }
            }
            Button("action_cancel", role: .cancel) { pendingDelete = nil }
        } message: { ch in
            Text(String(format: String(localized: "confirm_delete_named_message"), channelTitle(ch)))
        }
        .task {
            store.clearMessages()
            await store.loadNotifications()
        }
    }

    private func channelTitle(_ channel: NotificationChannelDTO) -> String {
        if channel.type == "Webhook" {
            let cfg = SettingsValidators.parseWebhookConfig(channel.configJson)
            return "Webhook (\(cfg.preset))"
        }
        return channel.type
    }

    private func channelSubtitle(_ channel: NotificationChannelDTO) -> String {
        switch channel.type {
        case "Email":
            let cfg = SettingsValidators.parseEmailConfig(channel.configJson)
            return cfg.email ?? String(localized: "notifications_email_default")
        case "Webhook":
            let cfg = SettingsValidators.parseWebhookConfig(channel.configJson)
            return cfg.url
        default:
            return channel.type
        }
    }
}

private struct NotificationChannelEditorSheet: View {
    let editing: NotificationChannelDTO?
    let store: SettingsStore

    @Environment(\.dismiss) private var dismiss
    @State private var channelType: String
    @State private var isEnabled: Bool
    @State private var emailOverride: String
    @State private var webhookUrl: String
    @State private var webhookPreset: String
    @State private var webhookChatId: String
    @State private var webhookToken: String
    @State private var hasStoredToken: Bool
    @State private var invalidInput = false

    init(editing: NotificationChannelDTO?, store: SettingsStore) {
        self.editing = editing
        self.store = store
        let type = editing?.type ?? "Webhook"
        _channelType = State(initialValue: type)
        _isEnabled = State(initialValue: editing?.isEnabled ?? true)

        if let editing, editing.type == "Email" {
            let cfg = SettingsValidators.parseEmailConfig(editing.configJson)
            _emailOverride = State(initialValue: cfg.email ?? "")
            _webhookUrl = State(initialValue: "")
            _webhookPreset = State(initialValue: "Generic")
            _webhookChatId = State(initialValue: "")
            _webhookToken = State(initialValue: "")
            _hasStoredToken = State(initialValue: false)
        } else if let editing, editing.type == "Webhook" {
            let cfg = SettingsValidators.parseWebhookConfig(editing.configJson)
            _emailOverride = State(initialValue: "")
            _webhookUrl = State(initialValue: cfg.url)
            _webhookPreset = State(initialValue: cfg.preset)
            _webhookChatId = State(initialValue: cfg.chatId ?? "")
            _webhookToken = State(initialValue: "")
            _hasStoredToken = State(initialValue: cfg.hasToken)
        } else {
            _emailOverride = State(initialValue: "")
            _webhookUrl = State(initialValue: "")
            _webhookPreset = State(initialValue: "Generic")
            _webhookChatId = State(initialValue: "")
            _webhookToken = State(initialValue: "")
            _hasStoredToken = State(initialValue: false)
        }
    }

    var body: some View {
        NavigationStack {
            Form {
                if invalidInput {
                    Section {
                        Text("notifications_validation_error")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .listRowBackground(RecuraColors.dangerSoft)
                }

                Section {
                    if editing == nil {
                        Picker("notifications_type_label", selection: $channelType) {
                            Text("Webhook").tag("Webhook")
                            Text("Email").tag("Email")
                        }
                        .pickerStyle(.segmented)
                    }

                    Toggle("notifications_enabled_toggle", isOn: $isEnabled)
                        .tint(RecuraColors.accent)
                }
                .listRowBackground(RecuraColors.surface)

                if channelType == "Email" {
                    Section("Email") {
                        TextField("notifications_email_override_placeholder", text: $emailOverride)
                            .keyboardType(.emailAddress)
                            .textInputAutocapitalization(.never)
                            .autocorrectionDisabled()
                    }
                    .listRowBackground(RecuraColors.surface)
                } else {
                    Section("Webhook") {
                        Picker("notifications_preset_label", selection: $webhookPreset) {
                            ForEach(SettingsValidators.webhookPresets, id: \.self) { preset in
                                Text(preset).tag(preset)
                            }
                        }

                        TextField("notifications_webhook_url_placeholder", text: $webhookUrl)
                            .font(RecuraTypography.monoTechnical)
                            .keyboardType(.URL)
                            .textInputAutocapitalization(.never)
                            .autocorrectionDisabled()

                        if webhookPreset == "Telegram" {
                            TextField("notifications_telegram_chat_id", text: $webhookChatId)
                                .font(RecuraTypography.monoTechnical)
                                .textInputAutocapitalization(.never)
                                .autocorrectionDisabled()
                        }

                        if webhookPreset == "Ntfy" || webhookPreset == "Gotify" || webhookPreset == "HomeAssistant" {
                            VStack(alignment: .leading, spacing: 4) {
                                SecureField(
                                    hasStoredToken ? "notifications_token_keep_placeholder" : "notifications_token_placeholder",
                                    text: $webhookToken
                                )
                                .textInputAutocapitalization(.never)
                                .autocorrectionDisabled()
                                if hasStoredToken {
                                    Text("notifications_token_keep_hint")
                                        .font(.caption2)
                                        .foregroundStyle(RecuraColors.textMuted)
                                }
                            }
                        }
                    }
                    .listRowBackground(RecuraColors.surface)
                }
            }
            .scrollContentBackground(.hidden)
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle(editing == nil ? "notifications_add_title" : "notifications_edit_title")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("action_cancel") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("action_save") {
                        Task { await save() }
                    }
                    .disabled(store.isBusy)
                }
            }
        }
    }

    private func save() async {
        invalidInput = false
        let configJson: String
        if channelType == "Email" {
            configJson = SettingsValidators.buildEmailConfigJson(email: emailOverride)
        } else {
            guard let built = SettingsValidators.buildWebhookConfigJson(
                url: webhookUrl,
                preset: webhookPreset,
                chatId: webhookChatId,
                token: webhookToken
            ) else {
                invalidInput = true
                return
            }
            configJson = built
        }

        if await store.saveNotificationChannel(
            editingId: editing?.id,
            type: channelType,
            isEnabled: isEnabled,
            configJson: configJson
        ) {
            dismiss()
        }
    }
}

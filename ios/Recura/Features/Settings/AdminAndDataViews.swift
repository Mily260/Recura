import SwiftUI
import UIKit
import UniformTypeIdentifiers

// MARK: - API Tokens (PAT)

struct ApiTokensSettingsView: View {
    let store: SettingsStore

    @State private var showCreate = false
    @State private var pendingRevoke: ApiTokenDTO?
    @State private var copiedToken = false

    var body: some View {
        List {
            if let error = store.errorMessage {
                Section {
                    Label(error, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }
                .listRowBackground(RecuraColors.dangerSoft)
            }

            if let plaintext = store.newlyCreatedTokenPlaintext {
                Section("pat_created_banner_title") {
                    VStack(alignment: .leading, spacing: 10) {
                        Text("pat_created_once_warning")
                            .font(.caption)
                            .foregroundStyle(RecuraColors.warning)

                        Text(plaintext)
                            .font(RecuraTypography.monoTechnical)
                            .textSelection(.enabled)
                            .foregroundStyle(RecuraColors.text)

                        HStack(spacing: 12) {
                            Button(copiedToken ? "action_copied" : "action_copy_token") {
                                UIPasteboard.general.setItems(
                                    [["public.utf8-plain-text": plaintext]],
                                    options: [
                                        .localOnly: true,
                                        .expirationDate: Date().addingTimeInterval(120),
                                    ]
                                )
                                copiedToken = true
                            }
                            .font(.footnote.weight(.semibold))
                            .foregroundStyle(RecuraColors.accent)
                            .buttonStyle(.borderless)

                            Spacer()

                            Button("action_dismiss") {
                                copiedToken = false
                                store.dismissPlaintextToken()
                            }
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.textSecondary)
                            .buttonStyle(.borderless)
                        }
                    }
                    .padding(.vertical, 4)
                }
                .listRowBackground(RecuraColors.warningSoft)
            }

            Section("pat_list_section") {
                if store.apiTokens.isEmpty {
                    Text("pat_empty_body")
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                } else {
                    ForEach(store.apiTokens) { token in
                        HStack(spacing: 12) {
                            VStack(alignment: .leading, spacing: 3) {
                                HStack(spacing: 6) {
                                    Text(token.name)
                                        .font(.body.weight(.medium))
                                        .foregroundStyle(RecuraColors.text)
                                    StatusPill(
                                        text: token.scope == "ReadWrite" ? "pat_scope_readwrite" : "pat_scope_readonly",
                                        tone: token.scope == "ReadWrite" ? .warning : .neutral
                                    )
                                }
                                Text("\(token.tokenPrefix)…")
                                    .font(RecuraTypography.monoTechnical)
                                    .foregroundStyle(RecuraColors.textMuted)
                            }
                            Spacer()
                            Button("pat_revoke_button", role: .destructive) {
                                pendingRevoke = token
                            }
                            .font(.caption.weight(.semibold))
                            .buttonStyle(.borderless)
                        }
                        .padding(.vertical, 4)
                    }
                }
            }
            .listRowBackground(RecuraColors.surface)
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("settings_item_api_tokens")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                Button {
                    copiedToken = false
                    showCreate = true
                } label: {
                    Image(systemName: "plus")
                }
                .accessibilityLabel(Text("pat_create_title"))
            }
        }
        .sheet(isPresented: $showCreate) {
            CreateApiTokenSheet(store: store)
                .presentationDetents([.medium])
        }
        .alert(
            "confirm_revoke_token_title",
            isPresented: Binding(get: { pendingRevoke != nil }, set: { if !$0 { pendingRevoke = nil } }),
            presenting: pendingRevoke
        ) { token in
            Button("pat_revoke_button", role: .destructive) {
                pendingRevoke = nil
                Task { await store.revokeApiToken(id: token.id) }
            }
            Button("action_cancel", role: .cancel) { pendingRevoke = nil }
        } message: { token in
            Text(String(format: String(localized: "confirm_revoke_token_message"), token.name))
        }
        .task {
            store.clearMessages()
            await store.loadApiTokens()
        }
    }
}

private struct CreateApiTokenSheet: View {
    let store: SettingsStore

    @Environment(\.dismiss) private var dismiss
    @State private var name = ""
    @State private var scope = "ReadOnly"
    @State private var expiresInDays = ""
    @State private var invalidInput = false

    var body: some View {
        NavigationStack {
            Form {
                if invalidInput {
                    Section {
                        Text("pat_validation_error")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .listRowBackground(RecuraColors.dangerSoft)
                }

                Section {
                    TextField("pat_name_placeholder", text: $name)

                    Picker("pat_scope_label", selection: $scope) {
                        Text("pat_scope_readonly").tag("ReadOnly")
                        Text("pat_scope_readwrite").tag("ReadWrite")
                    }

                    TextField("pat_expiry_days_placeholder", text: $expiresInDays)
                        .keyboardType(.numberPad)
                }
                .listRowBackground(RecuraColors.surface)
            }
            .scrollContentBackground(.hidden)
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle("pat_create_title")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("action_cancel") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("action_create") {
                        Task { await create() }
                    }
                    .disabled(store.isBusy)
                }
            }
        }
    }

    private func create() async {
        invalidInput = false
        let cleanName = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !cleanName.isEmpty, cleanName.count <= 100 else {
            invalidInput = true
            return
        }
        let expiryRaw = expiresInDays.trimmingCharacters(in: .whitespacesAndNewlines)
        let expiry: Int?
        if expiryRaw.isEmpty {
            expiry = nil
        } else if let parsed = Int(expiryRaw), (1...3650).contains(parsed) {
            expiry = parsed
        } else {
            invalidInput = true
            return
        }

        if await store.createApiToken(CreateApiTokenRequestDTO(name: cleanName, scope: scope, expiresInDays: expiry)) {
            dismiss()
        }
    }
}

// MARK: - OIDC Admin Panel

struct OidcAdminSettingsView: View {
    let serverUrl: String
    let store: SettingsStore

    @State private var editingProvider: AdminOidcProviderDTO?
    @State private var showEditor = false
    @State private var pendingDelete: AdminOidcProviderDTO?

    var body: some View {
        List {
            if let error = store.errorMessage {
                Section {
                    Label(error, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }
                .listRowBackground(RecuraColors.dangerSoft)
            }

            if store.oidcProviders.isEmpty {
                Text("oidc_admin_empty_body")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .listRowBackground(RecuraColors.background)
            } else {
                ForEach(store.oidcProviders) { provider in
                    Button {
                        editingProvider = provider
                        showEditor = true
                    } label: {
                        VStack(alignment: .leading, spacing: 4) {
                            HStack(spacing: 6) {
                                Text(provider.displayName)
                                    .font(.body.weight(.medium))
                                    .foregroundStyle(RecuraColors.text)
                                StatusPill(
                                    text: provider.isEnabled ? "ical_status_enabled" : "ical_status_disabled",
                                    tone: provider.isEnabled ? .accent : .neutral
                                )
                            }
                            Text(provider.issuer)
                                .font(RecuraTypography.monoTechnical)
                                .foregroundStyle(RecuraColors.textSecondary)
                                .lineLimit(1)
                                .truncationMode(.middle)
                        }
                        .padding(.vertical, 2)
                    }
                    .listRowBackground(RecuraColors.surface)
                    .swipeActions(edge: .trailing, allowsFullSwipe: false) {
                        Button(role: .destructive) {
                            pendingDelete = provider
                        } label: {
                            Label("action_delete", systemImage: "trash")
                        }
                    }
                }
            }
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("settings_item_oidc_admin")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                Button {
                    editingProvider = nil
                    showEditor = true
                } label: {
                    Image(systemName: "plus")
                }
                .accessibilityLabel(Text("oidc_admin_add_title"))
            }
        }
        .sheet(isPresented: $showEditor) {
            OidcProviderEditorSheet(serverUrl: serverUrl, editing: editingProvider, store: store)
        }
        .alert(
            "confirm_delete_oidc_title",
            isPresented: Binding(get: { pendingDelete != nil }, set: { if !$0 { pendingDelete = nil } }),
            presenting: pendingDelete
        ) { provider in
            Button("action_delete", role: .destructive) {
                pendingDelete = nil
                Task { await store.deleteAdminOidcProvider(id: provider.id) }
            }
            Button("action_cancel", role: .cancel) { pendingDelete = nil }
        } message: { provider in
            Text(String(format: String(localized: "confirm_delete_named_message"), provider.displayName))
        }
        .task {
            store.clearMessages()
            await store.loadAdminOidcProviders()
        }
    }
}

private struct OidcProviderEditorSheet: View {
    let serverUrl: String
    let editing: AdminOidcProviderDTO?
    let store: SettingsStore

    @Environment(\.dismiss) private var dismiss
    @State private var slug: String
    @State private var displayName: String
    @State private var issuer: String
    @State private var clientId: String
    @State private var clientSecret = ""
    @State private var clearClientSecret = false
    @State private var scopes: String
    @State private var isEnabled: Bool
    @State private var autoRegister: Bool
    @State private var invalidInput = false
    @State private var copiedCallback = false

    init(serverUrl: String, editing: AdminOidcProviderDTO?, store: SettingsStore) {
        self.serverUrl = serverUrl
        self.editing = editing
        self.store = store
        _slug = State(initialValue: editing?.slug ?? "")
        _displayName = State(initialValue: editing?.displayName ?? "")
        _issuer = State(initialValue: editing?.issuer ?? "")
        _clientId = State(initialValue: editing?.clientId ?? "")
        _scopes = State(initialValue: editing?.scopes ?? "openid profile email")
        _isEnabled = State(initialValue: editing?.isEnabled ?? true)
        _autoRegister = State(initialValue: editing?.autoRegister ?? true)
    }

    var body: some View {
        let callbackUrl = SettingsValidators.buildOidcCallbackUrl(
            serverUrl: serverUrl,
            slug: slug.isEmpty ? "provider-slug" : slug
        )

        return NavigationStack {
            Form {
                if invalidInput {
                    Section {
                        Text("oidc_admin_validation_error")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .listRowBackground(RecuraColors.dangerSoft)
                }

                Section("oidc_admin_identity_section") {
                    TextField("oidc_slug_placeholder", text: $slug)
                        .font(RecuraTypography.monoTechnical)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                    TextField("oidc_display_name_placeholder", text: $displayName)
                    TextField("oidc_issuer_placeholder", text: $issuer)
                        .font(RecuraTypography.monoTechnical)
                        .keyboardType(.URL)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                    TextField("oidc_client_id_placeholder", text: $clientId)
                        .font(RecuraTypography.monoTechnical)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()

                    SecureField(
                        editing?.hasClientSecret == true ? "notifications_token_keep_placeholder" : "oidc_client_secret_placeholder",
                        text: $clientSecret
                    )
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()

                    if editing?.hasClientSecret == true {
                        Toggle("oidc_clear_secret_toggle", isOn: $clearClientSecret)
                            .tint(RecuraColors.danger)
                    }

                    TextField("oidc_scopes_placeholder", text: $scopes)
                        .font(RecuraTypography.monoTechnical)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                }
                .listRowBackground(RecuraColors.surface)

                Section("oidc_admin_options_section") {
                    Toggle("notifications_enabled_toggle", isOn: $isEnabled)
                        .tint(RecuraColors.accent)
                    Toggle("oidc_auto_register_toggle", isOn: $autoRegister)
                        .tint(RecuraColors.accent)
                }
                .listRowBackground(RecuraColors.surface)

                Section("oidc_callback_url_section") {
                    VStack(alignment: .leading, spacing: 8) {
                        Text(callbackUrl)
                            .font(RecuraTypography.monoTechnical)
                            .foregroundStyle(RecuraColors.text)
                            .textSelection(.enabled)
                        Button(copiedCallback ? "action_copied" : "action_copy_url") {
                            UIPasteboard.general.string = callbackUrl
                            copiedCallback = true
                        }
                        .font(.caption.weight(.semibold))
                        .foregroundStyle(RecuraColors.accent)
                    }
                }
                .listRowBackground(RecuraColors.surface)
            }
            .scrollContentBackground(.hidden)
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle(editing == nil ? "oidc_admin_add_title" : "oidc_admin_edit_title")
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
        guard let request = SettingsValidators.buildOidcProviderRequest(
            slug: slug,
            displayName: displayName,
            issuer: issuer,
            clientId: clientId,
            clientSecret: clientSecret,
            clearClientSecret: clearClientSecret,
            scopes: scopes,
            isEnabled: isEnabled,
            autoRegister: autoRegister
        ) else {
            invalidInput = true
            return
        }
        if await store.saveAdminOidcProvider(id: editing?.id, request: request) {
            dismiss()
        }
    }
}

// MARK: - Data Portability (Import / Export)

struct DataPortabilityView: View {
    let store: SettingsStore

    @State private var importMode = "Merge"
    @State private var exportDocument: ExportedDataDocument?
    @State private var exportContentType: UTType = .json
    @State private var exportFilename = "recura-backup.json"
    @State private var showExporter = false
    @State private var showImporter = false
    @State private var pendingReplaceData: Data?
    @State private var localMessage: String?
    @State private var localError: String?

    var body: some View {
        List {
            if let error = localError ?? store.errorMessage {
                Section {
                    Label(error, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }
                .listRowBackground(RecuraColors.dangerSoft)
            } else if let localMessage {
                Section {
                    Label(localMessage, systemImage: "checkmark.circle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.accent)
                }
                .listRowBackground(RecuraColors.accentSoft)
            }

            Section("data_export_section") {
                Button {
                    Task { await triggerExportJson() }
                } label: {
                    Label("data_export_json", systemImage: "doc.badge.arrow.up")
                }
                .disabled(store.isBusy)

                Button {
                    Task { await triggerExportCsv(dataset: "subscriptions", filename: "recura-subscriptions.csv") }
                } label: {
                    Label("data_export_csv_subscriptions", systemImage: "tablecells")
                }
                .disabled(store.isBusy)

                Button {
                    Task { await triggerExportCsv(dataset: "payment-records", filename: "recura-payments.csv") }
                } label: {
                    Label("data_export_csv_payments", systemImage: "tablecells.badge.ellipsis")
                }
                .disabled(store.isBusy)
            }
            .listRowBackground(RecuraColors.surface)

            Section("data_import_section") {
                Picker("data_import_mode_label", selection: $importMode) {
                    Text("data_import_mode_merge").tag("Merge")
                    Text("data_import_mode_replace").tag("Replace")
                }
                .pickerStyle(.segmented)

                Text(importMode == "Replace" ? "data_import_replace_warning" : "data_import_merge_hint")
                    .font(.caption)
                    .foregroundStyle(importMode == "Replace" ? RecuraColors.danger : RecuraColors.textSecondary)

                Button {
                    showImporter = true
                } label: {
                    Label("data_import_choose_file", systemImage: "square.and.arrow.down")
                }
                .disabled(store.isBusy)

                if let result = store.lastImportResult {
                    VStack(alignment: .leading, spacing: 4) {
                        Text("data_import_summary_title")
                            .font(.caption.weight(.semibold))
                            .foregroundStyle(RecuraColors.accent)
                        Text(
                            String(
                                format: String(localized: "data_import_summary_format"),
                                result.subscriptionsImported,
                                result.categoriesImported,
                                result.paymentMethodsImported,
                                result.paymentRecordsImported
                            )
                        )
                        .font(.caption)
                        .foregroundStyle(RecuraColors.textSecondary)
                    }
                }
            }
            .listRowBackground(RecuraColors.surface)
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("settings_item_data")
        .navigationBarTitleDisplayMode(.inline)
        .fileExporter(
            isPresented: $showExporter,
            document: exportDocument,
            contentType: exportContentType,
            defaultFilename: exportFilename
        ) { result in
            if case .success = result {
                localMessage = String(localized: "data_export_success")
            }
        }
        .fileImporter(
            isPresented: $showImporter,
            allowedContentTypes: [.json],
            allowsMultipleSelection: false
        ) { result in
            handleImportedFile(result)
        }
        .alert(
            "confirm_import_replace_title",
            isPresented: Binding(get: { pendingReplaceData != nil }, set: { if !$0 { pendingReplaceData = nil } })
        ) {
            Button("data_import_replace_confirm", role: .destructive) {
                if let data = pendingReplaceData {
                    pendingReplaceData = nil
                    Task { await store.importJsonBackup(rawFileData: data, mode: "Replace") }
                }
            }
            Button("action_cancel", role: .cancel) { pendingReplaceData = nil }
        } message: {
            Text("confirm_import_replace_message")
        }
        .onAppear {
            store.clearMessages()
            localMessage = nil
            localError = nil
        }
    }

    private func triggerExportJson() async {
        localMessage = nil
        localError = nil
        guard let data = await store.exportJsonBackup() else { return }
        exportDocument = ExportedDataDocument(data: data)
        exportContentType = .json
        exportFilename = "recura-backup.json"
        showExporter = true
    }

    private func triggerExportCsv(dataset: String, filename: String) async {
        localMessage = nil
        localError = nil
        guard let data = await store.exportCsv(dataset: dataset) else { return }
        exportDocument = ExportedDataDocument(data: data)
        exportContentType = .commaSeparatedText
        exportFilename = filename
        showExporter = true
    }

    private func handleImportedFile(_ result: Result<[URL], Error>) {
        localMessage = nil
        localError = nil
        guard case .success(let urls) = result, let url = urls.first else { return }
        let mode = importMode
        Task {
            let readResult = await Task.detached(priority: .userInitiated) { () -> Data? in
                let accessed = url.startAccessingSecurityScopedResource()
                defer { if accessed { url.stopAccessingSecurityScopedResource() } }
                return SettingsValidators.readDataWithLimit(from: url)
            }.value

            guard let data = readResult else {
                localError = String(localized: "data_import_too_large")
                return
            }

            if mode == "Replace" {
                pendingReplaceData = data
            } else {
                await store.importJsonBackup(rawFileData: data, mode: "Merge")
            }
        }
    }
}

struct ExportedDataDocument: FileDocument {
    static let readableContentTypes: [UTType] = [.json, .commaSeparatedText]

    let data: Data

    init(data: Data) {
        self.data = data
    }

    init(configuration: ReadConfiguration) throws {
        self.data = configuration.file.regularFileContents ?? Data()
    }

    func fileWrapper(configuration: WriteConfiguration) throws -> FileWrapper {
        FileWrapper(regularFileWithContents: data)
    }
}

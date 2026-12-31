import SwiftUI

struct AuthView: View {
    let state: AuthRouteState
    let onLogin: (String, String) -> Void
    let onRegister: (String, String) -> Void
    let onForgotPassword: (String) -> Void
    let onClearResetSent: () -> Void
    let onStartOidc: (PublicOidcProviderDTO) -> Void
    let onChangeServer: () -> Void

    @State private var isRegisterMode = false
    @State private var email = ""
    @State private var password = ""
    @State private var showPassword = false
    @State private var showForgotSheet = false
    @State private var resetEmail = ""

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 20) {
                headerSection
                serverBadgeRow
                HairlineDivider()

                if state.allowRegistration {
                    Picker("auth_mode_picker", selection: $isRegisterMode) {
                        Text("auth_sign_in").tag(false)
                        Text("auth_register").tag(true)
                    }
                    .pickerStyle(.segmented)
                    .disabled(state.isBusy)
                }

                credentialsForm

                errorBanner

                primaryActionButton

                if !state.oidcProviders.isEmpty {
                    oidcSection
                }
            }
            .padding(20)
            .recuraReadableColumn()
        }
        .background(RecuraColors.background.ignoresSafeArea())
        .sheet(isPresented: $showForgotSheet, onDismiss: onClearResetSent) {
            forgotPasswordSheet
                .presentationDetents([.medium])
        }
        .onChange(of: state.allowRegistration) { _, allowed in
            if !allowed { isRegisterMode = false }
        }
    }

    private var headerSection: some View {
        HStack(spacing: 12) {
            RecuraMonogramBadge(size: 38)
            VStack(alignment: .leading, spacing: 2) {
                Text("app_name")
                    .font(RecuraTypography.brandTitle)
                    .foregroundStyle(RecuraColors.text)
                Text(isRegisterMode ? "auth_register" : "auth_sign_in")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
            }
        }
        .padding(.top, 16)
    }

    private var serverBadgeRow: some View {
        HStack(spacing: 8) {
            Image(systemName: state.serverConfig.allowLanHttp ? "network" : "lock.shield")
                .font(.caption.weight(.semibold))
                .foregroundStyle(state.serverConfig.allowLanHttp ? RecuraColors.warning : RecuraColors.accent)

            Text(state.serverConfig.baseUrl)
                .font(RecuraTypography.monoTechnical)
                .foregroundStyle(RecuraColors.text)
                .lineLimit(1)
                .truncationMode(.middle)

            Spacer(minLength: 8)

            Button("action_change_server", action: onChangeServer)
                .font(.footnote.weight(.medium))
                .foregroundStyle(RecuraColors.accent)
                .disabled(state.isBusy)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 10)
        .background(RecuraColors.surfaceLow, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .stroke(RecuraColors.border, lineWidth: 1)
        )
    }

    private var credentialsForm: some View {
        VStack(alignment: .leading, spacing: 14) {
            VStack(alignment: .leading, spacing: 6) {
                Text("auth_email_label")
                    .font(RecuraTypography.sectionHeader)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .textCase(.uppercase)

                TextField("auth_email_placeholder", text: $email)
                    .keyboardType(.emailAddress)
                    .textContentType(.emailAddress)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()
                    .padding(.horizontal, 14)
                    .padding(.vertical, 12)
                    .background(RecuraColors.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 12, style: .continuous)
                            .stroke(RecuraColors.borderStrong, lineWidth: 1)
                    )
                    .disabled(state.isBusy)
            }

            VStack(alignment: .leading, spacing: 6) {
                Text("auth_password_label")
                    .font(RecuraTypography.sectionHeader)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .textCase(.uppercase)

                HStack(spacing: 8) {
                    Group {
                        if showPassword {
                            TextField("auth_password_label", text: $password)
                        } else {
                            SecureField("auth_password_label", text: $password)
                        }
                    }
                    .textContentType(isRegisterMode ? .newPassword : .password)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()
                    .submitLabel(.go)
                    .onSubmit { submitCredentials() }

                    Button {
                        showPassword.toggle()
                    } label: {
                        Image(systemName: showPassword ? "eye.slash" : "eye")
                            .foregroundStyle(RecuraColors.textSecondary)
                    }
                    .accessibilityLabel(Text(showPassword ? "auth_hide_password" : "auth_show_password"))
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 12)
                .background(RecuraColors.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                .overlay(
                    RoundedRectangle(cornerRadius: 12, style: .continuous)
                        .stroke(RecuraColors.borderStrong, lineWidth: 1)
                )
                .disabled(state.isBusy)
            }

            if !isRegisterMode && state.passwordResetEnabled {
                HStack {
                    Spacer()
                    Button("auth_forgot_password") {
                        resetEmail = email
                        showForgotSheet = true
                    }
                    .font(.footnote.weight(.medium))
                    .foregroundStyle(RecuraColors.accent)
                    .disabled(state.isBusy)
                }
            }
        }
    }

    @ViewBuilder
    private var errorBanner: some View {
        if let oidcError = state.oidcErrorCode {
            Label(oidcErrorMessage(oidcError), systemImage: "exclamationmark.circle")
                .font(.footnote)
                .foregroundStyle(RecuraColors.danger)
        } else if let error = state.error {
            Label(apiErrorText(error), systemImage: "exclamationmark.circle")
                .font(.footnote)
                .foregroundStyle(RecuraColors.danger)
        }
    }

    private var primaryActionButton: some View {
        Button(action: submitCredentials) {
            HStack(spacing: 8) {
                if state.isBusy {
                    ProgressView()
                        .tint(.white)
                }
                Text(isRegisterMode ? "auth_register" : "auth_sign_in")
                    .font(.body.weight(.semibold))
            }
            .frame(maxWidth: .infinity)
            .padding(.vertical, 6)
        }
        .recuraGlassButtonStyle(prominent: true)
        .tint(RecuraColors.accent)
        .disabled(state.isBusy || email.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || password.isEmpty)
    }

    private var oidcSection: some View {
        VStack(spacing: 12) {
            HStack(spacing: 12) {
                HairlineDivider()
                Text("auth_or_divider")
                    .font(.caption)
                    .foregroundStyle(RecuraColors.textMuted)
                HairlineDivider()
            }
            .padding(.vertical, 4)

            ForEach(state.oidcProviders) { provider in
                Button {
                    onStartOidc(provider)
                } label: {
                    HStack(spacing: 8) {
                        Image(systemName: "person.badge.key")
                        Text(String(format: String(localized: "auth_oidc_continue_format"), provider.displayName))
                            .font(.body.weight(.medium))
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)
                }
                .recuraGlassButtonStyle(prominent: false)
                .tint(RecuraColors.text)
                .disabled(state.isBusy)
            }
        }
    }

    private var forgotPasswordSheet: some View {
        NavigationStack {
            VStack(alignment: .leading, spacing: 16) {
                Text("auth_reset_subtitle")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)

                TextField("auth_email_placeholder", text: $resetEmail)
                    .keyboardType(.emailAddress)
                    .textContentType(.emailAddress)
                    .textInputAutocapitalization(.never)
                    .autocorrectionDisabled()
                    .padding(.horizontal, 14)
                    .padding(.vertical, 12)
                    .background(RecuraColors.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 12, style: .continuous)
                            .stroke(RecuraColors.borderStrong, lineWidth: 1)
                    )

                if state.passwordResetSent {
                    Label("auth_reset_sent", systemImage: "checkmark.circle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.accent)
                } else if let error = state.error {
                    Label(apiErrorText(error), systemImage: "exclamationmark.circle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }

                Button {
                    onForgotPassword(resetEmail)
                } label: {
                    HStack(spacing: 8) {
                        if state.isBusy { ProgressView().tint(.white) }
                        Text("auth_reset_submit")
                            .font(.body.weight(.semibold))
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)
                }
                .recuraGlassButtonStyle(prominent: true)
                .tint(RecuraColors.accent)
                .disabled(state.isBusy || resetEmail.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)

                Spacer()
            }
            .padding(20)
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle("auth_reset_title")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("action_close") { showForgotSheet = false }
                }
            }
        }
    }

    private func submitCredentials() {
        guard !state.isBusy else { return }
        if isRegisterMode {
            onRegister(email, password)
        } else {
            onLogin(email, password)
        }
    }

    private func apiErrorText(_ error: APIError) -> String {
        switch error {
        case .invalidCredentials: String(localized: "auth_error_invalid_credentials")
        case .emailAlreadyRegistered: String(localized: "auth_error_email_exists")
        case .registrationDisabled: String(localized: "auth_error_registration_disabled")
        case .forbidden:
            isRegisterMode
                ? String(localized: "auth_error_registration_disabled")
                : String(localized: "error_forbidden")
        case .rateLimited: String(localized: "auth_error_rate_limited")
        case .serverUnreachable, .transportRejected: String(localized: "server_error_unreachable")
        case .notRecuraServer: String(localized: "server_error_not_recura")
        case .sessionExpired: String(localized: "auth_error_session_expired")
        case .serverMessage(let message): message
        }
    }

    private func oidcErrorMessage(_ code: String) -> String {
        String(format: String(localized: "auth_error_oidc_format"), code)
    }
}

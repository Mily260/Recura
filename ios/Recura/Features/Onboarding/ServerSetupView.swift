import SwiftUI

struct ServerSetupView: View {
    let initialUrl: String
    let needsLanHttpConsent: Bool
    let error: ServerSetupError?
    let isBusy: Bool
    let onConnect: (String, Bool) -> Void

    @State private var urlInput: String
    @State private var allowLanHttp: Bool

    init(
        initialUrl: String,
        needsLanHttpConsent: Bool,
        error: ServerSetupError?,
        isBusy: Bool,
        onConnect: @escaping (String, Bool) -> Void
    ) {
        self.initialUrl = initialUrl
        self.needsLanHttpConsent = needsLanHttpConsent
        self.error = error
        self.isBusy = isBusy
        self.onConnect = onConnect
        _urlInput = State(initialValue: initialUrl)
        _allowLanHttp = State(initialValue: false)
    }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 24) {
                VStack(alignment: .leading, spacing: 12) {
                    RecuraMonogramBadge(size: 44)
                    Text("server_setup_title")
                        .font(RecuraTypography.screenTitle)
                        .foregroundStyle(RecuraColors.text)
                    Text("server_setup_subtitle")
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                }
                .padding(.top, 24)

                HairlineDivider()

                VStack(alignment: .leading, spacing: 12) {
                    Text("server_url_label")
                        .font(RecuraTypography.sectionHeader)
                        .foregroundStyle(RecuraColors.textSecondary)
                        .textCase(.uppercase)

                    TextField("server_url_placeholder", text: $urlInput)
                        .font(RecuraTypography.monoTechnical)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .keyboardType(.URL)
                        .textContentType(.URL)
                        .submitLabel(.go)
                        .onSubmit { submit() }
                        .padding(.horizontal, 14)
                        .padding(.vertical, 12)
                        .background(RecuraColors.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 12, style: .continuous)
                                .stroke(RecuraColors.borderStrong, lineWidth: 1)
                        )
                        .disabled(isBusy)

                    if needsLanHttpConsent {
                        VStack(alignment: .leading, spacing: 10) {
                            Label("server_lan_http_warning", systemImage: "exclamationmark.triangle")
                                .font(.footnote)
                                .foregroundStyle(RecuraColors.warning)

                            Toggle("server_lan_http_consent", isOn: $allowLanHttp)
                                .font(.footnote.weight(.medium))
                                .tint(RecuraColors.accent)
                                .disabled(isBusy)
                        }
                        .padding(12)
                        .background(RecuraColors.warningSoft, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                    }

                    if let error {
                        Label(error.localizationKey, systemImage: "xmark.octagon")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                }

                Button(action: submit) {
                    HStack(spacing: 8) {
                        if isBusy {
                            ProgressView()
                                .tint(.white)
                        }
                        Text("server_connect_button")
                            .font(.body.weight(.semibold))
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)
                }
                .recuraGlassButtonStyle(prominent: true)
                .tint(RecuraColors.accent)
                .disabled(isBusy || urlInput.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || (needsLanHttpConsent && !allowLanHttp))
            }
            .padding(20)
            .recuraReadableColumn()
        }
        .background(RecuraColors.background.ignoresSafeArea())
        .onChange(of: initialUrl) { _, newValue in
            if !newValue.isEmpty, urlInput.isEmpty {
                urlInput = newValue
            }
        }
        .onChange(of: urlInput) { _, _ in
            if allowLanHttp {
                allowLanHttp = false
            }
        }
    }

    private func submit() {
        guard !isBusy else { return }
        onConnect(urlInput, allowLanHttp)
    }
}

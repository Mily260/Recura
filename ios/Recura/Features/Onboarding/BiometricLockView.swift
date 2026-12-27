import SwiftUI

struct BiometricLockView: View {
    let userEmail: String
    let onUnlocked: () -> Void
    let onSignOut: () -> Void

    @State private var isPrompting = false
    @State private var failedAttempt = false

    private var biometryKind: BiometryKind {
        BiometricAuthenticator.currentKind()
    }

    var body: some View {
        VStack(spacing: 24) {
            Spacer()

            RecuraMonogramBadge(size: 56)

            VStack(spacing: 6) {
                Text("biometric_lock_title")
                    .font(RecuraTypography.screenTitle)
                    .foregroundStyle(RecuraColors.text)

                Text(userEmail)
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
            }

            if failedAttempt {
                Text("biometric_lock_failed")
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.danger)
            }

            Button {
                Task { await triggerBiometric() }
            } label: {
                Label("biometric_unlock_button", systemImage: biometryKind.systemImage)
                    .font(.body.weight(.semibold))
                    .frame(maxWidth: 240)
                    .padding(.vertical, 6)
            }
            .recuraGlassButtonStyle(prominent: true)
            .tint(RecuraColors.accent)
            .disabled(isPrompting)

            Spacer()

            Button("action_sign_out", role: .destructive, action: onSignOut)
                .font(.footnote.weight(.medium))
                .padding(.bottom, 16)
        }
        .padding(24)
        .recuraReadableColumn()
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(RecuraColors.background.ignoresSafeArea())
        .task {
            await triggerBiometric()
        }
    }

    private func triggerBiometric() async {
        guard !isPrompting else { return }
        isPrompting = true
        failedAttempt = false
        let success = await BiometricAuthenticator.authenticate(
            reason: String(localized: "biometric_prompt_reason")
        )
        isPrompting = false
        if success {
            onUnlocked()
        } else {
            failedAttempt = true
        }
    }
}

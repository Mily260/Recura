import SwiftUI

@main
struct RecuraApp: App {
    @Environment(\.scenePhase) private var scenePhase
    @AppStorage("recura.themeMode") private var themeModeRaw: String = ThemeMode.system.rawValue
    @AppStorage("recura.privacyMode") private var privacyMode: Bool = false
    @AppStorage("recura.localRemindersEnabled") private var localRemindersEnabled: Bool = false

    @State private var cacheStore: RecuraCacheStore
    @State private var session: SessionController
    @State private var deepLinkedSubscriptionId: String?

    init() {
        let cache = RecuraCacheStore()
        let sessionController = SessionController(
            onClearUserCache: {
                await LocalReminderManager.cancelAllPending()
                await MainActor.run {
                    UserDefaults.standard.removeObject(forKey: SessionController.notifyTimeLocalKey)
                    cache.clearAll()
                    WidgetSnapshotStore.clear()
                }
            },
            onSaveUserProfile: { profile in
                await MainActor.run {
                    cache.save(key: RecuraCacheStore.Key.userProfile, value: profile)
                }
            },
            onLoadUserProfile: {
                await MainActor.run {
                    cache.decode(RecuraCacheStore.Key.userProfile)
                }
            }
        )
        _cacheStore = State(initialValue: cache)
        _session = State(initialValue: sessionController)

        LocalReminderManager.registerBackgroundTask {
            let context = await MainActor.run { () -> (Bool, String, [SubscriptionDTO], [PaymentMethodDTO]) in
                let enabled = UserDefaults.standard.bool(forKey: "recura.localRemindersEnabled")
                let notifyTime = UserDefaults.standard.string(forKey: SessionController.notifyTimeLocalKey) ?? "09:00:00"
                let hasTokens = KeychainSessionStore().currentTokens() != nil
                let snapshot = cache.loadSnapshot()
                return (enabled && hasTokens, notifyTime, snapshot.subscriptions, snapshot.paymentMethods)
            }
            guard context.0, !context.2.isEmpty, !Task.isCancelled else { return true }
            await LocalReminderManager.syncReminders(
                enabled: true,
                notifyTimeLocal: context.1,
                subscriptions: context.2,
                paymentMethods: context.3,
                cacheStore: cache
            )
            return !Task.isCancelled
        }
    }

    private var themeMode: ThemeMode {
        ThemeMode(rawValue: themeModeRaw) ?? .system
    }

    var body: some Scene {
        WindowGroup {
            Group {
                switch session.route {
                case .loading:
                    ProgressView()
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .background(RecuraColors.background.ignoresSafeArea())

                case .serverSetup(let initialUrl, let needsLanHttpConsent, let error, let isBusy):
                    ServerSetupView(
                        initialUrl: initialUrl,
                        needsLanHttpConsent: needsLanHttpConsent,
                        error: error,
                        isBusy: isBusy
                    ) { url, allowLan in
                        Task { await session.verifyAndConnectServer(rawUrl: url, allowLanHttp: allowLan) }
                    }

                case .auth(let authState):
                    AuthView(
                        state: authState,
                        onLogin: { email, password in
                            Task { await session.login(email: email, password: password) }
                        },
                        onRegister: { email, password in
                            Task { await session.register(email: email, password: password) }
                        },
                        onForgotPassword: { email in
                            Task { await session.requestPasswordReset(email: email) }
                        },
                        onClearResetSent: {
                            session.clearPasswordResetBanner()
                        },
                        onStartOidc: { provider in
                            Task { await session.startOidcSignIn(provider: provider) }
                        },
                        onChangeServer: {
                            Task { await session.changeServer() }
                        }
                    )

                case .authenticated(let serverConfig, let user, let isBiometricLocked):
                    if isBiometricLocked {
                        BiometricLockView(
                            userEmail: user.email,
                            onUnlocked: { session.unlockBiometric() },
                            onSignOut: { Task { await session.logout() } }
                        )
                    } else {
                        AuthenticatedRootHost(
                            user: user,
                            serverConfig: serverConfig,
                            apiClient: session.apiClient,
                            cacheStore: cacheStore,
                            themeMode: Binding(
                                get: { themeMode },
                                set: { themeModeRaw = $0.rawValue }
                            ),
                            privacyMode: $privacyMode,
                            biometricAvailable: BiometricAuthenticator.isAvailable,
                            biometricLockEnabled: Binding(
                                get: { session.biometricLockEnabled },
                                set: { session.biometricLockEnabled = $0 }
                            ),
                            localRemindersEnabled: $localRemindersEnabled,
                            deepLinkedSubscriptionId: $deepLinkedSubscriptionId,
                            onUserUpdated: { updated in session.updateUser(updated) },
                            onSignOut: { Task { await session.logout() } },
                            onChangeServer: { Task { await session.changeServer() } }
                        )
                        .id(user.id)
                    }
                }
            }
            .tint(RecuraColors.accent)
            .preferredColorScheme(themeMode.colorScheme)
            .task {
                await session.bootstrapIfNeeded()
            }
            .onOpenURL { url in
                if let subId = parseWidgetSubscriptionDeepLink(url) {
                    deepLinkedSubscriptionId = subId
                    return
                }
                Task { await session.handleIncomingURL(url) }
            }
            .onChange(of: scenePhase) { _, newPhase in
                if newPhase == .background {
                    session.lockIfBiometricEnabled()
                    if localRemindersEnabled {
                        LocalReminderManager.scheduleBackgroundRefresh()
                    }
                }
            }
            .onChange(of: session.route) { _, newRoute in
                if case .authenticated = newRoute {
                    return
                }
                deepLinkedSubscriptionId = nil
            }
        }
    }

    private func parseWidgetSubscriptionDeepLink(_ url: URL) -> String? {
        guard url.scheme?.lowercased() == "recura",
              url.host?.lowercased() == "subscription"
        else { return nil }
        let id = url.path.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        return id.isEmpty ? nil : id
    }
}

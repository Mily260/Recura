import Foundation
import Observation
import SwiftUI
import UIKit

enum ServerSetupError: Equatable, Sendable {
    case invalidUrl
    case publicHttpNotAllowed
    case serverUnreachable
    case notRecuraServer

    var localizationKey: LocalizedStringKey {
        switch self {
        case .invalidUrl: "server_error_invalid_url"
        case .publicHttpNotAllowed: "server_error_public_http"
        case .serverUnreachable: "server_error_unreachable"
        case .notRecuraServer: "server_error_not_recura"
        }
    }
}

enum SessionRoute: Equatable {
    case loading
    case serverSetup(
        initialUrl: String = "",
        needsLanHttpConsent: Bool = false,
        error: ServerSetupError? = nil,
        isBusy: Bool = false
    )
    case auth(AuthRouteState)
    case authenticated(serverConfig: ServerConfig, user: UserProfileDTO, isBiometricLocked: Bool)
}

struct AuthRouteState: Equatable {
    let serverConfig: ServerConfig
    var allowRegistration: Bool = true
    var passwordResetEnabled: Bool = false
    var oidcProviders: [PublicOidcProviderDTO] = []
    var isBusy: Bool = false
    var error: APIError? = nil
    var oidcErrorCode: String? = nil
    var passwordResetSent: Bool = false
}

@Observable
@MainActor
final class SessionController {
    private(set) var route: SessionRoute = .loading
    var biometricLockEnabled: Bool {
        didSet {
            UserDefaults.standard.set(biometricLockEnabled, forKey: Self.biometricLockKey)
        }
    }

    let apiClient: RecuraAPIClient
    let authRepository: AuthRepository
    private let oidcLauncher = OidcWebAuthLauncher()
    private let expiryStream: AsyncStream<Void>
    private let expiryContinuation: AsyncStream<Void>.Continuation
    private let clock: @Sendable () -> Date
    private var expiryTask: Task<Void, Never>?
    private var hasBootstrapped = false
    private var oidcInitiatedAt: Date?

    static let notifyTimeLocalKey = "recura.notifyTimeLocal"
    private static let biometricLockKey = "recura.biometricLockEnabled"
    private static let oidcFlowTTL: TimeInterval = 10 * 60

    init(
        sessionStore: SessionStorage = KeychainSessionStore(),
        transport: HTTPTransport = URLSessionHTTPTransport(),
        onClearUserCache: @escaping @Sendable () async -> Void = {},
        onSaveUserProfile: @escaping @Sendable (UserProfileDTO) async -> Void = { _ in },
        onLoadUserProfile: @escaping @Sendable () async -> UserProfileDTO? = { nil },
        clock: @escaping @Sendable () -> Date = Date.init
    ) {
        self.biometricLockEnabled = UserDefaults.standard.bool(forKey: Self.biometricLockKey)
        self.clock = clock
        let deviceName = Self.currentDeviceName()
        let (stream, continuation) = AsyncStream<Void>.makeStream()
        self.expiryStream = stream
        self.expiryContinuation = continuation

        let client = RecuraAPIClient(
            sessionStore: sessionStore,
            transport: transport,
            deviceNameProvider: { deviceName },
            onSessionExpired: {
                continuation.yield()
            }
        )
        self.apiClient = client
        self.authRepository = AuthRepository(
            apiClient: client,
            sessionStore: sessionStore,
            deviceNameProvider: { deviceName },
            onClearUserCache: onClearUserCache,
            onSaveUserProfile: onSaveUserProfile,
            onLoadUserProfile: onLoadUserProfile
        )
    }

    func bootstrapIfNeeded() async {
        guard !hasBootstrapped else { return }
        hasBootstrapped = true

        expiryTask = Task { [weak self, expiryStream] in
            for await _ in expiryStream {
                await self?.handleSessionExpired()
            }
        }

        guard let server = authRepository.currentServerConfig() else {
            route = .serverSetup()
            return
        }

        do {
            if let user = try await authRepository.restoreSession() {
                persistNotifyTime(user.notifyTimeLocal)
                route = .authenticated(
                    serverConfig: server,
                    user: user,
                    isBiometricLocked: biometricLockEnabled && BiometricAuthenticator.isAvailable
                )
            } else {
                await enterAuth(serverConfig: server)
            }
        } catch let error as APIError {
            if error == .invalidCredentials || error == .sessionExpired {
                await authRepository.clearLocalSession()
                await enterAuth(serverConfig: server, initialError: error)
                return
            }
            if error == .serverUnreachable,
               let cachedUser = await authRepository.loadCachedUserProfile() {
                persistNotifyTime(cachedUser.notifyTimeLocal)
                route = .authenticated(
                    serverConfig: server,
                    user: cachedUser,
                    isBiometricLocked: biometricLockEnabled && BiometricAuthenticator.isAvailable
                )
                return
            }
            await enterAuth(serverConfig: server, initialError: error)
        } catch {
            if let cachedUser = await authRepository.loadCachedUserProfile() {
                persistNotifyTime(cachedUser.notifyTimeLocal)
                route = .authenticated(
                    serverConfig: server,
                    user: cachedUser,
                    isBiometricLocked: biometricLockEnabled && BiometricAuthenticator.isAvailable
                )
                return
            }
            await enterAuth(serverConfig: server, initialError: .serverUnreachable)
        }
    }

    func verifyAndConnectServer(rawUrl: String, allowLanHttp: Bool) async {
        switch ServerUrlValidator.validate(rawUrl, allowLanHttp: allowLanHttp) {
        case .invalidUrl:
            route = .serverSetup(initialUrl: rawUrl, needsLanHttpConsent: false, error: .invalidUrl)
            return
        case .publicHttpNotAllowed:
            route = .serverSetup(initialUrl: rawUrl, needsLanHttpConsent: false, error: .publicHttpNotAllowed)
            return
        case .needsLanHttpConsent(let normalized):
            route = .serverSetup(initialUrl: normalized, needsLanHttpConsent: true, error: nil)
            return
        case .valid:
            break
        }

        route = .serverSetup(initialUrl: rawUrl, needsLanHttpConsent: allowLanHttp, isBusy: true)
        do {
            let config = try await authRepository.verifyAndSaveServer(rawUrl: rawUrl, allowLanHttp: allowLanHttp)
            await enterAuth(serverConfig: config)
        } catch let error as APIError {
            let setupError: ServerSetupError = (error == .notRecuraServer) ? .notRecuraServer : .serverUnreachable
            route = .serverSetup(
                initialUrl: rawUrl,
                needsLanHttpConsent: allowLanHttp,
                error: setupError,
                isBusy: false
            )
        } catch {
            route = .serverSetup(
                initialUrl: rawUrl,
                needsLanHttpConsent: allowLanHttp,
                error: .serverUnreachable,
                isBusy: false
            )
        }
    }

    func login(email: String, password: String) async {
        guard case .auth(var state) = route else { return }
        state.isBusy = true
        state.error = nil
        state.oidcErrorCode = nil
        route = .auth(state)

        do {
            let user = try await authRepository.login(email: email, password: password)
            oidcInitiatedAt = nil
            persistNotifyTime(user.notifyTimeLocal)
            route = .authenticated(serverConfig: state.serverConfig, user: user, isBiometricLocked: false)
        } catch let error as APIError {
            state.isBusy = false
            state.error = error
            route = .auth(state)
        } catch {
            state.isBusy = false
            state.error = .serverUnreachable
            route = .auth(state)
        }
    }

    func register(email: String, password: String) async {
        guard case .auth(var state) = route else { return }
        state.isBusy = true
        state.error = nil
        state.oidcErrorCode = nil
        route = .auth(state)

        do {
            let user = try await authRepository.register(email: email, password: password)
            oidcInitiatedAt = nil
            persistNotifyTime(user.notifyTimeLocal)
            route = .authenticated(serverConfig: state.serverConfig, user: user, isBiometricLocked: false)
        } catch let error as APIError {
            state.isBusy = false
            state.error = error
            route = .auth(state)
        } catch {
            state.isBusy = false
            state.error = .serverUnreachable
            route = .auth(state)
        }
    }

    func requestPasswordReset(email: String) async {
        guard case .auth(var state) = route else { return }
        state.isBusy = true
        state.error = nil
        state.passwordResetSent = false
        route = .auth(state)

        do {
            try await authRepository.forgotPassword(email: email)
            state.isBusy = false
            state.passwordResetSent = true
            route = .auth(state)
        } catch let error as APIError {
            state.isBusy = false
            state.error = error
            route = .auth(state)
        } catch {
            state.isBusy = false
            state.error = .serverUnreachable
            route = .auth(state)
        }
    }

    func clearPasswordResetBanner() {
        guard case .auth(var state) = route else { return }
        state.passwordResetSent = false
        state.error = nil
        route = .auth(state)
    }

    func startOidcSignIn(provider: PublicOidcProviderDTO) async {
        guard case .auth(var state) = route,
              let loginURL = ServerUrlValidator.buildOidcLoginURL(
                  serverBaseUrl: state.serverConfig.baseUrl,
                  slug: provider.slug
              )
        else {
            return
        }

        oidcInitiatedAt = clock()
        state.isBusy = true
        state.error = nil
        state.oidcErrorCode = nil
        route = .auth(state)

        guard let callback = await oidcLauncher.start(loginURL: loginURL) else {
            oidcInitiatedAt = nil
            state.isBusy = false
            route = .auth(state)
            return
        }
        await handleOidcCallback(callback)
    }

    func handleIncomingURL(_ url: URL) async {
        guard let callback = OidcCallbackParser.parse(url) else { return }
        await handleOidcCallback(callback)
    }

    func logout() async {
        oidcInitiatedAt = nil
        let server = authRepository.currentServerConfig()
        await authRepository.logout()
        if let server {
            await enterAuth(serverConfig: server)
        } else {
            route = .serverSetup()
        }
    }

    func changeServer() async {
        oidcInitiatedAt = nil
        let previous = authRepository.currentServerConfig()
        await authRepository.changeServer()
        route = .serverSetup(
            initialUrl: previous?.baseUrl ?? "",
            needsLanHttpConsent: previous?.allowLanHttp ?? false
        )
    }

    func unlockBiometric() {
        guard case .authenticated(let serverConfig, let user, _) = route else { return }
        route = .authenticated(serverConfig: serverConfig, user: user, isBiometricLocked: false)
    }

    func lockIfBiometricEnabled() {
        guard biometricLockEnabled, BiometricAuthenticator.isAvailable else { return }
        guard case .authenticated(let serverConfig, let user, false) = route else { return }
        route = .authenticated(serverConfig: serverConfig, user: user, isBiometricLocked: true)
    }

    func updateUser(_ updatedUser: UserProfileDTO) {
        guard case .authenticated(let serverConfig, _, let isLocked) = route else { return }
        persistNotifyTime(updatedUser.notifyTimeLocal)
        route = .authenticated(serverConfig: serverConfig, user: updatedUser, isBiometricLocked: isLocked)
        Task { await authRepository.saveCachedUserProfile(updatedUser) }
    }

    private func handleSessionExpired() async {
        oidcInitiatedAt = nil
        await authRepository.clearLocalSession()
        if let server = authRepository.currentServerConfig() {
            await enterAuth(serverConfig: server, initialError: .sessionExpired)
        } else {
            route = .serverSetup()
        }
    }

    private func handleOidcCallback(_ callback: OidcCallbackResult) async {
        guard case .auth(var state) = route,
              let startedAt = oidcInitiatedAt
        else { return }
        oidcInitiatedAt = nil
        guard clock().timeIntervalSince(startedAt) <= Self.oidcFlowTTL else {
            state.isBusy = false
            route = .auth(state)
            return
        }
        let server = state.serverConfig

        switch callback {
        case .failure(let errorCode):
            state.isBusy = false
            state.error = nil
            state.oidcErrorCode = errorCode
            route = .auth(state)

        case .success(let code):
            state.isBusy = true
            state.error = nil
            state.oidcErrorCode = nil
            route = .auth(state)

            do {
                let user = try await authRepository.exchangeOidcCode(code)
                persistNotifyTime(user.notifyTimeLocal)
                route = .authenticated(serverConfig: server, user: user, isBiometricLocked: false)
            } catch let error as APIError {
                state.isBusy = false
                state.error = error
                route = .auth(state)
            } catch {
                state.isBusy = false
                state.error = .serverUnreachable
                route = .auth(state)
            }
        }
    }

    private func persistNotifyTime(_ notifyTimeLocal: String) {
        UserDefaults.standard.set(notifyTimeLocal, forKey: Self.notifyTimeLocalKey)
    }

    private func enterAuth(serverConfig: ServerConfig, initialError: APIError? = nil) async {
        var state = AuthRouteState(serverConfig: serverConfig, isBusy: true, error: initialError)
        route = .auth(state)

        do {
            let metadata = try await authRepository.loadServerAuthMetadata()
            state.allowRegistration = metadata.config.allowRegistration
            state.passwordResetEnabled = metadata.config.passwordResetEnabled
            state.oidcProviders = metadata.oidcProviders
            state.isBusy = false
            route = .auth(state)
        } catch let error as APIError {
            state.isBusy = false
            state.error = initialError ?? error
            route = .auth(state)
        } catch {
            state.isBusy = false
            state.error = initialError ?? .serverUnreachable
            route = .auth(state)
        }
    }

    private static func currentDeviceName() -> String {
        let model = UIDevice.current.model.trimmingCharacters(in: .whitespacesAndNewlines)
        let version = UIDevice.current.systemVersion
        let raw = model.isEmpty ? "iPhone" : "\(model) (iOS \(version))"
        return String(raw.prefix(100))
    }
}

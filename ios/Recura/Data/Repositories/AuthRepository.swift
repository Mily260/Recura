import AuthenticationServices
import Foundation
import UIKit

struct ServerAuthMetadata: Equatable, Sendable {
    let config: AuthConfigDTO
    let oidcProviders: [PublicOidcProviderDTO]
}

final class AuthRepository: Sendable {
    private let apiClient: RecuraAPIClient
    private let sessionStore: SessionStorage
    private let deviceNameProvider: @Sendable () -> String
    private let onClearUserCache: @Sendable () async -> Void
    private let onSaveUserProfile: @Sendable (UserProfileDTO) async -> Void
    private let onLoadUserProfile: @Sendable () async -> UserProfileDTO?

    init(
        apiClient: RecuraAPIClient,
        sessionStore: SessionStorage,
        deviceNameProvider: @escaping @Sendable () -> String,
        onClearUserCache: @escaping @Sendable () async -> Void = {},
        onSaveUserProfile: @escaping @Sendable (UserProfileDTO) async -> Void = { _ in },
        onLoadUserProfile: @escaping @Sendable () async -> UserProfileDTO? = { nil }
    ) {
        self.apiClient = apiClient
        self.sessionStore = sessionStore
        self.deviceNameProvider = deviceNameProvider
        self.onClearUserCache = onClearUserCache
        self.onSaveUserProfile = onSaveUserProfile
        self.onLoadUserProfile = onLoadUserProfile
    }

    func currentServerConfig() -> ServerConfig? {
        sessionStore.currentServerConfig()
    }

    func verifyAndSaveServer(rawUrl: String, allowLanHttp: Bool) async throws -> ServerConfig {
        guard case .valid(let normalizedUrl, let isLanHttp) = ServerUrlValidator.validate(rawUrl, allowLanHttp: allowLanHttp) else {
            throw APIError.transportRejected
        }
        let health = try await apiClient.checkHealth(normalizedBaseUrl: normalizedUrl, allowLanHttp: allowLanHttp)
        guard health.status.caseInsensitiveCompare("healthy") == .orderedSame,
              health.service.caseInsensitiveCompare("recura-api") == .orderedSame
        else {
            throw APIError.notRecuraServer
        }
        let config = ServerConfig(baseUrl: normalizedUrl, allowLanHttp: isLanHttp)
        sessionStore.saveServerConfig(config)
        return config
    }

    func loadServerAuthMetadata() async throws -> ServerAuthMetadata {
        let config: AuthConfigDTO = try await apiClient.send(
            method: "GET",
            path: "/api/v1/auth/config",
            authenticated: false
        )
        let providers: [PublicOidcProviderDTO] = (try? await apiClient.send(
            method: "GET",
            path: "/api/v1/auth/oidc/providers",
            authenticated: false
        )) ?? []
        return ServerAuthMetadata(config: config, oidcProviders: providers)
    }

    func restoreSession() async throws -> UserProfileDTO? {
        guard let tokens = sessionStore.currentTokens(),
              !tokens.accessToken.isEmpty,
              !tokens.refreshToken.isEmpty
        else {
            return nil
        }
        let profile: UserProfileDTO = try await apiClient.send(method: "GET", path: "/api/v1/auth/me", authenticated: true)
        await onSaveUserProfile(profile)
        return profile
    }

    func loadCachedUserProfile() async -> UserProfileDTO? {
        guard let tokens = sessionStore.currentTokens(),
              !tokens.accessToken.isEmpty,
              !tokens.refreshToken.isEmpty
        else {
            return nil
        }
        return await onLoadUserProfile()
    }

    func saveCachedUserProfile(_ profile: UserProfileDTO) async {
        await onSaveUserProfile(profile)
    }

    func login(email: String, password: String) async throws -> UserProfileDTO {
        let response: AuthResponseDTO = try await apiClient.send(
            method: "POST",
            path: "/api/v1/auth/login",
            body: LoginRequestDTO(
                email: email.trimmingCharacters(in: .whitespacesAndNewlines),
                password: password,
                deviceName: deviceNameProvider()
            ),
            authenticated: false
        )
        return await persistAuth(response)
    }

    func register(email: String, password: String) async throws -> UserProfileDTO {
        let response: AuthResponseDTO = try await apiClient.send(
            method: "POST",
            path: "/api/v1/auth/register",
            body: RegisterRequestDTO(
                email: email.trimmingCharacters(in: .whitespacesAndNewlines),
                password: password,
                deviceName: deviceNameProvider()
            ),
            authenticated: false
        )
        return await persistAuth(response)
    }

    func forgotPassword(email: String) async throws {
        try await apiClient.sendNoContent(
            method: "POST",
            path: "/api/v1/auth/forgot-password",
            body: ForgotPasswordRequestDTO(email: email.trimmingCharacters(in: .whitespacesAndNewlines)),
            authenticated: false
        )
    }

    func exchangeOidcCode(_ code: String) async throws -> UserProfileDTO {
        let response: AuthResponseDTO = try await apiClient.send(
            method: "POST",
            path: "/api/v1/auth/oidc/exchange",
            body: OidcExchangeRequestDTO(code: code, deviceName: deviceNameProvider()),
            authenticated: false
        )
        return await persistAuth(response)
    }

    func logout() async {
        if let refreshToken = sessionStore.currentTokens()?.refreshToken, !refreshToken.isEmpty {
            try? await apiClient.sendNoContent(
                method: "POST",
                path: "/api/v1/auth/logout",
                body: LogoutRequestDTO(refreshToken: refreshToken),
                authenticated: false
            )
        }
        await clearLocalSession()
    }

    func clearLocalSession() async {
        sessionStore.clearTokens()
        await onClearUserCache()
    }

    func changeServer() async {
        await logout()
        sessionStore.clearServerConfig()
    }

    private func persistAuth(_ response: AuthResponseDTO) async -> UserProfileDTO {
        await onClearUserCache()
        sessionStore.saveTokens(SessionTokens(accessToken: response.accessToken, refreshToken: response.refreshToken))
        await onSaveUserProfile(response.user)
        return response.user
    }
}

/// Runs OIDC login in `ASWebAuthenticationSession` and catches the `recura://auth/callback` redirect.
@MainActor
final class OidcWebAuthLauncher: NSObject, ASWebAuthenticationPresentationContextProviding {
    private var activeSession: ASWebAuthenticationSession?

    func start(loginURL: URL) async -> OidcCallbackResult? {
        guard UIApplication.shared.connectedScenes.contains(where: { $0 is UIWindowScene }) else {
            return .failure(error: "oidc_launch_failed")
        }
        return await withCheckedContinuation { continuation in
            let session = ASWebAuthenticationSession(
                url: loginURL,
                callbackURLScheme: OidcCallbackParser.callbackScheme
            ) { [weak self] callbackURL, error in
                Task { @MainActor in
                    self?.activeSession = nil
                    if let callbackURL, let parsed = OidcCallbackParser.parse(callbackURL) {
                        continuation.resume(returning: parsed)
                        return
                    }
                    if let authError = error as? ASWebAuthenticationSessionError,
                       authError.code == .canceledLogin {
                        continuation.resume(returning: nil)
                        return
                    }
                    continuation.resume(returning: .failure(error: "oidc_cancelled"))
                }
            }
            session.presentationContextProvider = self
            session.prefersEphemeralWebBrowserSession = false
            self.activeSession = session
            if !session.start() {
                self.activeSession = nil
                continuation.resume(returning: .failure(error: "oidc_launch_failed"))
            }
        }
    }

    func presentationAnchor(for session: ASWebAuthenticationSession) -> ASPresentationAnchor {
        let scenes = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }
        if let keyWindow = scenes.flatMap(\.windows).first(where: \.isKeyWindow) {
            return keyWindow
        }
        if let firstWindow = scenes.flatMap(\.windows).first {
            return firstWindow
        }
        if let firstScene = scenes.first {
            return ASPresentationAnchor(windowScene: firstScene)
        }
        preconditionFailure("OidcWebAuthLauncher requires an active UIWindowScene")
    }
}

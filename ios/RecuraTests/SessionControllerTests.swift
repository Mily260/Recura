import Foundation
import Testing
@testable import Recura

private final class TestSessionStore: SessionStorage, @unchecked Sendable {
    private let lock = NSLock()
    private var serverConfig: ServerConfig?
    private var tokens: SessionTokens?

    init(serverConfig: ServerConfig? = nil, tokens: SessionTokens? = nil) {
        self.serverConfig = serverConfig
        self.tokens = tokens
    }

    func currentServerConfig() -> ServerConfig? { lock.withLock { serverConfig } }
    func saveServerConfig(_ config: ServerConfig) { lock.withLock { serverConfig = config } }
    func clearServerConfig() { lock.withLock { serverConfig = nil } }
    func currentTokens() -> SessionTokens? { lock.withLock { tokens } }
    func saveTokens(_ tokens: SessionTokens) { lock.withLock { self.tokens = tokens } }
    func clearTokens() { lock.withLock { tokens = nil } }
}

private final class TestTransport: HTTPTransport, @unchecked Sendable {
    private let handler: @Sendable (URLRequest) async throws -> (Data, HTTPURLResponse)

    init(_ handler: @escaping @Sendable (URLRequest) async throws -> (Data, HTTPURLResponse)) {
        self.handler = handler
    }

    func data(for request: URLRequest) async throws -> (Data, HTTPURLResponse) {
        try await handler(request)
    }
}

private actor CallRecorder {
    var count = 0
    func increment() { count += 1 }
}

@MainActor
struct SessionControllerTests {
    private nonisolated static let sampleUser = UserProfileDTO(
        id: "u-1",
        email: "jan@mojdom.pl",
        baseCurrency: "PLN",
        timezone: "Europe/Warsaw",
        locale: "pl",
        notifyTimeLocal: "09:00:00",
        createdAt: "2026-01-01T00:00:00Z",
        updatedAt: "2026-01-01T00:00:00Z",
        isAdmin: false
    )

    private nonisolated static let sampleUserJSON = """
    {
      "id": "u-1",
      "email": "jan@mojdom.pl",
      "baseCurrency": "PLN",
      "timezone": "Europe/Warsaw",
      "locale": "pl",
      "notifyTimeLocal": "09:00:00",
      "createdAt": "2026-01-01T00:00:00Z",
      "updatedAt": "2026-01-01T00:00:00Z",
      "isAdmin": false
    }
    """

    @Test func ignoresUnsolicitedOidcCallbackWhenAuthenticatedOrOnAuth() async throws {
        let store = TestSessionStore(
            serverConfig: ServerConfig(baseUrl: "https://recura.mojdom.pl", allowLanHttp: false),
            tokens: SessionTokens(accessToken: "valid", refreshToken: "refresh-1")
        )
        let oidcExchangeCalls = CallRecorder()
        let transport = TestTransport { request in
            let url = try #require(request.url)
            if url.path == "/api/v1/auth/oidc/exchange" {
                await oidcExchangeCalls.increment()
            }
            if url.path == "/api/v1/auth/me" {
                let resp = HTTPURLResponse(url: url, statusCode: 200, httpVersion: nil, headerFields: nil)!
                return (Data(Self.sampleUserJSON.utf8), resp)
            }
            let resp = HTTPURLResponse(url: url, statusCode: 200, httpVersion: nil, headerFields: nil)!
            return (Data("{\"allowRegistration\":true,\"passwordResetEnabled\":false}".utf8), resp)
        }

        let controller = SessionController(sessionStore: store, transport: transport)
        await controller.bootstrapIfNeeded()
        if case .authenticated(_, let user, _) = controller.route {
            #expect(user.email == "jan@mojdom.pl")
        } else {
            Issue.record("Expected authenticated route")
        }

        let forgedURL = try #require(URL(string: "recura://auth/callback?oidc_code=attacker-code"))
        await controller.handleIncomingURL(forgedURL)
        #expect(await oidcExchangeCalls.count == 0)
        if case .authenticated = controller.route {} else {
            Issue.record("Forged OIDC callback must not leave authenticated state")
        }

        // Also ignored on .auth without an explicit SSO launch
        await controller.logout()
        await controller.handleIncomingURL(forgedURL)
        #expect(await oidcExchangeCalls.count == 0)
        if case .auth = controller.route {} else {
            Issue.record("Forged OIDC callback must not leave auth state")
        }
    }

    @Test func coldStartOfflineWithCachedProfileEntersAuthenticated() async {
        let store = TestSessionStore(
            serverConfig: ServerConfig(baseUrl: "https://recura.mojdom.pl", allowLanHttp: false),
            tokens: SessionTokens(accessToken: "cached", refreshToken: "refresh-1")
        )
        let transport = TestTransport { _ in
            throw URLError(.notConnectedToInternet)
        }

        let controller = SessionController(
            sessionStore: store,
            transport: transport,
            onLoadUserProfile: { Self.sampleUser }
        )
        await controller.bootstrapIfNeeded()

        if case .authenticated(_, let user, _) = controller.route {
            #expect(user.email == "jan@mojdom.pl")
        } else {
            Issue.record("Expected offline cold start to enter authenticated route with cached user profile")
        }
    }

    @Test func sessionExpiryClearsTokensAndTransitionsToAuthWithError() async throws {
        let store = TestSessionStore(
            serverConfig: ServerConfig(baseUrl: "https://recura.mojdom.pl", allowLanHttp: false),
            tokens: SessionTokens(accessToken: "expired", refreshToken: "revoked")
        )
        let cleared = CallRecorder()
        let transport = TestTransport { request in
            let url = try #require(request.url)
            switch url.path {
            case "/api/v1/auth/me":
                let resp = HTTPURLResponse(url: url, statusCode: 401, httpVersion: nil, headerFields: nil)!
                return (Data("{}".utf8), resp)
            case "/api/v1/auth/refresh":
                let resp = HTTPURLResponse(url: url, statusCode: 401, httpVersion: nil, headerFields: nil)!
                return (Data("{}".utf8), resp)
            case "/api/v1/auth/config":
                let resp = HTTPURLResponse(url: url, statusCode: 200, httpVersion: nil, headerFields: nil)!
                return (Data("{\"allowRegistration\":true,\"passwordResetEnabled\":false}".utf8), resp)
            default:
                let resp = HTTPURLResponse(url: url, statusCode: 200, httpVersion: nil, headerFields: nil)!
                return (Data("[]".utf8), resp)
            }
        }

        let controller = SessionController(
            sessionStore: store,
            transport: transport,
            onClearUserCache: { await cleared.increment() }
        )
        await controller.bootstrapIfNeeded()
        // Allow async expiry stream listener to process if triggered via 401 refresh.
        try? await Task.sleep(for: .milliseconds(50))

        #expect(store.currentTokens() == nil)
        #expect(await cleared.count >= 1)
        if case .auth(let state) = controller.route {
            #expect(state.error == .sessionExpired)
        } else {
            Issue.record("Expected auth route with sessionExpired error")
        }
    }
}

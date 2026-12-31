import Foundation
import Testing
@testable import Recura

private final class InMemorySessionStore: SessionStorage, @unchecked Sendable {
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

private actor Counter {
    var value = 0
    func increment() -> Int {
        value += 1
        return value
    }
}

private final class StubTransport: HTTPTransport, @unchecked Sendable {
    private let handler: @Sendable (URLRequest) async throws -> (Data, HTTPURLResponse)

    init(_ handler: @escaping @Sendable (URLRequest) async throws -> (Data, HTTPURLResponse)) {
        self.handler = handler
    }

    func data(for request: URLRequest) async throws -> (Data, HTTPURLResponse) {
        try await handler(request)
    }
}

struct TokenRefreshCoordinatorTests {
    @Test func coalescesConcurrentRefreshRequestsIntoSingleCall() async {
        let store = InMemorySessionStore(
            tokens: SessionTokens(accessToken: "expired-access", refreshToken: "refresh-1")
        )
        let callCount = Counter()

        let coordinator = TokenRefreshCoordinator(
            sessionStore: store,
            refreshExecutor: { token in
                #expect(token == "refresh-1")
                _ = await callCount.increment()
                try? await Task.sleep(for: .milliseconds(30))
                return .success(SessionTokens(accessToken: "fresh-access", refreshToken: "refresh-2"))
            }
        )

        let results = await withTaskGroup(of: RefreshOutcome.self) { group in
            for _ in 0..<8 {
                group.addTask {
                    await coordinator.refreshIfNeeded(failedAccessToken: "expired-access")
                }
            }
            var collected: [RefreshOutcome] = []
            for await item in group {
                collected.append(item)
            }
            return collected
        }

        #expect(await callCount.value == 1)
        #expect(results.allSatisfy { $0 == .success(SessionTokens(accessToken: "fresh-access", refreshToken: "refresh-2")) })
        #expect(store.currentTokens() == SessionTokens(accessToken: "fresh-access", refreshToken: "refresh-2"))
    }

    @Test func skipsRefreshWhenTokenAlreadyRotatedByEarlierCall() async {
        let store = InMemorySessionStore(
            tokens: SessionTokens(accessToken: "fresh-access", refreshToken: "refresh-2")
        )
        let callCount = Counter()

        let coordinator = TokenRefreshCoordinator(
            sessionStore: store,
            refreshExecutor: { _ in
                _ = await callCount.increment()
                return .unauthorized
            }
        )

        let result = await coordinator.refreshIfNeeded(failedAccessToken: "stale-access")
        #expect(await callCount.value == 0)
        #expect(result == .success(SessionTokens(accessToken: "fresh-access", refreshToken: "refresh-2")))
    }

    @Test func clearsTokensAndNotifiesExpiryWhenRefreshFails() async {
        let store = InMemorySessionStore(
            tokens: SessionTokens(accessToken: "expired-access", refreshToken: "revoked-refresh")
        )
        let expiredCount = Counter()

        let coordinator = TokenRefreshCoordinator(
            sessionStore: store,
            refreshExecutor: { _ in .unauthorized },
            onSessionExpired: { _ = await expiredCount.increment() }
        )

        let result = await coordinator.refreshIfNeeded(failedAccessToken: "expired-access")
        #expect(result == .unauthorized)
        #expect(store.currentTokens() == nil)
        #expect(await expiredCount.value == 1)
    }

    @Test func preservesTokensOnTransientRefreshFailure() async {
        let initial = SessionTokens(accessToken: "expired-access", refreshToken: "refresh-1")
        let store = InMemorySessionStore(
            serverConfig: ServerConfig(baseUrl: "https://recura.mojdom.pl", allowLanHttp: false),
            tokens: initial
        )
        let expiredCount = Counter()

        let coordinator = TokenRefreshCoordinator(
            sessionStore: store,
            refreshExecutor: { _ in .transientFailure },
            onSessionExpired: { _ = await expiredCount.increment() }
        )

        let outcome = await coordinator.refreshIfNeeded(failedAccessToken: "expired-access")
        #expect(outcome == .transientFailure)
        #expect(store.currentTokens() == initial)
        #expect(await expiredCount.value == 0)

        let transport503 = StubTransport { request in
            let url = try #require(request.url)
            let code = url.path == "/api/v1/auth/refresh" ? 503 : 401
            let resp = HTTPURLResponse(url: url, statusCode: code, httpVersion: nil, headerFields: nil)!
            return (Data("{}".utf8), resp)
        }
        let client503 = RecuraAPIClient(sessionStore: store, transport: transport503, deviceNameProvider: { "iPhone Test" })
        do {
            let _: UserProfileDTO = try await client503.send(method: "GET", path: "/api/v1/auth/me")
            Issue.record("Expected serverUnreachable error on 503 refresh")
        } catch let error as APIError {
            #expect(error == .serverUnreachable)
        } catch {
            Issue.record("Unexpected error: \(error)")
        }
        #expect(store.currentTokens() == initial)

        let transportIO = StubTransport { request in
            let url = try #require(request.url)
            if url.path == "/api/v1/auth/refresh" {
                throw URLError(.notConnectedToInternet)
            }
            let resp = HTTPURLResponse(url: url, statusCode: 401, httpVersion: nil, headerFields: nil)!
            return (Data("{}".utf8), resp)
        }
        let clientIO = RecuraAPIClient(sessionStore: store, transport: transportIO, deviceNameProvider: { "iPhone Test" })
        do {
            let _: UserProfileDTO = try await clientIO.send(method: "GET", path: "/api/v1/auth/me")
            Issue.record("Expected serverUnreachable error on IO refresh failure")
        } catch let error as APIError {
            #expect(error == .serverUnreachable)
        } catch {
            Issue.record("Unexpected error: \(error)")
        }
        #expect(store.currentTokens() == initial)
    }

    @Test func doesNotResurrectSessionWhenLoggedOutDuringInFlightRefresh() async {
        let store = InMemorySessionStore(
            tokens: SessionTokens(accessToken: "expired-access", refreshToken: "refresh-1")
        )
        let expiredCount = Counter()

        let coordinator = TokenRefreshCoordinator(
            sessionStore: store,
            refreshExecutor: { _ in
                store.clearTokens()
                return .success(SessionTokens(accessToken: "fresh-access", refreshToken: "refresh-2"))
            },
            onSessionExpired: { _ = await expiredCount.increment() }
        )

        let outcome = await coordinator.refreshIfNeeded(failedAccessToken: "expired-access")
        #expect(outcome == .unauthorized)
        #expect(store.currentTokens() == nil)
        #expect(await expiredCount.value == 0)
    }

    @Test func maps403ToForbiddenAndBlocksRedirects() async throws {
        let store = InMemorySessionStore(
            serverConfig: ServerConfig(baseUrl: "https://recura.mojdom.pl", allowLanHttp: false),
            tokens: SessionTokens(accessToken: "valid", refreshToken: "refresh-1")
        )
        let transport = StubTransport { request in
            let url = try #require(request.url)
            let resp = HTTPURLResponse(url: url, statusCode: 403, httpVersion: nil, headerFields: nil)!
            return (Data("{}".utf8), resp)
        }
        let client = RecuraAPIClient(sessionStore: store, transport: transport, deviceNameProvider: { "iPhone Test" })
        do {
            let _: [AdminOidcProviderDTO] = try await client.send(method: "GET", path: "/api/v1/admin/oidc/providers")
            Issue.record("Expected forbidden error on 403")
        } catch let error as APIError {
            #expect(error == .forbidden)
        }

        let delegate = NoRedirectDelegate()
        let session = URLSession(configuration: .ephemeral)
        let redirectURL = try #require(URL(string: "https://evil.example/steal"))
        let response = HTTPURLResponse(url: redirectURL, statusCode: 302, httpVersion: nil, headerFields: nil)!
        let task = session.dataTask(with: redirectURL)
        let returnedRequest: URLRequest? = await withCheckedContinuation { continuation in
            delegate.urlSession(
                session,
                task: task,
                willPerformHTTPRedirection: response,
                newRequest: URLRequest(url: redirectURL)
            ) { req in
                continuation.resume(returning: req)
            }
        }
        #expect(returnedRequest == nil)
        session.invalidateAndCancel()
    }

    @Test func apiClientRetriesOnceWithRotatedAccessTokenOn401() async throws {
        let store = InMemorySessionStore(
            serverConfig: ServerConfig(baseUrl: "https://recura.mojdom.pl", allowLanHttp: false),
            tokens: SessionTokens(accessToken: "old-access", refreshToken: "old-refresh")
        )
        let refreshCalls = Counter()

        let userJSON = """
        {
          "id": "u-1",
          "email": "jan@mojdom.pl",
          "baseCurrency": "PLN",
          "timezone": "Europe/Warsaw",
          "locale": "pl",
          "notifyTimeLocal": "09:00:00",
          "createdAt": "2026-01-01T00:00:00Z",
          "updatedAt": "2026-01-01T00:00:00Z",
          "isAdmin": true
        }
        """
        let refreshJSON = """
        {
          "accessToken": "new-access",
          "accessTokenExpiresAt": "2026-12-27T00:00:00Z",
          "refreshToken": "new-refresh",
          "refreshTokenExpiresAt": "2027-01-26T00:00:00Z",
          "user": \(userJSON)
        }
        """

        let transport = StubTransport { request in
            let url = try #require(request.url)
            if url.path == "/api/v1/auth/refresh" {
                _ = await refreshCalls.increment()
                let resp = HTTPURLResponse(url: url, statusCode: 200, httpVersion: nil, headerFields: nil)!
                return (Data(refreshJSON.utf8), resp)
            }
            if url.path == "/api/v1/auth/me" {
                let authHeader = request.value(forHTTPHeaderField: "Authorization")
                if authHeader == "Bearer new-access" {
                    let resp = HTTPURLResponse(url: url, statusCode: 200, httpVersion: nil, headerFields: nil)!
                    return (Data(userJSON.utf8), resp)
                }
                let resp = HTTPURLResponse(url: url, statusCode: 401, httpVersion: nil, headerFields: nil)!
                return (Data("{}".utf8), resp)
            }
            Issue.record("Unexpected URL: \(url)")
            let resp = HTTPURLResponse(url: url, statusCode: 500, httpVersion: nil, headerFields: nil)!
            return (Data(), resp)
        }

        let client = RecuraAPIClient(
            sessionStore: store,
            transport: transport,
            deviceNameProvider: { "iPhone Test" }
        )

        let profile: UserProfileDTO = try await client.send(method: "GET", path: "/api/v1/auth/me")
        #expect(profile.email == "jan@mojdom.pl")
        #expect(profile.isAdmin == true)
        #expect(await refreshCalls.value == 1)
        #expect(store.currentTokens() == SessionTokens(accessToken: "new-access", refreshToken: "new-refresh"))
    }
}

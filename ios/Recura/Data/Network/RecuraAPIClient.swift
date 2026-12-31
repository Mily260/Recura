import Foundation

enum APIError: Error, Equatable, Sendable {
    case invalidCredentials
    case emailAlreadyRegistered
    case registrationDisabled
    case forbidden
    case rateLimited
    case serverUnreachable
    case notRecuraServer
    case sessionExpired
    case transportRejected
    case serverMessage(String)
}

protocol HTTPTransport: Sendable {
    func data(for request: URLRequest) async throws -> (Data, HTTPURLResponse)
}

/// Blocks automatic HTTP redirects so bearer tokens never leave the validated instance origin.
final class NoRedirectDelegate: NSObject, URLSessionTaskDelegate, Sendable {
    func urlSession(
        _ session: URLSession,
        task: URLSessionTask,
        willPerformHTTPRedirection response: HTTPURLResponse,
        newRequest request: URLRequest,
        completionHandler: @escaping (URLRequest?) -> Void
    ) {
        completionHandler(nil)
    }
}

struct URLSessionHTTPTransport: HTTPTransport {
    private let session: URLSession

    init(session: URLSession? = nil) {
        if let session {
            self.session = session
        } else {
            let config = URLSessionConfiguration.default
            config.timeoutIntervalForRequest = 20
            config.timeoutIntervalForResource = 30
            self.session = URLSession(configuration: config, delegate: NoRedirectDelegate(), delegateQueue: nil)
        }
    }

    func data(for request: URLRequest) async throws -> (Data, HTTPURLResponse) {
        let (data, response) = try await session.data(for: request)
        guard let http = response as? HTTPURLResponse else {
            throw APIError.serverUnreachable
        }
        return (data, http)
    }
}

enum RefreshOutcome: Equatable, Sendable {
    case success(SessionTokens)
    case unauthorized
    case transientFailure
}

/// Single-flight JWT refresh coordinator.
/// Coalesces concurrent 401 responses so a rotated refresh token is never reused
/// (which would trigger backend reuse detection and revoke all sessions).
actor TokenRefreshCoordinator {
    typealias RefreshExecutor = @Sendable (String) async -> RefreshOutcome

    private let sessionStore: SessionStorage
    private let refreshExecutor: RefreshExecutor
    private let onSessionExpired: @Sendable () async -> Void
    private var inFlightTask: Task<RefreshOutcome, Never>?

    init(
        sessionStore: SessionStorage,
        refreshExecutor: @escaping RefreshExecutor,
        onSessionExpired: @escaping @Sendable () async -> Void = {}
    ) {
        self.sessionStore = sessionStore
        self.refreshExecutor = refreshExecutor
        self.onSessionExpired = onSessionExpired
    }

    func refreshIfNeeded(failedAccessToken: String?) async -> RefreshOutcome {
        if let existingTask = inFlightTask {
            return await existingTask.value
        }

        guard let current = sessionStore.currentTokens() else {
            return .unauthorized
        }
        if let failedAccessToken, !failedAccessToken.isEmpty, current.accessToken != failedAccessToken {
            return .success(current)
        }

        let startingRefresh = current.refreshToken
        let task = Task<RefreshOutcome, Never> { [sessionStore, refreshExecutor, onSessionExpired] in
            let outcome = await refreshExecutor(startingRefresh)
            switch outcome {
            case .success(let refreshed):
                // Guard against concurrent logout or account switch while refresh was in flight.
                guard sessionStore.currentTokens()?.refreshToken == startingRefresh else {
                    return .unauthorized
                }
                sessionStore.saveTokens(refreshed)
                return .success(refreshed)
            case .unauthorized:
                if sessionStore.currentTokens()?.refreshToken == startingRefresh {
                    sessionStore.clearTokens()
                    await onSessionExpired()
                }
                return .unauthorized
            case .transientFailure:
                return .transientFailure
            }
        }

        inFlightTask = task
        let result = await task.value
        inFlightTask = nil
        return result
    }
}

final class RecuraAPIClient: Sendable {
    private let transport: HTTPTransport
    private let sessionStore: SessionStorage
    private let refreshCoordinator: TokenRefreshCoordinator

    init(
        sessionStore: SessionStorage,
        transport: HTTPTransport = URLSessionHTTPTransport(),
        deviceNameProvider: @escaping @Sendable () -> String,
        onSessionExpired: @escaping @Sendable () async -> Void = {}
    ) {
        self.transport = transport
        self.sessionStore = sessionStore
        self.refreshCoordinator = TokenRefreshCoordinator(
            sessionStore: sessionStore,
            refreshExecutor: { refreshToken in
                await Self.executeRefresh(
                    refreshToken: refreshToken,
                    sessionStore: sessionStore,
                    transport: transport,
                    deviceName: deviceNameProvider()
                )
            },
            onSessionExpired: onSessionExpired
        )
    }

    /// Direct health check before a server URL is persisted. Still enforces HTTPS / LAN HTTP policy.
    func checkHealth(normalizedBaseUrl: String, allowLanHttp: Bool) async throws -> HealthDTO {
        guard case .valid(let validBase, _) = ServerUrlValidator.validate(normalizedBaseUrl, allowLanHttp: allowLanHttp),
              let url = URL(string: "\(validBase)/api/v1/health")
        else {
            throw APIError.transportRejected
        }
        var request = URLRequest(url: url)
        request.httpMethod = "GET"
        request.setValue("application/json", forHTTPHeaderField: "Accept")

        let (data, response): (Data, HTTPURLResponse)
        do {
            (data, response) = try await transport.data(for: request)
        } catch {
            throw APIError.serverUnreachable
        }
        guard (200...299).contains(response.statusCode),
              let health = try? JSONDecoder().decode(HealthDTO.self, from: data)
        else {
            throw APIError.notRecuraServer
        }
        return health
    }

    func send<Response: Decodable>(
        method: String,
        path: String,
        queryItems: [URLQueryItem] = [],
        body: (any Encodable)? = nil,
        authenticated: Bool = true
    ) async throws -> Response {
        let data = try await sendRaw(
            method: method,
            path: path,
            queryItems: queryItems,
            body: body,
            authenticated: authenticated
        )
        do {
            return try JSONDecoder().decode(Response.self, from: data)
        } catch {
            throw APIError.serverMessage("Unexpected server response")
        }
    }

    func sendNoContent(
        method: String,
        path: String,
        queryItems: [URLQueryItem] = [],
        body: (any Encodable)? = nil,
        authenticated: Bool = true
    ) async throws {
        _ = try await sendRaw(
            method: method,
            path: path,
            queryItems: queryItems,
            body: body,
            authenticated: authenticated
        )
    }

    func downloadData(
        path: String,
        queryItems: [URLQueryItem] = []
    ) async throws -> Data {
        try await sendRaw(
            method: "GET",
            path: path,
            queryItems: queryItems,
            body: nil,
            authenticated: true
        )
    }

    func postRawJSON<Response: Decodable>(
        path: String,
        rawJSONData: Data
    ) async throws -> Response {
        let data = try await sendRawData(
            method: "POST",
            path: path,
            queryItems: [],
            rawBody: rawJSONData,
            authenticated: true
        )
        do {
            return try JSONDecoder().decode(Response.self, from: data)
        } catch {
            throw APIError.serverMessage("Unexpected server response")
        }
    }

    private func sendRaw(
        method: String,
        path: String,
        queryItems: [URLQueryItem],
        body: (any Encodable)?,
        authenticated: Bool
    ) async throws -> Data {
        let encodedBody = try body.map { try JSONEncoder().encode(AnyEncodable($0)) }
        return try await sendRawData(
            method: method,
            path: path,
            queryItems: queryItems,
            rawBody: encodedBody,
            authenticated: authenticated
        )
    }

    private func sendRawData(
        method: String,
        path: String,
        queryItems: [URLQueryItem],
        rawBody: Data?,
        authenticated: Bool
    ) async throws -> Data {
        let baseRequest = try buildRequest(method: method, path: path, queryItems: queryItems, rawBody: rawBody)
        var firstRequest = baseRequest
        let initialToken = authenticated ? sessionStore.currentTokens()?.accessToken : nil
        if let initialToken, !initialToken.isEmpty {
            firstRequest.setValue("Bearer \(initialToken)", forHTTPHeaderField: "Authorization")
        }

        let (data, response) = try await performTransport(firstRequest)
        if response.statusCode == 401, authenticated {
            switch await refreshCoordinator.refreshIfNeeded(failedAccessToken: initialToken) {
            case .success(let refreshed):
                var retryRequest = baseRequest
                retryRequest.setValue("Bearer \(refreshed.accessToken)", forHTTPHeaderField: "Authorization")
                let (retryData, retryResponse) = try await performTransport(retryRequest)
                if (200...299).contains(retryResponse.statusCode) {
                    return retryData
                }
                throw mapError(statusCode: retryResponse.statusCode, data: retryData)
            case .unauthorized:
                throw APIError.sessionExpired
            case .transientFailure:
                throw APIError.serverUnreachable
            }
        }

        if (200...299).contains(response.statusCode) {
            return data
        }
        throw mapError(statusCode: response.statusCode, data: data)
    }

    private func buildRequest(
        method: String,
        path: String,
        queryItems: [URLQueryItem],
        rawBody: Data?
    ) throws -> URLRequest {
        guard let config = sessionStore.currentServerConfig(),
              case .valid(let validBase, _) = ServerUrlValidator.validate(config.baseUrl, allowLanHttp: config.allowLanHttp)
        else {
            throw APIError.transportRejected
        }

        let cleanPath = path.hasPrefix("/") ? path : "/\(path)"
        guard var components = URLComponents(string: "\(validBase)\(cleanPath)") else {
            throw APIError.transportRejected
        }
        if !queryItems.isEmpty {
            components.queryItems = queryItems
        }
        guard let url = components.url else {
            throw APIError.transportRejected
        }

        var request = URLRequest(url: url)
        request.httpMethod = method
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        if let rawBody {
            request.setValue("application/json; charset=utf-8", forHTTPHeaderField: "Content-Type")
            request.httpBody = rawBody
        }
        return request
    }

    private func performTransport(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
        do {
            return try await transport.data(for: request)
        } catch let error as APIError {
            throw error
        } catch {
            throw APIError.serverUnreachable
        }
    }

    private func mapError(statusCode: Int, data: Data) -> APIError {
        let problem = try? JSONDecoder().decode(ProblemDetailsDTO.self, from: data)
        let message = problem?.firstMessage

        switch statusCode {
        case 401:
            if let message, message.localizedCaseInsensitiveContains("refresh") {
                return .sessionExpired
            }
            return .invalidCredentials
        case 403:
            return .forbidden
        case 409:
            return .emailAlreadyRegistered
        case 429:
            return .rateLimited
        default:
            return .serverMessage(message ?? "HTTP \(statusCode)")
        }
    }

    private static func executeRefresh(
        refreshToken: String,
        sessionStore: SessionStorage,
        transport: HTTPTransport,
        deviceName: String
    ) async -> RefreshOutcome {
        guard let config = sessionStore.currentServerConfig(),
              case .valid(let validBase, _) = ServerUrlValidator.validate(config.baseUrl, allowLanHttp: config.allowLanHttp),
              let url = URL(string: "\(validBase)/api/v1/auth/refresh")
        else {
            return .transientFailure
        }
        var request = URLRequest(url: url)
        request.httpMethod = "POST"
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        request.setValue("application/json; charset=utf-8", forHTTPHeaderField: "Content-Type")
        guard let payload = try? JSONEncoder().encode(
            RefreshRequestDTO(refreshToken: refreshToken, deviceName: deviceName)
        ) else {
            return .transientFailure
        }
        request.httpBody = payload

        let (data, response): (Data, HTTPURLResponse)
        do {
            (data, response) = try await transport.data(for: request)
        } catch {
            return .transientFailure
        }
        if (200...299).contains(response.statusCode),
           let auth = try? JSONDecoder().decode(AuthResponseDTO.self, from: data) {
            return .success(SessionTokens(accessToken: auth.accessToken, refreshToken: auth.refreshToken))
        }
        if response.statusCode == 401 || response.statusCode == 403 {
            return .unauthorized
        }
        return .transientFailure
    }
}

private struct AnyEncodable: Encodable {
    private let encodeImpl: (Encoder) throws -> Void

    init(_ value: any Encodable) {
        self.encodeImpl = value.encode(to:)
    }

    func encode(to encoder: Encoder) throws {
        try encodeImpl(encoder)
    }
}

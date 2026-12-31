import Foundation
import LocalAuthentication
import Security

struct ServerConfig: Codable, Equatable, Sendable {
    let baseUrl: String
    let allowLanHttp: Bool
}

struct SessionTokens: Codable, Equatable, Sendable {
    let accessToken: String
    let refreshToken: String
}

protocol SessionStorage: Sendable {
    func currentServerConfig() -> ServerConfig?
    func saveServerConfig(_ config: ServerConfig)
    func clearServerConfig()
    func currentTokens() -> SessionTokens?
    func saveTokens(_ tokens: SessionTokens)
    func clearTokens()
}

/// Persists non-secret server URL in UserDefaults and JWT tokens in Keychain (`AfterFirstUnlockThisDeviceOnly`).
final class KeychainSessionStore: SessionStorage, @unchecked Sendable {
    private let service: String
    private let tokensAccount = "session_tokens"
    private let serverConfigKey = "recura.serverConfig"
    private let defaults: UserDefaults
    private let lock = NSLock()

    init(
        service: String = Bundle.main.bundleIdentifier ?? "io.github.mily260.recura",
        defaults: UserDefaults = .standard
    ) {
        self.service = service
        self.defaults = defaults
    }

    func currentServerConfig() -> ServerConfig? {
        lock.withLock {
            guard let data = defaults.data(forKey: serverConfigKey) else { return nil }
            return try? JSONDecoder().decode(ServerConfig.self, from: data)
        }
    }

    func saveServerConfig(_ config: ServerConfig) {
        lock.withLock {
            if let data = try? JSONEncoder().encode(config) {
                defaults.set(data, forKey: serverConfigKey)
            }
        }
    }

    func clearServerConfig() {
        lock.withLock {
            defaults.removeObject(forKey: serverConfigKey)
        }
    }

    func currentTokens() -> SessionTokens? {
        lock.withLock {
            var query = baseKeychainQuery()
            query[kSecReturnData as String] = true
            query[kSecMatchLimit as String] = kSecMatchLimitOne

            var item: CFTypeRef?
            let status = SecItemCopyMatching(query as CFDictionary, &item)
            guard status == errSecSuccess, let data = item as? Data else { return nil }
            return try? JSONDecoder().decode(SessionTokens.self, from: data)
        }
    }

    func saveTokens(_ tokens: SessionTokens) {
        lock.withLock {
            guard let data = try? JSONEncoder().encode(tokens) else { return }
            let query = baseKeychainQuery()
            let updateAttributes: [String: Any] = [
                kSecValueData as String: data,
                kSecAttrAccessible as String: kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly,
            ]
            let updateStatus = SecItemUpdate(query as CFDictionary, updateAttributes as CFDictionary)
            if updateStatus == errSecItemNotFound {
                var addAttributes = query
                addAttributes.merge(updateAttributes) { _, new in new }
                _ = SecItemAdd(addAttributes as CFDictionary, nil)
            }
        }
    }

    func clearTokens() {
        lock.withLock {
            _ = SecItemDelete(baseKeychainQuery() as CFDictionary)
        }
    }

    private func baseKeychainQuery() -> [String: Any] {
        [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrService as String: service,
            kSecAttrAccount as String: tokensAccount,
        ]
    }
}

enum BiometryKind: Sendable {
    case faceID
    case touchID
    case passcode
    case unavailable

    var systemImage: String {
        switch self {
        case .faceID: "faceid"
        case .touchID: "touchid"
        case .passcode, .unavailable: "lock.fill"
        }
    }
}

enum BiometricAuthenticator {
    static func currentKind() -> BiometryKind {
        let context = LAContext()
        var error: NSError?
        guard context.canEvaluatePolicy(.deviceOwnerAuthentication, error: &error) else {
            return .unavailable
        }
        switch context.biometryType {
        case .faceID: return .faceID
        case .touchID: return .touchID
        default: return .passcode
        }
    }

    static var isAvailable: Bool {
        currentKind() != .unavailable
    }

    static func authenticate(reason: String) async -> Bool {
        let context = LAContext()
        var error: NSError?
        guard context.canEvaluatePolicy(.deviceOwnerAuthentication, error: &error) else {
            return false
        }
        do {
            return try await context.evaluatePolicy(.deviceOwnerAuthentication, localizedReason: reason)
        } catch {
            return false
        }
    }
}

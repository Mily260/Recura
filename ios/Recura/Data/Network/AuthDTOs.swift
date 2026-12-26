import Foundation

struct HealthDTO: Codable, Equatable, Sendable {
    let status: String
    let service: String
    let timestampUtc: String?
}

struct AuthConfigDTO: Codable, Equatable, Sendable {
    let allowRegistration: Bool
    let passwordResetEnabled: Bool

    init(allowRegistration: Bool, passwordResetEnabled: Bool = false) {
        self.allowRegistration = allowRegistration
        self.passwordResetEnabled = passwordResetEnabled
    }

    init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        allowRegistration = try container.decode(Bool.self, forKey: .allowRegistration)
        passwordResetEnabled = try container.decodeIfPresent(Bool.self, forKey: .passwordResetEnabled) ?? false
    }
}

struct PublicOidcProviderDTO: Codable, Equatable, Identifiable, Sendable {
    let id: String
    let slug: String
    let displayName: String
}

struct LoginRequestDTO: Codable, Sendable {
    let email: String
    let password: String
    let deviceName: String?
}

struct RegisterRequestDTO: Codable, Sendable {
    let email: String
    let password: String
    let deviceName: String?
}

struct RefreshRequestDTO: Codable, Sendable {
    let refreshToken: String
    let deviceName: String?
}

struct LogoutRequestDTO: Codable, Sendable {
    let refreshToken: String
}

struct ForgotPasswordRequestDTO: Codable, Sendable {
    let email: String
}

struct OidcExchangeRequestDTO: Codable, Sendable {
    let code: String
    let deviceName: String?
}

struct UserProfileDTO: Codable, Equatable, Sendable {
    let id: String
    let email: String
    let baseCurrency: String
    let timezone: String
    let locale: String
    let notifyTimeLocal: String
    let createdAt: String
    let updatedAt: String
    let isAdmin: Bool

    init(
        id: String,
        email: String,
        baseCurrency: String,
        timezone: String,
        locale: String,
        notifyTimeLocal: String,
        createdAt: String,
        updatedAt: String,
        isAdmin: Bool = false
    ) {
        self.id = id
        self.email = email
        self.baseCurrency = baseCurrency
        self.timezone = timezone
        self.locale = locale
        self.notifyTimeLocal = notifyTimeLocal
        self.createdAt = createdAt
        self.updatedAt = updatedAt
        self.isAdmin = isAdmin
    }

    init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        id = try container.decode(String.self, forKey: .id)
        email = try container.decode(String.self, forKey: .email)
        baseCurrency = try container.decode(String.self, forKey: .baseCurrency)
        timezone = try container.decode(String.self, forKey: .timezone)
        locale = try container.decode(String.self, forKey: .locale)
        notifyTimeLocal = try container.decode(String.self, forKey: .notifyTimeLocal)
        createdAt = try container.decode(String.self, forKey: .createdAt)
        updatedAt = try container.decode(String.self, forKey: .updatedAt)
        isAdmin = try container.decodeIfPresent(Bool.self, forKey: .isAdmin) ?? false
    }
}

struct AuthResponseDTO: Codable, Equatable, Sendable {
    let accessToken: String
    let accessTokenExpiresAt: String
    let refreshToken: String
    let refreshTokenExpiresAt: String
    let user: UserProfileDTO
}

struct ProblemDetailsDTO: Codable, Equatable, Sendable {
    let title: String?
    let detail: String?
    let status: Int?
    let errors: [String: [String]]?

    var firstMessage: String? {
        if let fieldMessage = errors?.values.joined().first(where: { !$0.trimmingCharacters(in: .whitespaces).isEmpty }) {
            return fieldMessage
        }
        if let detail, !detail.trimmingCharacters(in: .whitespaces).isEmpty {
            return detail
        }
        if let title, !title.trimmingCharacters(in: .whitespaces).isEmpty {
            return title
        }
        return nil
    }
}

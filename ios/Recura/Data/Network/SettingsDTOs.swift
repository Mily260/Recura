import Foundation

struct UpdateProfileRequestDTO: Codable, Equatable, Sendable {
    let baseCurrency: String
    let timezone: String
    let locale: String
    let notifyTimeLocal: String
}

struct CategoryRequestDTO: Codable, Equatable, Sendable {
    let name: String
    let colorHex: String
    let icon: String?
    let monthlyBudgetLimit: DecimalNumber?

    init(
        name: String,
        colorHex: String,
        icon: String? = nil,
        monthlyBudgetLimit: DecimalNumber? = nil
    ) {
        self.name = name
        self.colorHex = colorHex
        self.icon = icon
        self.monthlyBudgetLimit = monthlyBudgetLimit
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(name, forKey: .name)
        try c.encode(colorHex, forKey: .colorHex)
        try c.encodeIfPresent(icon, forKey: .icon)
        try c.encode(monthlyBudgetLimit, forKey: .monthlyBudgetLimit)
    }
}

enum NotificationLogKind: Codable, Equatable, Sendable {
    case renewal
    case trialEnding
    case cardExpiring
    case usageAudit
    case monthlySummary
    case yearlySummary
    case budgetExceeded
    case contractNotice
    case unknown(String)

    var rawValue: String {
        switch self {
        case .renewal: "Renewal"
        case .trialEnding: "TrialEnding"
        case .cardExpiring: "CardExpiring"
        case .usageAudit: "UsageAudit"
        case .monthlySummary: "MonthlySummary"
        case .yearlySummary: "YearlySummary"
        case .budgetExceeded: "BudgetExceeded"
        case .contractNotice: "ContractNotice"
        case .unknown(let value): value
        }
    }

    init(rawString: String) {
        switch rawString {
        case "Renewal": self = .renewal
        case "TrialEnding": self = .trialEnding
        case "CardExpiring": self = .cardExpiring
        case "UsageAudit": self = .usageAudit
        case "MonthlySummary": self = .monthlySummary
        case "YearlySummary": self = .yearlySummary
        case "BudgetExceeded": self = .budgetExceeded
        case "ContractNotice": self = .contractNotice
        default: self = .unknown(rawString)
        }
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.singleValueContainer()
        let raw = try c.decode(String.self)
        self.init(rawString: raw)
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.singleValueContainer()
        try c.encode(rawValue)
    }
}

struct PaymentMethodRequestDTO: Codable, Equatable, Sendable {
    let name: String
    let type: String
    let expiryMonth: Int?
    let expiryYear: Int?
}

struct NotificationConfigDTO: Codable, Equatable, Sendable {
    let smtpConfigured: Bool
    let webPushConfigured: Bool
    let webPushPublicKey: String?
    let allowLanHttpWebhooks: Bool

    init(
        smtpConfigured: Bool = false,
        webPushConfigured: Bool = false,
        webPushPublicKey: String? = nil,
        allowLanHttpWebhooks: Bool = false
    ) {
        self.smtpConfigured = smtpConfigured
        self.webPushConfigured = webPushConfigured
        self.webPushPublicKey = webPushPublicKey
        self.allowLanHttpWebhooks = allowLanHttpWebhooks
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        smtpConfigured = try c.decodeIfPresent(Bool.self, forKey: .smtpConfigured) ?? false
        webPushConfigured = try c.decodeIfPresent(Bool.self, forKey: .webPushConfigured) ?? false
        webPushPublicKey = try c.decodeIfPresent(String.self, forKey: .webPushPublicKey)
        allowLanHttpWebhooks = try c.decodeIfPresent(Bool.self, forKey: .allowLanHttpWebhooks) ?? false
    }
}

struct NotificationChannelDTO: Codable, Equatable, Identifiable, Sendable {
    let id: String
    let type: String
    let isEnabled: Bool
    let configJson: String
    let createdAt: String
    let updatedAt: String
}

struct UpsertNotificationChannelRequestDTO: Codable, Equatable, Sendable {
    let type: String
    let isEnabled: Bool
    let configJson: String?
}

struct UpdateNotificationChannelRequestDTO: Codable, Equatable, Sendable {
    let isEnabled: Bool
    let configJson: String?
}

struct NotificationTestDTO: Codable, Equatable, Sendable {
    let success: Bool
    let errorMessage: String?
}

struct NotificationSummaryPreferencesDTO: Codable, Equatable, Sendable {
    let monthlySummaryEnabled: Bool
    let yearlySummaryEnabled: Bool

    init(monthlySummaryEnabled: Bool = false, yearlySummaryEnabled: Bool = false) {
        self.monthlySummaryEnabled = monthlySummaryEnabled
        self.yearlySummaryEnabled = yearlySummaryEnabled
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        monthlySummaryEnabled = try c.decodeIfPresent(Bool.self, forKey: .monthlySummaryEnabled) ?? false
        yearlySummaryEnabled = try c.decodeIfPresent(Bool.self, forKey: .yearlySummaryEnabled) ?? false
    }
}

struct EmailChannelConfigDTO: Codable, Equatable, Sendable {
    let email: String?

    init(email: String? = nil) {
        self.email = email
    }
}

struct WebhookChannelConfigDTO: Codable, Equatable, Sendable {
    let url: String
    let preset: String
    let chatId: String?
    let token: String?
    let hasToken: Bool

    init(
        url: String = "",
        preset: String = "Generic",
        chatId: String? = nil,
        token: String? = nil,
        hasToken: Bool = false
    ) {
        self.url = url
        self.preset = preset
        self.chatId = chatId
        self.token = token
        self.hasToken = hasToken
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        url = try c.decodeIfPresent(String.self, forKey: .url) ?? ""
        preset = try c.decodeIfPresent(String.self, forKey: .preset) ?? "Generic"
        chatId = try c.decodeIfPresent(String.self, forKey: .chatId)
        token = try c.decodeIfPresent(String.self, forKey: .token)
        hasToken = try c.decodeIfPresent(Bool.self, forKey: .hasToken) ?? false
    }
}

struct ApiTokenDTO: Codable, Equatable, Identifiable, Sendable {
    let id: String
    let name: String
    let tokenPrefix: String
    let scope: String
    let expiresAt: String?
    let lastUsedAt: String?
    let createdAt: String
}

struct CreateApiTokenRequestDTO: Codable, Equatable, Sendable {
    let name: String
    let scope: String
    let expiresInDays: Int?
}

struct CreateApiTokenResponseDTO: Codable, Equatable, Sendable {
    let token: ApiTokenDTO
    let plaintextToken: String
}

struct AdminOidcProviderDTO: Codable, Equatable, Identifiable, Sendable {
    let id: String
    let slug: String
    let displayName: String
    let issuer: String
    let clientId: String
    let hasClientSecret: Bool
    let scopes: String
    let isEnabled: Bool
    let autoRegister: Bool
    let createdAt: String
    let updatedAt: String

    init(
        id: String,
        slug: String,
        displayName: String,
        issuer: String,
        clientId: String,
        hasClientSecret: Bool = false,
        scopes: String = "openid profile email",
        isEnabled: Bool = true,
        autoRegister: Bool = true,
        createdAt: String = "",
        updatedAt: String = ""
    ) {
        self.id = id
        self.slug = slug
        self.displayName = displayName
        self.issuer = issuer
        self.clientId = clientId
        self.hasClientSecret = hasClientSecret
        self.scopes = scopes
        self.isEnabled = isEnabled
        self.autoRegister = autoRegister
        self.createdAt = createdAt
        self.updatedAt = updatedAt
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        id = try c.decode(String.self, forKey: .id)
        slug = try c.decode(String.self, forKey: .slug)
        displayName = try c.decode(String.self, forKey: .displayName)
        issuer = try c.decode(String.self, forKey: .issuer)
        clientId = try c.decode(String.self, forKey: .clientId)
        hasClientSecret = try c.decodeIfPresent(Bool.self, forKey: .hasClientSecret) ?? false
        scopes = try c.decodeIfPresent(String.self, forKey: .scopes) ?? "openid profile email"
        isEnabled = try c.decodeIfPresent(Bool.self, forKey: .isEnabled) ?? true
        autoRegister = try c.decodeIfPresent(Bool.self, forKey: .autoRegister) ?? true
        createdAt = try c.decodeIfPresent(String.self, forKey: .createdAt) ?? ""
        updatedAt = try c.decodeIfPresent(String.self, forKey: .updatedAt) ?? ""
    }
}

struct UpsertOidcProviderRequestDTO: Codable, Equatable, Sendable {
    let slug: String
    let displayName: String
    let issuer: String
    let clientId: String
    let clientSecret: String?
    let clearClientSecret: Bool
    let scopes: String
    let isEnabled: Bool
    let autoRegister: Bool
}

struct ImportDataResponseDTO: Codable, Equatable, Sendable {
    let mode: String
    let categoriesImported: Int
    let paymentMethodsImported: Int
    let subscriptionsImported: Int
    let paymentRecordsImported: Int
    let paymentRecordsSkipped: Int
}

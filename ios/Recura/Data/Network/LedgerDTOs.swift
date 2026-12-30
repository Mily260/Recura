import Foundation

struct CategoryBreakdownItemDTO: Codable, Equatable, Identifiable, Sendable {
    let categoryId: String?
    let categoryName: String
    let colorHex: String
    let monthlyAmount: DecimalNumber
    let yearlyAmount: DecimalNumber
    let percentage: DecimalNumber
    let subscriptionCount: Int

    var id: String { categoryId ?? "uncategorized-\(categoryName)" }
}

struct UpcomingPaymentItemDTO: Codable, Equatable, Identifiable, Sendable {
    let subscriptionId: String
    let name: String
    let icon: String?
    let status: String
    let dueDate: CalendarDate
    let daysUntilDue: Int
    let amountOriginal: DecimalNumber
    let currencyOriginal: String
    let amountBase: DecimalNumber?
    let isTrialEnding: Bool

    var id: String { "\(subscriptionId)-\(dueDate.isoString)" }

    init(
        subscriptionId: String,
        name: String,
        icon: String? = nil,
        status: String,
        dueDate: CalendarDate,
        daysUntilDue: Int,
        amountOriginal: DecimalNumber,
        currencyOriginal: String,
        amountBase: DecimalNumber? = nil,
        isTrialEnding: Bool = false
    ) {
        self.subscriptionId = subscriptionId
        self.name = name
        self.icon = icon
        self.status = status
        self.dueDate = dueDate
        self.daysUntilDue = daysUntilDue
        self.amountOriginal = amountOriginal
        self.currencyOriginal = currencyOriginal
        self.amountBase = amountBase
        self.isTrialEnding = isTrialEnding
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        subscriptionId = try c.decode(String.self, forKey: .subscriptionId)
        name = try c.decode(String.self, forKey: .name)
        icon = try c.decodeIfPresent(String.self, forKey: .icon)
        status = try c.decode(String.self, forKey: .status)
        dueDate = try c.decode(CalendarDate.self, forKey: .dueDate)
        daysUntilDue = try c.decode(Int.self, forKey: .daysUntilDue)
        amountOriginal = try c.decode(DecimalNumber.self, forKey: .amountOriginal)
        currencyOriginal = try c.decode(String.self, forKey: .currencyOriginal)
        amountBase = try c.decodeIfPresent(DecimalNumber.self, forKey: .amountBase)
        isTrialEnding = try c.decodeIfPresent(Bool.self, forKey: .isTrialEnding) ?? false
    }
}

struct DashboardDTO: Codable, Equatable, Sendable {
    let baseCurrency: String
    let asOfDate: CalendarDate
    let exchangeRateDate: CalendarDate?
    let missingCurrencies: [String]
    let normalizedMonthlyTotal: DecimalNumber
    let normalizedYearlyTotal: DecimalNumber
    let currentMonthSpent: DecimalNumber
    let currentMonthRemaining: DecimalNumber
    let activeSubscriptionsCount: Int
    let trialSubscriptionsCount: Int
    let categoryBreakdown: [CategoryBreakdownItemDTO]
    let upcoming7Days: [UpcomingPaymentItemDTO]
    let upcoming30Days: [UpcomingPaymentItemDTO]
    let underReviewCount: Int
    let underReviewMonthlyTotal: DecimalNumber

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        baseCurrency = try c.decode(String.self, forKey: .baseCurrency)
        asOfDate = try c.decode(CalendarDate.self, forKey: .asOfDate)
        exchangeRateDate = try c.decodeIfPresent(CalendarDate.self, forKey: .exchangeRateDate)
        missingCurrencies = try c.decodeIfPresent([String].self, forKey: .missingCurrencies) ?? []
        normalizedMonthlyTotal = try c.decode(DecimalNumber.self, forKey: .normalizedMonthlyTotal)
        normalizedYearlyTotal = try c.decode(DecimalNumber.self, forKey: .normalizedYearlyTotal)
        currentMonthSpent = try c.decode(DecimalNumber.self, forKey: .currentMonthSpent)
        currentMonthRemaining = try c.decode(DecimalNumber.self, forKey: .currentMonthRemaining)
        activeSubscriptionsCount = try c.decode(Int.self, forKey: .activeSubscriptionsCount)
        trialSubscriptionsCount = try c.decode(Int.self, forKey: .trialSubscriptionsCount)
        categoryBreakdown = try c.decodeIfPresent([CategoryBreakdownItemDTO].self, forKey: .categoryBreakdown) ?? []
        upcoming7Days = try c.decodeIfPresent([UpcomingPaymentItemDTO].self, forKey: .upcoming7Days) ?? []
        upcoming30Days = try c.decodeIfPresent([UpcomingPaymentItemDTO].self, forKey: .upcoming30Days) ?? []
        underReviewCount = try c.decodeIfPresent(Int.self, forKey: .underReviewCount) ?? 0
        underReviewMonthlyTotal = try c.decodeIfPresent(DecimalNumber.self, forKey: .underReviewMonthlyTotal) ?? DecimalNumber(0)
    }
}

struct SubscriptionDTO: Codable, Equatable, Identifiable, Sendable {
    let id: String
    let name: String
    let notes: String?
    let icon: String?
    let catalogSlug: String?
    let categoryId: String?
    let categoryName: String?
    let categoryColorHex: String?
    let paymentMethodId: String?
    let paymentMethodName: String?
    let status: String
    let amount: DecimalNumber
    let currency: String
    let intervalUnit: String
    let intervalCount: Int
    let billingAnchorDate: CalendarDate
    let nextBillingDate: CalendarDate
    let trialEndDate: CalendarDate?
    let notifyDaysBefore: Int
    let cancelUrl: String?
    let createdAt: String
    let updatedAt: String
    let promoAmount: DecimalNumber?
    let promoEndsOn: CalendarDate?
    let isUnderReview: Bool
    let auditIntervalMonths: Int?
    let lastAuditedAt: String?
    let nextAuditDate: CalendarDate?
    let cancelledAt: String?

    init(
        id: String,
        name: String,
        notes: String?,
        icon: String?,
        catalogSlug: String?,
        categoryId: String?,
        categoryName: String?,
        categoryColorHex: String?,
        paymentMethodId: String?,
        paymentMethodName: String?,
        status: String,
        amount: DecimalNumber,
        currency: String,
        intervalUnit: String,
        intervalCount: Int,
        billingAnchorDate: CalendarDate,
        nextBillingDate: CalendarDate,
        trialEndDate: CalendarDate?,
        notifyDaysBefore: Int,
        cancelUrl: String?,
        createdAt: String,
        updatedAt: String,
        promoAmount: DecimalNumber?,
        promoEndsOn: CalendarDate?,
        isUnderReview: Bool = false,
        auditIntervalMonths: Int? = nil,
        lastAuditedAt: String? = nil,
        nextAuditDate: CalendarDate? = nil,
        cancelledAt: String? = nil
    ) {
        self.id = id
        self.name = name
        self.notes = notes
        self.icon = icon
        self.catalogSlug = catalogSlug
        self.categoryId = categoryId
        self.categoryName = categoryName
        self.categoryColorHex = categoryColorHex
        self.paymentMethodId = paymentMethodId
        self.paymentMethodName = paymentMethodName
        self.status = status
        self.amount = amount
        self.currency = currency
        self.intervalUnit = intervalUnit
        self.intervalCount = intervalCount
        self.billingAnchorDate = billingAnchorDate
        self.nextBillingDate = nextBillingDate
        self.trialEndDate = trialEndDate
        self.notifyDaysBefore = notifyDaysBefore
        self.cancelUrl = cancelUrl
        self.createdAt = createdAt
        self.updatedAt = updatedAt
        self.promoAmount = promoAmount
        self.promoEndsOn = promoEndsOn
        self.isUnderReview = isUnderReview
        self.auditIntervalMonths = auditIntervalMonths
        self.lastAuditedAt = lastAuditedAt
        self.nextAuditDate = nextAuditDate
        self.cancelledAt = cancelledAt
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        id = try c.decode(String.self, forKey: .id)
        name = try c.decode(String.self, forKey: .name)
        notes = try c.decodeIfPresent(String.self, forKey: .notes)
        icon = try c.decodeIfPresent(String.self, forKey: .icon)
        catalogSlug = try c.decodeIfPresent(String.self, forKey: .catalogSlug)
        categoryId = try c.decodeIfPresent(String.self, forKey: .categoryId)
        categoryName = try c.decodeIfPresent(String.self, forKey: .categoryName)
        categoryColorHex = try c.decodeIfPresent(String.self, forKey: .categoryColorHex)
        paymentMethodId = try c.decodeIfPresent(String.self, forKey: .paymentMethodId)
        paymentMethodName = try c.decodeIfPresent(String.self, forKey: .paymentMethodName)
        status = try c.decode(String.self, forKey: .status)
        amount = try c.decode(DecimalNumber.self, forKey: .amount)
        currency = try c.decode(String.self, forKey: .currency)
        intervalUnit = try c.decode(String.self, forKey: .intervalUnit)
        intervalCount = try c.decode(Int.self, forKey: .intervalCount)
        billingAnchorDate = try c.decode(CalendarDate.self, forKey: .billingAnchorDate)
        nextBillingDate = try c.decode(CalendarDate.self, forKey: .nextBillingDate)
        trialEndDate = try c.decodeIfPresent(CalendarDate.self, forKey: .trialEndDate)
        notifyDaysBefore = try c.decode(Int.self, forKey: .notifyDaysBefore)
        cancelUrl = try c.decodeIfPresent(String.self, forKey: .cancelUrl)
        createdAt = try c.decode(String.self, forKey: .createdAt)
        updatedAt = try c.decode(String.self, forKey: .updatedAt)
        promoAmount = try c.decodeIfPresent(DecimalNumber.self, forKey: .promoAmount)
        promoEndsOn = try c.decodeIfPresent(CalendarDate.self, forKey: .promoEndsOn)
        isUnderReview = try c.decodeIfPresent(Bool.self, forKey: .isUnderReview) ?? false
        auditIntervalMonths = try c.decodeIfPresent(Int.self, forKey: .auditIntervalMonths)
        lastAuditedAt = try c.decodeIfPresent(String.self, forKey: .lastAuditedAt)
        nextAuditDate = try c.decodeIfPresent(CalendarDate.self, forKey: .nextAuditDate)
        cancelledAt = try c.decodeIfPresent(String.self, forKey: .cancelledAt)
    }
}

struct SubscriptionRequestDTO: Codable, Equatable, Sendable {
    let name: String
    let notes: String?
    let icon: String?
    let catalogSlug: String?
    let categoryId: String?
    let paymentMethodId: String?
    let status: String
    let amount: DecimalNumber
    let currency: String
    let intervalUnit: String
    let intervalCount: Int
    let billingAnchorDate: CalendarDate
    let trialEndDate: CalendarDate?
    let notifyDaysBefore: Int
    let cancelUrl: String?
    let promoAmount: DecimalNumber?
    let promoEndsOn: CalendarDate?
    let isUnderReview: Bool
    let auditIntervalMonths: Int?

    init(
        name: String,
        notes: String?,
        icon: String?,
        catalogSlug: String?,
        categoryId: String?,
        paymentMethodId: String?,
        status: String,
        amount: DecimalNumber,
        currency: String,
        intervalUnit: String,
        intervalCount: Int,
        billingAnchorDate: CalendarDate,
        trialEndDate: CalendarDate?,
        notifyDaysBefore: Int,
        cancelUrl: String?,
        promoAmount: DecimalNumber?,
        promoEndsOn: CalendarDate?,
        isUnderReview: Bool = false,
        auditIntervalMonths: Int? = nil
    ) {
        self.name = name
        self.notes = notes
        self.icon = icon
        self.catalogSlug = catalogSlug
        self.categoryId = categoryId
        self.paymentMethodId = paymentMethodId
        self.status = status
        self.amount = amount
        self.currency = currency
        self.intervalUnit = intervalUnit
        self.intervalCount = intervalCount
        self.billingAnchorDate = billingAnchorDate
        self.trialEndDate = trialEndDate
        self.notifyDaysBefore = notifyDaysBefore
        self.cancelUrl = cancelUrl
        self.promoAmount = promoAmount
        self.promoEndsOn = promoEndsOn
        self.isUnderReview = isUnderReview
        self.auditIntervalMonths = auditIntervalMonths
    }
}

struct SetSubscriptionReviewRequestDTO: Codable, Equatable, Sendable {
    let isUnderReview: Bool
}

struct BulkSubscriptionReviewRequestDTO: Codable, Equatable, Sendable {
    let subscriptionIds: [String]
    let isUnderReview: Bool
}

struct BulkSubscriptionCancelRequestDTO: Codable, Equatable, Sendable {
    let subscriptionIds: [String]
}

struct BulkSubscriptionActionResponseDTO: Codable, Equatable, Sendable {
    let affectedCount: Int
}

struct CategoryDTO: Codable, Equatable, Identifiable, Sendable {
    let id: String
    let name: String
    let colorHex: String
    let icon: String?
    let updatedAt: String
}

struct PaymentMethodDTO: Codable, Equatable, Identifiable, Sendable {
    let id: String
    let name: String
    let type: String
    let expiryMonth: Int?
    let expiryYear: Int?
    let updatedAt: String
}

struct PaymentRecordDTO: Codable, Equatable, Identifiable, Sendable {
    let id: String
    let subscriptionId: String
    let subscriptionName: String
    let billingDate: CalendarDate
    let amountOriginal: DecimalNumber
    let currencyOriginal: String
    let exchangeRateUsed: DecimalNumber
    let amountBase: DecimalNumber
    let currencyBase: String
    let createdAt: String
}

struct PricePointDTO: Codable, Equatable, Identifiable, Sendable {
    let billingDate: CalendarDate
    let amountOriginal: DecimalNumber
    let currencyOriginal: String

    var id: String { "\(billingDate.isoString)-\(amountOriginal.value)" }
}

struct PriceChangeSummaryDTO: Codable, Equatable, Identifiable, Sendable {
    let subscriptionId: String
    let subscriptionName: String
    let previousAmount: DecimalNumber
    let currentAmount: DecimalNumber
    let currency: String
    let percentChange: DecimalNumber
    let changedOn: CalendarDate

    var id: String { "\(subscriptionId)-\(changedOn.isoString)" }
}

struct SubscriptionPriceHistoryDTO: Codable, Equatable, Sendable {
    let subscriptionId: String
    let subscriptionName: String
    let baseCurrency: String
    let lifetimeSpendBase: DecimalNumber
    let paymentCount: Int
    let skippedOtherBaseCurrencyCount: Int
    let points: [PricePointDTO]
    let latestChange: PriceChangeSummaryDTO?

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        subscriptionId = try c.decode(String.self, forKey: .subscriptionId)
        subscriptionName = try c.decode(String.self, forKey: .subscriptionName)
        baseCurrency = try c.decode(String.self, forKey: .baseCurrency)
        lifetimeSpendBase = try c.decode(DecimalNumber.self, forKey: .lifetimeSpendBase)
        paymentCount = try c.decode(Int.self, forKey: .paymentCount)
        skippedOtherBaseCurrencyCount = try c.decodeIfPresent(Int.self, forKey: .skippedOtherBaseCurrencyCount) ?? 0
        points = try c.decodeIfPresent([PricePointDTO].self, forKey: .points) ?? []
        latestChange = try c.decodeIfPresent(PriceChangeSummaryDTO.self, forKey: .latestChange)
    }
}

struct CatalogPlanDTO: Codable, Equatable, Identifiable, Sendable {
    let name: String
    let price: DecimalNumber
    let intervalUnit: String
    let intervalCount: Int

    var id: String { "\(name)-\(intervalUnit)-\(intervalCount)-\(price.value)" }
}

struct CatalogServiceDTO: Codable, Equatable, Identifiable, Sendable {
    let slug: String
    let name: String
    let aliases: [String]
    let category: String
    let icon: String
    let websiteUrl: String
    let cancelUrl: String
    let defaultCurrency: String
    let plans: [CatalogPlanDTO]

    var id: String { slug }

    init(
        slug: String,
        name: String,
        aliases: [String] = [],
        category: String,
        icon: String,
        websiteUrl: String,
        cancelUrl: String,
        defaultCurrency: String,
        plans: [CatalogPlanDTO] = []
    ) {
        self.slug = slug
        self.name = name
        self.aliases = aliases
        self.category = category
        self.icon = icon
        self.websiteUrl = websiteUrl
        self.cancelUrl = cancelUrl
        self.defaultCurrency = defaultCurrency
        self.plans = plans
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        slug = try c.decode(String.self, forKey: .slug)
        name = try c.decode(String.self, forKey: .name)
        aliases = try c.decodeIfPresent([String].self, forKey: .aliases) ?? []
        category = try c.decode(String.self, forKey: .category)
        icon = try c.decode(String.self, forKey: .icon)
        websiteUrl = try c.decodeIfPresent(String.self, forKey: .websiteUrl) ?? ""
        cancelUrl = try c.decodeIfPresent(String.self, forKey: .cancelUrl) ?? ""
        defaultCurrency = try c.decodeIfPresent(String.self, forKey: .defaultCurrency) ?? "PLN"
        plans = try c.decodeIfPresent([CatalogPlanDTO].self, forKey: .plans) ?? []
    }
}

struct CalendarItemDTO: Codable, Equatable, Identifiable, Sendable {
    let subscriptionId: String
    let name: String
    let icon: String?
    let date: CalendarDate
    let amountOriginal: DecimalNumber
    let currencyOriginal: String
    let amountBase: DecimalNumber?
    let kind: String

    var id: String { "\(subscriptionId)-\(date.isoString)-\(kind)" }
}

struct CalendarDTO: Codable, Equatable, Sendable {
    let baseCurrency: String
    let from: CalendarDate
    let to: CalendarDate
    let missingCurrencies: [String]
    let items: [CalendarItemDTO]

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        baseCurrency = try c.decode(String.self, forKey: .baseCurrency)
        from = try c.decode(CalendarDate.self, forKey: .from)
        to = try c.decode(CalendarDate.self, forKey: .to)
        missingCurrencies = try c.decodeIfPresent([String].self, forKey: .missingCurrencies) ?? []
        items = try c.decodeIfPresent([CalendarItemDTO].self, forKey: .items) ?? []
    }
}

struct ForecastMonthDTO: Codable, Equatable, Identifiable, Sendable {
    let month: String
    let totalBase: DecimalNumber

    var id: String { month }
}

struct ForecastDTO: Codable, Equatable, Sendable {
    let baseCurrency: String
    let exchangeRateDate: CalendarDate?
    let missingCurrencies: [String]
    let months: [ForecastMonthDTO]

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        baseCurrency = try c.decode(String.self, forKey: .baseCurrency)
        exchangeRateDate = try c.decodeIfPresent(CalendarDate.self, forKey: .exchangeRateDate)
        missingCurrencies = try c.decodeIfPresent([String].self, forKey: .missingCurrencies) ?? []
        months = try c.decodeIfPresent([ForecastMonthDTO].self, forKey: .months) ?? []
    }
}

struct CalendarFeedStatusDTO: Codable, Equatable, Sendable {
    let enabled: Bool
}

struct CalendarFeedCreatedDTO: Codable, Equatable, Sendable {
    let url: String
}

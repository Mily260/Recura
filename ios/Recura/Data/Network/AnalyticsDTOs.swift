import Foundation

struct WhatIfRequestDTO: Codable, Equatable, Sendable {
    let subscriptionIds: [String]
}

struct WhatIfSelectedItemDTO: Codable, Equatable, Identifiable, Sendable {
    let subscriptionId: String
    let name: String
    let monthlyAmountBase: DecimalNumber
    let yearlyAmountBase: DecimalNumber
    let missingRate: Bool

    var id: String { subscriptionId }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        subscriptionId = try c.decode(String.self, forKey: .subscriptionId)
        name = try c.decode(String.self, forKey: .name)
        monthlyAmountBase = try c.decode(DecimalNumber.self, forKey: .monthlyAmountBase)
        yearlyAmountBase = try c.decode(DecimalNumber.self, forKey: .yearlyAmountBase)
        missingRate = try c.decodeIfPresent(Bool.self, forKey: .missingRate) ?? false
    }
}

struct WhatIfResponseDTO: Codable, Equatable, Sendable {
    let baseCurrency: String
    let asOfDate: CalendarDate
    let exchangeRateDate: CalendarDate?
    let missingCurrencies: [String]
    let currentMonthlyTotal: DecimalNumber
    let currentYearlyTotal: DecimalNumber
    let savingsMonthly: DecimalNumber
    let savingsYearly: DecimalNumber
    let savingsPercent: DecimalNumber
    let projectedMonthlyTotal: DecimalNumber
    let projectedYearlyTotal: DecimalNumber
    let selectedActiveCount: Int
    let selectedItems: [WhatIfSelectedItemDTO]

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        baseCurrency = try c.decode(String.self, forKey: .baseCurrency)
        asOfDate = try c.decode(CalendarDate.self, forKey: .asOfDate)
        exchangeRateDate = try c.decodeIfPresent(CalendarDate.self, forKey: .exchangeRateDate)
        missingCurrencies = try c.decodeIfPresent([String].self, forKey: .missingCurrencies) ?? []
        currentMonthlyTotal = try c.decode(DecimalNumber.self, forKey: .currentMonthlyTotal)
        currentYearlyTotal = try c.decode(DecimalNumber.self, forKey: .currentYearlyTotal)
        savingsMonthly = try c.decode(DecimalNumber.self, forKey: .savingsMonthly)
        savingsYearly = try c.decode(DecimalNumber.self, forKey: .savingsYearly)
        savingsPercent = try c.decode(DecimalNumber.self, forKey: .savingsPercent)
        projectedMonthlyTotal = try c.decode(DecimalNumber.self, forKey: .projectedMonthlyTotal)
        projectedYearlyTotal = try c.decode(DecimalNumber.self, forKey: .projectedYearlyTotal)
        selectedActiveCount = try c.decodeIfPresent(Int.self, forKey: .selectedActiveCount) ?? 0
        selectedItems = try c.decodeIfPresent([WhatIfSelectedItemDTO].self, forKey: .selectedItems) ?? []
    }
}

struct WrappedCategoryItemDTO: Codable, Equatable, Identifiable, Sendable {
    let categoryId: String?
    let categoryName: String
    let colorHex: String
    let amount: DecimalNumber
    let percentage: DecimalNumber
    let paymentCount: Int

    var id: String { categoryId ?? "uncategorized-\(categoryName)" }
}

struct WrappedPriceIncreaseItemDTO: Codable, Equatable, Identifiable, Sendable {
    let subscriptionId: String
    let subscriptionName: String
    let previousAmount: DecimalNumber
    let currentAmount: DecimalNumber
    let currency: String
    let percentChange: DecimalNumber
    let changedOn: CalendarDate

    var id: String { "\(subscriptionId)-\(changedOn.isoString)" }
}

struct WrappedCancelledServiceItemDTO: Codable, Equatable, Identifiable, Sendable {
    let subscriptionId: String
    let name: String
    let savedAmountInPeriod: DecimalNumber
    let annualizedSavings: DecimalNumber
    let cancelledOn: CalendarDate

    var id: String { "\(subscriptionId)-\(cancelledOn.isoString)" }
}

struct WrappedMonthLoadItemDTO: Codable, Equatable, Identifiable, Sendable {
    let month: String
    let amount: DecimalNumber
    let chargeCount: Int
    let isHeaviest: Bool

    var id: String { month }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        month = try c.decode(String.self, forKey: .month)
        amount = try c.decode(DecimalNumber.self, forKey: .amount)
        chargeCount = try c.decodeIfPresent(Int.self, forKey: .chargeCount) ?? 0
        isHeaviest = try c.decodeIfPresent(Bool.self, forKey: .isHeaviest) ?? false
    }
}

struct MonthlyWrappedResponseDTO: Codable, Equatable, Sendable {
    let year: Int
    let month: Int
    let baseCurrency: String
    let exchangeRateDate: CalendarDate?
    let missingCurrencies: [String]
    let totalSpent: DecimalNumber
    let projectedRemaining: DecimalNumber
    let previousMonthSpent: DecimalNumber
    let deltaPercent: DecimalNumber?
    let paymentCount: Int
    let activeSubscriptionCount: Int
    let categoryBreakdown: [WrappedCategoryItemDTO]
    let priceIncreases: [WrappedPriceIncreaseItemDTO]
    let cancelledSavingsThisMonth: DecimalNumber
    let cancelledServices: [WrappedCancelledServiceItemDTO]
    let underReviewCount: Int
    let underReviewMonthlyPotential: DecimalNumber

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        year = try c.decode(Int.self, forKey: .year)
        month = try c.decode(Int.self, forKey: .month)
        baseCurrency = try c.decode(String.self, forKey: .baseCurrency)
        exchangeRateDate = try c.decodeIfPresent(CalendarDate.self, forKey: .exchangeRateDate)
        missingCurrencies = try c.decodeIfPresent([String].self, forKey: .missingCurrencies) ?? []
        totalSpent = try c.decode(DecimalNumber.self, forKey: .totalSpent)
        projectedRemaining = try c.decode(DecimalNumber.self, forKey: .projectedRemaining)
        previousMonthSpent = try c.decode(DecimalNumber.self, forKey: .previousMonthSpent)
        deltaPercent = try c.decodeIfPresent(DecimalNumber.self, forKey: .deltaPercent)
        paymentCount = try c.decodeIfPresent(Int.self, forKey: .paymentCount) ?? 0
        activeSubscriptionCount = try c.decodeIfPresent(Int.self, forKey: .activeSubscriptionCount) ?? 0
        categoryBreakdown = try c.decodeIfPresent([WrappedCategoryItemDTO].self, forKey: .categoryBreakdown) ?? []
        priceIncreases = try c.decodeIfPresent([WrappedPriceIncreaseItemDTO].self, forKey: .priceIncreases) ?? []
        cancelledSavingsThisMonth = try c.decodeIfPresent(DecimalNumber.self, forKey: .cancelledSavingsThisMonth) ?? DecimalNumber(0)
        cancelledServices = try c.decodeIfPresent([WrappedCancelledServiceItemDTO].self, forKey: .cancelledServices) ?? []
        underReviewCount = try c.decodeIfPresent(Int.self, forKey: .underReviewCount) ?? 0
        underReviewMonthlyPotential = try c.decodeIfPresent(DecimalNumber.self, forKey: .underReviewMonthlyPotential) ?? DecimalNumber(0)
    }
}

struct YearlyWrappedResponseDTO: Codable, Equatable, Sendable {
    let year: Int
    let baseCurrency: String
    let exchangeRateDate: CalendarDate?
    let missingCurrencies: [String]
    let totalSpent: DecimalNumber
    let previousYearSpent: DecimalNumber
    let deltaPercent: DecimalNumber?
    let averageMonthlySpend: DecimalNumber
    let heaviestPastMonth: String?
    let heaviestPastMonthAmount: DecimalNumber
    let paymentCount: Int
    let activeSubscriptionCount: Int
    let monthlySpendSeries: [WrappedMonthLoadItemDTO]
    let categoryBreakdown: [WrappedCategoryItemDTO]
    let topPriceIncreases: [WrappedPriceIncreaseItemDTO]
    let cancelledSavingsInYear: DecimalNumber
    let cancelledAnnualizedSavings: DecimalNumber
    let cancelledServices: [WrappedCancelledServiceItemDTO]
    let upcomingYear: Int
    let heaviestUpcomingMonth: String?
    let heaviestUpcomingMonthAmount: DecimalNumber
    let upcomingYearHeatmap: [WrappedMonthLoadItemDTO]
    let underReviewCount: Int
    let underReviewYearlyPotential: DecimalNumber

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        year = try c.decode(Int.self, forKey: .year)
        baseCurrency = try c.decode(String.self, forKey: .baseCurrency)
        exchangeRateDate = try c.decodeIfPresent(CalendarDate.self, forKey: .exchangeRateDate)
        missingCurrencies = try c.decodeIfPresent([String].self, forKey: .missingCurrencies) ?? []
        totalSpent = try c.decode(DecimalNumber.self, forKey: .totalSpent)
        previousYearSpent = try c.decode(DecimalNumber.self, forKey: .previousYearSpent)
        deltaPercent = try c.decodeIfPresent(DecimalNumber.self, forKey: .deltaPercent)
        averageMonthlySpend = try c.decode(DecimalNumber.self, forKey: .averageMonthlySpend)
        heaviestPastMonth = try c.decodeIfPresent(String.self, forKey: .heaviestPastMonth)
        heaviestPastMonthAmount = try c.decodeIfPresent(DecimalNumber.self, forKey: .heaviestPastMonthAmount) ?? DecimalNumber(0)
        paymentCount = try c.decodeIfPresent(Int.self, forKey: .paymentCount) ?? 0
        activeSubscriptionCount = try c.decodeIfPresent(Int.self, forKey: .activeSubscriptionCount) ?? 0
        monthlySpendSeries = try c.decodeIfPresent([WrappedMonthLoadItemDTO].self, forKey: .monthlySpendSeries) ?? []
        categoryBreakdown = try c.decodeIfPresent([WrappedCategoryItemDTO].self, forKey: .categoryBreakdown) ?? []
        topPriceIncreases = try c.decodeIfPresent([WrappedPriceIncreaseItemDTO].self, forKey: .topPriceIncreases) ?? []
        cancelledSavingsInYear = try c.decodeIfPresent(DecimalNumber.self, forKey: .cancelledSavingsInYear) ?? DecimalNumber(0)
        cancelledAnnualizedSavings = try c.decodeIfPresent(DecimalNumber.self, forKey: .cancelledAnnualizedSavings) ?? DecimalNumber(0)
        cancelledServices = try c.decodeIfPresent([WrappedCancelledServiceItemDTO].self, forKey: .cancelledServices) ?? []
        upcomingYear = try c.decode(Int.self, forKey: .upcomingYear)
        heaviestUpcomingMonth = try c.decodeIfPresent(String.self, forKey: .heaviestUpcomingMonth)
        heaviestUpcomingMonthAmount = try c.decodeIfPresent(DecimalNumber.self, forKey: .heaviestUpcomingMonthAmount) ?? DecimalNumber(0)
        upcomingYearHeatmap = try c.decodeIfPresent([WrappedMonthLoadItemDTO].self, forKey: .upcomingYearHeatmap) ?? []
        underReviewCount = try c.decodeIfPresent(Int.self, forKey: .underReviewCount) ?? 0
        underReviewYearlyPotential = try c.decodeIfPresent(DecimalNumber.self, forKey: .underReviewYearlyPotential) ?? DecimalNumber(0)
    }
}

enum WrappedPeriodKind: String, Codable, CaseIterable, Identifiable, Sendable {
    case monthly = "Monthly"
    case yearly = "Yearly"

    var id: String { rawValue }
}

struct SendWrappedRequestDTO: Codable, Equatable, Sendable {
    let kind: WrappedPeriodKind
    let year: Int
    let month: Int?
}

struct SendWrappedResponseDTO: Codable, Equatable, Sendable {
    let sentCount: Int
    let failedCount: Int
}

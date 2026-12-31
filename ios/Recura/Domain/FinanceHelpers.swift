import Foundation

struct ShareDraftItem: Equatable, Identifiable, Sendable {
    let id: UUID
    var participantName: String
    var participantEmail: String
    var splitType: ShareSplitType
    var splitValueInput: String
    var isActive: Bool

    init(
        id: UUID = UUID(),
        participantName: String = "",
        participantEmail: String = "",
        splitType: ShareSplitType = .equal,
        splitValueInput: String = "",
        isActive: Bool = true
    ) {
        self.id = id
        self.participantName = participantName
        self.participantEmail = participantEmail
        self.splitType = splitType
        self.splitValueInput = splitValueInput
        self.isActive = isActive
    }

    init(dto: SubscriptionShareDTO) {
        self.id = UUID(uuidString: dto.id) ?? UUID()
        self.participantName = dto.participantName
        self.participantEmail = dto.participantEmail ?? ""
        self.splitType = dto.splitType
        self.splitValueInput = dto.splitType == .equal ? "" : "\(dto.splitValue.value)"
        self.isActive = dto.isActive
    }
}

enum CostSplitValidationError: Equatable, Sendable {
    case emptyParticipantName
    case invalidEmail
    case invalidSplitValue
    case percentageOutOfRange
    case percentageTotalExceeded
    case fixedAmountMustBePositive
    case combinedSharesExceedAmount
}

struct CostSplitPreview: Equatable, Sendable {
    let fullAmount: Decimal
    let ownerAmount: Decimal
    let amountsByDraftId: [UUID: Decimal]
    let validationError: CostSplitValidationError?
}

struct BudgetOverflowDetail: Equatable, Sendable {
    let label: String
    let limit: Decimal
    let projectedSpend: Decimal
    let currency: String
}

struct BudgetOverflowWarning: Equatable, Sendable {
    let overall: BudgetOverflowDetail?
    let category: BudgetOverflowDetail?

    var hasAny: Bool { overall != nil || category != nil }
}

enum FinanceCalculations {
    private static let maxExchangeRate = Decimal(string: "999999.999999", locale: Locale(identifier: "en_US_POSIX"))!
    private static let monthsPerYear = Decimal(12)
    private static let weeksPerYear = Decimal(52)
    private static let daysPerYear = Decimal(365)
    private static let hundred = Decimal(100)

    static func roundMoney(_ value: Decimal) -> Decimal {
        var source = value
        var result = Decimal.zero
        NSDecimalRound(&result, &source, 2, .plain)
        return result
    }

    static func roundRate(_ value: Decimal) -> Decimal {
        var source = value
        var result = Decimal.zero
        NSDecimalRound(&result, &source, 6, .plain)
        return result
    }

    static func parseExchangeRate(_ raw: String) -> Decimal? {
        let normalized = raw
            .trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(of: " ", with: "")
            .replacingOccurrences(of: ",", with: ".")
        guard !normalized.isEmpty else { return nil }
        let allowed = CharacterSet(charactersIn: "0123456789.")
        guard normalized.unicodeScalars.allSatisfy({ allowed.contains($0) }),
              normalized.filter({ $0 == "." }).count <= 1
        else { return nil }

        if let dotIndex = normalized.firstIndex(of: ".") {
            let fraction = normalized[normalized.index(after: dotIndex)...]
            if fraction.count > 6 { return nil }
        }

        guard let value = Decimal(string: normalized, locale: Locale(identifier: "en_US_POSIX")),
              !value.isNaN,
              value > 0,
              value <= maxExchangeRate
        else { return nil }
        return value
    }

    static func cancellationDeadline(
        contractEndDate: CalendarDate?,
        noticePeriodDays: Int?
    ) -> CalendarDate? {
        guard let end = contractEndDate, let days = noticePeriodDays, days >= 0 else {
            return nil
        }
        return end.addingDays(-days)
    }

    static func monthlyNormalized(amount: Decimal, intervalUnit: String, intervalCount: Int) -> Decimal {
        guard amount >= 0, intervalCount > 0 else { return .zero }
        let count = Decimal(intervalCount)
        let monthly: Decimal
        switch intervalUnit.lowercased() {
        case "day":
            monthly = (amount * daysPerYear) / (count * monthsPerYear)
        case "week":
            monthly = (amount * weeksPerYear) / (count * monthsPerYear)
        case "month":
            monthly = amount / count
        case "year":
            monthly = amount / (count * monthsPerYear)
        default:
            monthly = .zero
        }
        return roundMoney(monthly)
    }

    static func evaluateBudgetOverflow(
        draft: SubscriptionFormDraft,
        editing: SubscriptionDTO?,
        budgetSummary: BudgetSummaryDTO?,
        baseCurrency: String,
        asOfDate: CalendarDate = .today()
    ) -> BudgetOverflowWarning? {
        guard let summary = budgetSummary, summary.hasAnyLimit else { return nil }
        guard draft.status.caseInsensitiveCompare("Active") == .orderedSame else { return nil }

        let normalizedBase = baseCurrency.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        let draftCurrency = draft.currency.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        guard !normalizedBase.isEmpty, draftCurrency == normalizedBase else { return nil }
        guard let rawAmount = SubscriptionFormValidator.parseMoney(draft.amountInput),
              let intervalCount = Int(draft.intervalCountInput.trimmingCharacters(in: .whitespacesAndNewlines)),
              intervalCount > 0,
              intervalCount <= SubscriptionFormValidator.maxIntervalCount(unit: draft.intervalUnit)
        else { return nil }

        let effectiveDraftAmount: Decimal
        if draft.promoEnabled,
           let promoAmt = SubscriptionFormValidator.parseMoney(draft.promoAmountInput),
           let promoEnd = draft.promoEndsOn,
           asOfDate <= promoEnd {
            effectiveDraftAmount = promoAmt
        } else {
            effectiveDraftAmount = rawAmount
        }

        let newMonthly = monthlyNormalized(
            amount: effectiveDraftAmount,
            intervalUnit: draft.intervalUnit,
            intervalCount: intervalCount
        )

        var previousMonthly = Decimal.zero
        var previousCategoryId: String? = nil
        if let editing,
           editing.status.caseInsensitiveCompare("Active") == .orderedSame,
           editing.currency.trimmingCharacters(in: .whitespacesAndNewlines).uppercased() == normalizedBase {
            let previousEffective = editing.ownerAmountOriginal?.value
                ?? SubscriptionFilter.effectiveAmount(editing, onDate: asOfDate)
            previousMonthly = monthlyNormalized(
                amount: previousEffective,
                intervalUnit: editing.intervalUnit,
                intervalCount: editing.intervalCount
            )
            previousCategoryId = editing.categoryId
        }

        var overallWarning: BudgetOverflowDetail? = nil
        if let overallLimit = summary.overallMonthlyLimit?.value, overallLimit > 0 {
            let projectedOverall = max(Decimal.zero, summary.overallMonthlySpend.value - previousMonthly + newMonthly)
            if projectedOverall > overallLimit {
                overallWarning = BudgetOverflowDetail(
                    label: "",
                    limit: overallLimit,
                    projectedSpend: roundMoney(projectedOverall),
                    currency: summary.baseCurrency
                )
            }
        }

        var categoryWarning: BudgetOverflowDetail? = nil
        if let selectedCatId = draft.categoryId,
           let catBudget = summary.categories.first(where: { $0.categoryId == selectedCatId }),
           let catLimit = catBudget.monthlyLimit?.value,
           catLimit > 0 {
            let subtraction = previousCategoryId == selectedCatId ? previousMonthly : Decimal.zero
            let projectedCategory = max(Decimal.zero, catBudget.currentMonthlySpend.value - subtraction + newMonthly)
            if projectedCategory > catLimit {
                categoryWarning = BudgetOverflowDetail(
                    label: catBudget.categoryName,
                    limit: catLimit,
                    projectedSpend: roundMoney(projectedCategory),
                    currency: summary.baseCurrency
                )
            }
        }

        let warning = BudgetOverflowWarning(overall: overallWarning, category: categoryWarning)
        return warning.hasAny ? warning : nil
    }

    static func validateAndBuildSharesRequest(
        fullAmount: Decimal,
        drafts: [ShareDraftItem]
    ) -> Result<[SubscriptionShareInputDTO], CostSplitValidationErrorBox> {
        let preview = computeCostSplitPreview(fullAmount: fullAmount, drafts: drafts)
        if let error = preview.validationError {
            return .failure(CostSplitValidationErrorBox(error: error))
        }

        var inputs: [SubscriptionShareInputDTO] = []
        inputs.reserveCapacity(drafts.count)

        for draft in drafts {
            let cleanName = draft.participantName.trimmingCharacters(in: .whitespacesAndNewlines)
            let cleanEmail = draft.participantEmail.trimmingCharacters(in: .whitespacesAndNewlines)
            let value: Decimal
            if draft.splitType == .equal {
                value = .zero
            } else {
                guard let parsed = SubscriptionFormValidator.parseMoney(draft.splitValueInput) else {
                    return .failure(CostSplitValidationErrorBox(error: .invalidSplitValue))
                }
                value = roundMoney(parsed)
            }

            inputs.append(
                SubscriptionShareInputDTO(
                    participantName: cleanName,
                    participantEmail: cleanEmail.isEmpty ? nil : cleanEmail,
                    splitType: draft.splitType,
                    splitValue: DecimalNumber(value),
                    isActive: draft.isActive
                )
            )
        }
        return .success(inputs)
    }

    static func computeCostSplitPreview(
        fullAmount: Decimal,
        drafts: [ShareDraftItem]
    ) -> CostSplitPreview {
        let roundedFull = roundMoney(max(Decimal.zero, fullAmount))
        var validationError: CostSplitValidationError? = nil
        var totalPct = Decimal.zero
        var totalFixed = Decimal.zero

        for draft in drafts {
            let cleanName = draft.participantName.trimmingCharacters(in: .whitespacesAndNewlines)
            if cleanName.isEmpty || cleanName.count > 100 {
                validationError = validationError ?? .emptyParticipantName
            }
            let cleanEmail = draft.participantEmail.trimmingCharacters(in: .whitespacesAndNewlines)
            if !cleanEmail.isEmpty && !isPlausibleEmail(cleanEmail) {
                validationError = validationError ?? .invalidEmail
            }

            guard draft.isActive else { continue }

            switch draft.splitType {
            case .equal:
                continue
            case .percentage:
                guard let val = SubscriptionFormValidator.parseMoney(draft.splitValueInput) else {
                    validationError = validationError ?? .invalidSplitValue
                    continue
                }
                if val <= 0 || val > hundred {
                    validationError = validationError ?? .percentageOutOfRange
                } else {
                    totalPct += val
                }
            case .fixedAmount:
                guard let val = SubscriptionFormValidator.parseMoney(draft.splitValueInput) else {
                    validationError = validationError ?? .invalidSplitValue
                    continue
                }
                if val <= 0 {
                    validationError = validationError ?? .fixedAmountMustBePositive
                } else {
                    totalFixed += val
                }
            }
        }

        if totalPct > hundred {
            validationError = validationError ?? .percentageTotalExceeded
        } else if roundedFull > 0 {
            let pctAmount = roundMoney(roundedFull * totalPct / hundred)
            if totalFixed + pctAmount > roundedFull {
                validationError = validationError ?? .combinedSharesExceedAmount
            }
        }

        let active = drafts.filter(\.isActive)
        guard !active.isEmpty else {
            return CostSplitPreview(
                fullAmount: roundedFull,
                ownerAmount: roundedFull,
                amountsByDraftId: [:],
                validationError: validationError
            )
        }

        var rawById: [UUID: Decimal] = [:]
        var nonEqualTotal = Decimal.zero
        var equalIds: [UUID] = []

        for draft in active {
            switch draft.splitType {
            case .fixedAmount:
                let val = roundMoney(SubscriptionFormValidator.parseMoney(draft.splitValueInput) ?? .zero)
                rawById[draft.id] = val
                nonEqualTotal += val
            case .percentage:
                let pct = min(max(SubscriptionFormValidator.parseMoney(draft.splitValueInput) ?? .zero, Decimal.zero), hundred)
                let val = roundMoney(roundedFull * pct / hundred)
                rawById[draft.id] = val
                nonEqualTotal += val
            case .equal:
                equalIds.append(draft.id)
            }
        }

        if !equalIds.isEmpty {
            let remaining = max(Decimal.zero, roundedFull - nonEqualTotal)
            let divisor = Decimal(equalIds.count + 1)
            let perEqual = roundMoney(remaining / divisor)
            for id in equalIds {
                rawById[id] = perEqual
            }
        }

        var clampedById: [UUID: Decimal] = [:]
        var running = Decimal.zero
        for draft in active {
            let candidate = rawById[draft.id] ?? .zero
            let clamped = min(candidate, max(Decimal.zero, roundedFull - running))
            clampedById[draft.id] = clamped
            running += clamped
        }

        let ownerAmount = max(Decimal.zero, roundedFull - running)
        return CostSplitPreview(
            fullAmount: roundedFull,
            ownerAmount: ownerAmount,
            amountsByDraftId: clampedById,
            validationError: validationError
        )
    }

    private static func isPlausibleEmail(_ raw: String) -> Bool {
        guard raw.count <= 255, !raw.contains(where: \.isWhitespace) else { return false }
        let parts = raw.split(separator: "@", omittingEmptySubsequences: false)
        guard parts.count == 2, !parts[0].isEmpty, parts[1].contains(".") else { return false }
        return !parts[1].hasPrefix(".") && !parts[1].hasSuffix(".")
    }
}

struct CostSplitValidationErrorBox: Error, Equatable, Sendable {
    let error: CostSplitValidationError
}

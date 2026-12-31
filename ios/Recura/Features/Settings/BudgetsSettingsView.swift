import SwiftUI

struct BudgetsSettingsView: View {
    let ledgerStore: LedgerStore
    let settingsStore: SettingsStore
    let baseCurrencyFallback: String
    let privacyMode: Bool

    @State private var overallLimitInput: String = ""
    @State private var categoryLimitInputs: [String: String] = [:]
    @State private var validationError: String?
    @State private var hasHydratedInputs = false

    private var activeCurrency: String {
        settingsStore.budgetSummary?.baseCurrency
            ?? ledgerStore.dashboard?.baseCurrency
            ?? baseCurrencyFallback
    }

    var body: some View {
        Form {
            if let validationError {
                Section {
                    Label(validationError, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }
                .listRowBackground(RecuraColors.dangerSoft)
            } else if let error = settingsStore.errorMessage {
                Section {
                    Label(error, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }
                .listRowBackground(RecuraColors.dangerSoft)
            } else if let status = settingsStore.statusMessage {
                Section {
                    Label(status, systemImage: "checkmark.circle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.accent)
                }
                .listRowBackground(RecuraColors.accentSoft)
            }

            Section {
                LabeledContent {
                    HStack(spacing: 6) {
                        TextField("budgets_no_limit_placeholder", text: $overallLimitInput)
                            .keyboardType(.decimalPad)
                            .multilineTextAlignment(.trailing)
                            .font(RecuraTypography.moneyPrimary)
                            .frame(width: 110)
                        Text(activeCurrency)
                            .font(RecuraTypography.monoTechnical)
                            .foregroundStyle(RecuraColors.textMuted)
                    }
                } label: {
                    Text("budgets_overall_limit_label")
                }

                if let summary = settingsStore.budgetSummary {
                    budgetProgressRow(
                        spend: summary.overallMonthlySpend.value,
                        limit: summary.overallMonthlyLimit?.value,
                        currency: summary.baseCurrency,
                        isWarning: summary.isOverallWarning,
                        isExceeded: summary.isOverallExceeded,
                        utilizationPercent: summary.overallUtilizationPercent?.value
                    )
                }
            } header: {
                Text("budgets_overall_section")
            } footer: {
                Text("budgets_clear_hint")
            }
            .listRowBackground(RecuraColors.surface)

            Section("budgets_categories_section") {
                if ledgerStore.categories.isEmpty {
                    Text("categories_empty_body")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.textSecondary)
                } else {
                    ForEach(ledgerStore.categories) { cat in
                        let summaryItem = settingsStore.budgetSummary?.categories.first { $0.categoryId == cat.id }
                        VStack(alignment: .leading, spacing: 8) {
                            HStack(spacing: 10) {
                                Circle()
                                    .fill(RecuraColors.fromHex(cat.colorHex))
                                    .frame(width: 10, height: 10)
                                Text(cat.name)
                                    .font(.body)
                                    .foregroundStyle(RecuraColors.text)
                                    .lineLimit(1)
                                Spacer(minLength: 8)
                                TextField(
                                    "budgets_no_limit_placeholder",
                                    text: Binding(
                                        get: { categoryLimitInputs[cat.id] ?? "" },
                                        set: { categoryLimitInputs[cat.id] = $0 }
                                    )
                                )
                                .keyboardType(.decimalPad)
                                .multilineTextAlignment(.trailing)
                                .font(RecuraTypography.moneySecondary)
                                .frame(width: 96)
                                Text(activeCurrency)
                                    .font(.caption.monospaced())
                                    .foregroundStyle(RecuraColors.textMuted)
                            }

                            if let summaryItem {
                                budgetProgressRow(
                                    spend: summaryItem.currentMonthlySpend.value,
                                    limit: summaryItem.monthlyLimit?.value,
                                    currency: activeCurrency,
                                    isWarning: summaryItem.isWarning,
                                    isExceeded: summaryItem.isExceeded,
                                    utilizationPercent: summaryItem.utilizationPercent?.value
                                )
                            }
                        }
                        .padding(.vertical, 4)
                    }
                }
            }
            .listRowBackground(RecuraColors.surface)

            Section {
                Button {
                    Task { await save() }
                } label: {
                    HStack {
                        if settingsStore.isBusy { ProgressView().tint(.white) }
                        Text("action_save")
                            .font(.body.weight(.semibold))
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 4)
                }
                .recuraGlassButtonStyle(prominent: true)
                .tint(RecuraColors.accent)
                .disabled(settingsStore.isBusy)
                .listRowBackground(Color.clear)
                .listRowInsets(EdgeInsets())
            }
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("settings_item_budgets")
        .navigationBarTitleDisplayMode(.inline)
        .task {
            settingsStore.clearMessages()
            await settingsStore.loadBudgets()
            hydrateInputs(force: true)
        }
        .onAppear {
            if !hasHydratedInputs {
                hydrateInputs(force: false)
            }
        }
    }

    private func budgetProgressRow(
        spend: Decimal,
        limit: Decimal?,
        currency: String,
        isWarning: Bool,
        isExceeded: Bool,
        utilizationPercent: Decimal?
    ) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack {
                Text("budgets_current_spend_label")
                    .font(.caption)
                    .foregroundStyle(RecuraColors.textMuted)
                MaskedMoneyText(
                    formattedAmount: MoneyFormatter.format(spend, currencyCode: currency),
                    isPrivate: privacyMode,
                    font: .caption.weight(.medium).monospacedDigit(),
                    color: RecuraColors.textSecondary
                )
                Spacer()
                if let util = utilizationPercent {
                    Text(verbatim: "\(formatPercent(util))%")
                        .font(.caption.weight(.semibold).monospacedDigit())
                        .foregroundStyle(barColor(isWarning: isWarning, isExceeded: isExceeded))
                }
            }

            if let limit, limit > 0 {
                let ratio = CGFloat(
                    min(
                        max(NSDecimalNumber(decimal: spend).dividing(by: NSDecimalNumber(decimal: limit)).doubleValue, 0),
                        1
                    )
                )
                GeometryReader { geo in
                    ZStack(alignment: .leading) {
                        Capsule().fill(RecuraColors.surfaceLow)
                        Capsule()
                            .fill(barColor(isWarning: isWarning, isExceeded: isExceeded))
                            .frame(width: max(0, geo.size.width * ratio))
                    }
                }
                .frame(height: 6)
            }
        }
    }

    private func hydrateInputs(force: Bool) {
        guard force || !hasHydratedInputs else { return }
        if let summary = settingsStore.budgetSummary {
            overallLimitInput = summary.overallMonthlyLimit.map { "\($0.value)" } ?? ""
            var map: [String: String] = [:]
            for cat in ledgerStore.categories {
                let limit = summary.categories.first { $0.categoryId == cat.id }?.monthlyLimit
                    ?? cat.monthlyBudgetLimit
                map[cat.id] = limit.map { "\($0.value)" } ?? ""
            }
            categoryLimitInputs = map
            hasHydratedInputs = true
        } else {
            var map: [String: String] = [:]
            for cat in ledgerStore.categories {
                map[cat.id] = cat.monthlyBudgetLimit.map { "\($0.value)" } ?? ""
            }
            categoryLimitInputs = map
        }
    }

    private func save() async {
        validationError = nil
        let overallParsed = SettingsValidators.parseOptionalBudgetLimit(overallLimitInput)
        guard overallParsed.isValid else {
            validationError = String(localized: "budgets_validation_error")
            return
        }

        var categoryLimits: [CategoryBudgetLimitInputDTO] = []
        for cat in ledgerStore.categories {
            let raw = categoryLimitInputs[cat.id] ?? ""
            let parsed = SettingsValidators.parseOptionalBudgetLimit(raw)
            guard parsed.isValid else {
                validationError = String(localized: "budgets_validation_error")
                return
            }
            categoryLimits.append(
                CategoryBudgetLimitInputDTO(
                    categoryId: cat.id,
                    monthlyBudgetLimit: parsed.value.map { DecimalNumber($0) }
                )
            )
        }

        if await settingsStore.saveBudgets(
            overallMonthlyLimit: overallParsed.value,
            categoryLimits: categoryLimits
        ) {
            hydrateInputs(force: true)
        }
    }

    private func barColor(isWarning: Bool, isExceeded: Bool) -> Color {
        if isExceeded { return RecuraColors.danger }
        if isWarning { return RecuraColors.warning }
        return RecuraColors.accent
    }

    private func formatPercent(_ value: Decimal) -> String {
        let formatter = NumberFormatter()
        formatter.numberStyle = .decimal
        formatter.minimumFractionDigits = 0
        formatter.maximumFractionDigits = 1
        return formatter.string(from: NSDecimalNumber(decimal: value)) ?? "\(value)"
    }
}

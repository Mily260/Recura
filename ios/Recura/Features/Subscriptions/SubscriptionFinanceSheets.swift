import SwiftUI

struct SubscriptionSharesSheet: View {
    let subscription: SubscriptionDTO
    let initialShares: [SubscriptionShareDTO]
    let store: LedgerStore
    let privacyMode: Bool
    let onSaved: (SubscriptionSharesResponseDTO) -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var drafts: [ShareDraftItem]
    @State private var errorMessage: String?

    init(
        subscription: SubscriptionDTO,
        initialShares: [SubscriptionShareDTO],
        store: LedgerStore,
        privacyMode: Bool,
        onSaved: @escaping (SubscriptionSharesResponseDTO) -> Void
    ) {
        self.subscription = subscription
        self.initialShares = initialShares
        self.store = store
        self.privacyMode = privacyMode
        self.onSaved = onSaved
        _drafts = State(initialValue: initialShares.map { ShareDraftItem(dto: $0) })
    }

    private var effectiveAmount: Decimal {
        SubscriptionFilter.effectiveAmount(subscription)
    }

    private var preview: CostSplitPreview {
        FinanceCalculations.computeCostSplitPreview(fullAmount: effectiveAmount, drafts: drafts)
    }

    var body: some View {
        NavigationStack {
            Form {
                if let errorMessage {
                    Section {
                        Label(errorMessage, systemImage: "exclamationmark.triangle")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .listRowBackground(RecuraColors.dangerSoft)
                }

                Section("shares_preview_section") {
                    HStack {
                        Text("shares_full_amount_label")
                            .foregroundStyle(RecuraColors.textSecondary)
                        Spacer()
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(preview.fullAmount, currencyCode: subscription.currency),
                            isPrivate: privacyMode,
                            font: RecuraTypography.moneySecondary
                        )
                    }
                    HStack {
                        Text("shares_owner_share_label")
                            .font(.subheadline.weight(.semibold))
                            .foregroundStyle(RecuraColors.text)
                        Spacer()
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(preview.ownerAmount, currencyCode: subscription.currency),
                            isPrivate: privacyMode,
                            font: RecuraTypography.moneyPrimary,
                            color: RecuraColors.accent
                        )
                    }
                    if let error = preview.validationError {
                        Label(splitErrorKey(error), systemImage: "exclamationmark.circle")
                            .font(.caption)
                            .foregroundStyle(RecuraColors.danger)
                    }
                }
                .listRowBackground(RecuraColors.surface)

                Section("shares_participants_section") {
                    if drafts.isEmpty {
                        Text("shares_empty_hint")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.textSecondary)
                    } else {
                        ForEach($drafts) { $item in
                            VStack(alignment: .leading, spacing: 10) {
                                HStack {
                                    TextField("shares_participant_name_placeholder", text: $item.participantName)
                                        .font(.body.weight(.medium))
                                    Button(role: .destructive) {
                                        drafts.removeAll { $0.id == item.id }
                                    } label: {
                                        Image(systemName: "trash")
                                            .font(.subheadline)
                                            .foregroundStyle(RecuraColors.danger)
                                    }
                                    .buttonStyle(.plain)
                                    .accessibilityLabel(Text("action_delete"))
                                }

                                TextField("shares_participant_email_placeholder", text: $item.participantEmail)
                                    .keyboardType(.emailAddress)
                                    .textInputAutocapitalization(.never)
                                    .autocorrectionDisabled()
                                    .font(.caption)

                                Picker("shares_split_type_label", selection: $item.splitType) {
                                    Text("shares_split_equal").tag(ShareSplitType.equal)
                                    Text("shares_split_fixed").tag(ShareSplitType.fixedAmount)
                                    Text("shares_split_percent").tag(ShareSplitType.percentage)
                                }
                                .pickerStyle(.segmented)

                                if item.splitType != .equal {
                                    HStack {
                                        Text(
                                            item.splitType == .percentage
                                                ? LocalizedStringKey("shares_percent_label")
                                                : LocalizedStringKey("shares_fixed_amount_label")
                                        )
                                        .font(.caption)
                                        .foregroundStyle(RecuraColors.textSecondary)
                                        Spacer()
                                        TextField("0", text: $item.splitValueInput)
                                            .keyboardType(.decimalPad)
                                            .multilineTextAlignment(.trailing)
                                            .font(RecuraTypography.moneySecondary)
                                            .frame(width: 100)
                                        Text(item.splitType == .percentage ? "%" : subscription.currency)
                                            .font(.caption.monospaced())
                                            .foregroundStyle(RecuraColors.textMuted)
                                    }
                                }

                                HStack {
                                    Toggle("shares_active_toggle", isOn: $item.isActive)
                                        .tint(RecuraColors.accent)
                                        .font(.caption)

                                    if item.isActive, let shareAmount = preview.amountsByDraftId[item.id] {
                                        Spacer(minLength: 12)
                                        MaskedMoneyText(
                                            formattedAmount: MoneyFormatter.format(shareAmount, currencyCode: subscription.currency),
                                            isPrivate: privacyMode,
                                            font: .caption.weight(.semibold).monospacedDigit(),
                                            color: RecuraColors.textSecondary
                                        )
                                    }
                                }
                            }
                            .padding(.vertical, 6)
                        }
                    }

                    Button {
                        drafts.append(ShareDraftItem())
                    } label: {
                        Label("shares_add_participant", systemImage: "plus.circle.fill")
                            .font(.subheadline.weight(.medium))
                            .foregroundStyle(RecuraColors.accent)
                    }
                }
                .listRowBackground(RecuraColors.surface)
            }
            .scrollContentBackground(.hidden)
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle("shares_sheet_title")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("action_cancel") { dismiss() }
                        .disabled(store.isMutating)
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button {
                        Task { await save() }
                    } label: {
                        if store.isMutating {
                            ProgressView()
                        } else {
                            Text("action_save").fontWeight(.semibold)
                        }
                    }
                    .disabled(store.isMutating || preview.validationError != nil)
                }
            }
        }
    }

    private func save() async {
        errorMessage = nil
        switch FinanceCalculations.validateAndBuildSharesRequest(fullAmount: effectiveAmount, drafts: drafts) {
        case .failure(let box):
            errorMessage = String(localized: splitErrorResource(box.error))
        case .success(let inputs):
            let result = await store.upsertSubscriptionShares(subscriptionId: subscription.id, shares: inputs)
            if let saved = result.response {
                onSaved(saved)
                dismiss()
            } else {
                errorMessage = result.error ?? String(localized: "error_generic_load")
            }
        }
    }

    private func splitErrorKey(_ error: CostSplitValidationError) -> LocalizedStringKey {
        LocalizedStringKey(String(localized: splitErrorResource(error)))
    }

    private func splitErrorResource(_ error: CostSplitValidationError) -> String.LocalizationValue {
        switch error {
        case .emptyParticipantName: "shares_error_empty_name"
        case .invalidEmail: "shares_error_invalid_email"
        case .invalidSplitValue: "shares_error_invalid_value"
        case .percentageOutOfRange: "shares_error_percent_range"
        case .percentageTotalExceeded: "shares_error_percent_total"
        case .fixedAmountMustBePositive: "shares_error_fixed_positive"
        case .combinedSharesExceedAmount: "shares_error_exceeds_total"
        }
    }
}

struct AddPaymentRecordSheet: View {
    let subscription: SubscriptionDTO
    let baseCurrency: String
    let store: LedgerStore
    let onCreated: () -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var billingDate: CalendarDate = .today()
    @State private var amountOriginalInput: String
    @State private var currencyOriginal: String
    @State private var exchangeRateInput: String = ""
    @State private var amountBaseInput: String = ""
    @State private var notes: String = ""
    @State private var errorMessage: String?

    init(
        subscription: SubscriptionDTO,
        baseCurrency: String,
        store: LedgerStore,
        onCreated: @escaping () -> Void
    ) {
        self.subscription = subscription
        self.baseCurrency = baseCurrency
        self.store = store
        self.onCreated = onCreated
        _amountOriginalInput = State(initialValue: "\(SubscriptionFilter.effectiveAmount(subscription))")
        _currencyOriginal = State(initialValue: subscription.currency)
    }

    private var isDifferentCurrency: Bool {
        currencyOriginal.trimmingCharacters(in: .whitespacesAndNewlines)
            .caseInsensitiveCompare(baseCurrency) != .orderedSame
    }

    var body: some View {
        NavigationStack {
            Form {
                if let errorMessage {
                    Section {
                        Label(errorMessage, systemImage: "exclamationmark.triangle")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .listRowBackground(RecuraColors.dangerSoft)
                }

                Section("payment_form_details_section") {
                    DatePicker(
                        "payment_billing_date_label",
                        selection: calendarDateBinding(
                            get: { billingDate },
                            set: { billingDate = $0 }
                        ),
                        displayedComponents: .date
                    )

                    HStack {
                        TextField("form_amount_placeholder", text: $amountOriginalInput)
                            .keyboardType(.decimalPad)
                            .font(RecuraTypography.moneyPrimary)
                        Divider().frame(height: 20)
                        TextField("PLN", text: $currencyOriginal)
                            .textInputAutocapitalization(.characters)
                            .autocorrectionDisabled()
                            .frame(width: 64)
                            .multilineTextAlignment(.trailing)
                            .font(RecuraTypography.monoTechnical)
                    }
                }
                .listRowBackground(RecuraColors.surface)

                Section {
                    if isDifferentCurrency {
                        TextField("payment_exchange_rate_placeholder", text: $exchangeRateInput)
                            .keyboardType(.decimalPad)
                            .font(RecuraTypography.monoTechnical)
                    }
                    TextField(
                        String(format: String(localized: "payment_amount_base_optional_format"), baseCurrency),
                        text: $amountBaseInput
                    )
                    .keyboardType(.decimalPad)
                    .font(RecuraTypography.moneySecondary)
                } header: {
                    Text("payment_fx_override_section")
                } footer: {
                    Text("payment_fx_override_footer")
                }
                .listRowBackground(RecuraColors.surface)

                Section("detail_notes_label") {
                    TextField("payment_notes_placeholder", text: $notes, axis: .vertical)
                        .lineLimit(2...4)
                }
                .listRowBackground(RecuraColors.surface)
            }
            .scrollContentBackground(.hidden)
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle("payment_add_title")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("action_cancel") { dismiss() }
                        .disabled(store.isMutating)
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button {
                        Task { await submit() }
                    } label: {
                        if store.isMutating {
                            ProgressView()
                        } else {
                            Text("action_save").fontWeight(.semibold)
                        }
                    }
                    .disabled(store.isMutating)
                }
            }
        }
    }

    private func submit() async {
        errorMessage = nil
        guard let amountOrig = SubscriptionFormValidator.parseMoney(amountOriginalInput) else {
            errorMessage = String(localized: "form_error_invalid_amount")
            return
        }
        let currency = currencyOriginal.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        guard currency.count == 3, currency.allSatisfy({ $0.isASCII && $0.isLetter }) else {
            errorMessage = String(localized: "form_error_invalid_currency")
            return
        }

        let trimmedRate = exchangeRateInput.trimmingCharacters(in: .whitespacesAndNewlines)
        var rateValue: DecimalNumber? = nil
        if isDifferentCurrency && !trimmedRate.isEmpty {
            guard let parsedRate = FinanceCalculations.parseExchangeRate(trimmedRate) else {
                errorMessage = String(localized: "payment_error_invalid_rate")
                return
            }
            rateValue = DecimalNumber(parsedRate)
        }

        let trimmedBase = amountBaseInput.trimmingCharacters(in: .whitespacesAndNewlines)
        var baseValue: DecimalNumber? = nil
        if !trimmedBase.isEmpty {
            guard let parsedBase = SubscriptionFormValidator.parseMoney(trimmedBase) else {
                errorMessage = String(localized: "form_error_invalid_amount")
                return
            }
            baseValue = DecimalNumber(parsedBase)
        }

        let cleanNotes = notes.trimmingCharacters(in: .whitespacesAndNewlines)
        let request = CreateManualPaymentRecordRequestDTO(
            subscriptionId: subscription.id,
            billingDate: billingDate,
            amountOriginal: DecimalNumber(amountOrig),
            currencyOriginal: currency,
            exchangeRateUsed: rateValue,
            amountBase: baseValue,
            notes: cleanNotes.isEmpty ? nil : String(cleanNotes.prefix(500))
        )

        let result = await store.createManualPaymentRecord(request)
        if result.record != nil {
            onCreated()
            dismiss()
        } else {
            errorMessage = result.error ?? String(localized: "error_generic_load")
        }
    }

    private func calendarDateBinding(
        get: @escaping () -> CalendarDate,
        set: @escaping (CalendarDate) -> Void
    ) -> Binding<Date> {
        Binding(
            get: { get().toDate() ?? Date() },
            set: { newDate in
                let comps = Calendar(identifier: .gregorian).dateComponents([.year, .month, .day], from: newDate)
                if let parsed = CalendarDate(year: comps.year ?? 2026, month: comps.month ?? 1, day: comps.day ?? 1) {
                    set(parsed)
                }
            }
        )
    }
}

struct EditPaymentRecordSheet: View {
    let record: PaymentRecordDTO
    let store: LedgerStore
    let onSaved: () -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var amountOriginalInput: String
    @State private var exchangeRateInput: String
    @State private var amountBaseInput: String
    @State private var isRefunded: Bool
    @State private var refundedAmountInput: String
    @State private var notes: String
    @State private var errorMessage: String?

    init(
        record: PaymentRecordDTO,
        store: LedgerStore,
        onSaved: @escaping () -> Void
    ) {
        self.record = record
        self.store = store
        self.onSaved = onSaved
        _amountOriginalInput = State(initialValue: "\(record.amountOriginal.value)")
        _exchangeRateInput = State(initialValue: "\(record.exchangeRateUsed.value)")
        _amountBaseInput = State(initialValue: "\(record.amountBase.value)")
        _isRefunded = State(initialValue: record.isRefunded)
        _refundedAmountInput = State(initialValue: record.refundedAmountBase.map { "\($0.value)" } ?? "")
        _notes = State(initialValue: record.notes ?? "")
    }

    private var isDifferentCurrency: Bool {
        record.currencyOriginal.caseInsensitiveCompare(record.currencyBase) != .orderedSame
    }

    var body: some View {
        NavigationStack {
            Form {
                if let errorMessage {
                    Section {
                        Label(errorMessage, systemImage: "exclamationmark.triangle")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .listRowBackground(RecuraColors.dangerSoft)
                }

                Section("payment_form_details_section") {
                    LabeledContent("payment_billing_date_label") {
                        Text(BillingFormatters.shortDate(record.billingDate))
                            .font(.subheadline.monospacedDigit())
                    }

                    LabeledContent {
                        TextField("0", text: $amountOriginalInput)
                            .keyboardType(.decimalPad)
                            .multilineTextAlignment(.trailing)
                            .font(RecuraTypography.moneyPrimary)
                    } label: {
                        Text(String(format: String(localized: "payment_amount_currency_label_format"), record.currencyOriginal))
                    }

                    if isDifferentCurrency {
                        LabeledContent("payment_exchange_rate_label") {
                            TextField("1.0", text: $exchangeRateInput)
                                .keyboardType(.decimalPad)
                                .multilineTextAlignment(.trailing)
                                .font(RecuraTypography.monoTechnical)
                        }
                    }

                    LabeledContent {
                        TextField("0", text: $amountBaseInput)
                            .keyboardType(.decimalPad)
                            .multilineTextAlignment(.trailing)
                            .font(RecuraTypography.moneySecondary)
                    } label: {
                        Text(String(format: String(localized: "payment_amount_currency_label_format"), record.currencyBase))
                    }
                }
                .listRowBackground(RecuraColors.surface)

                Section {
                    Toggle("payment_refunded_toggle", isOn: $isRefunded)
                        .tint(RecuraColors.warning)

                    if isRefunded {
                        LabeledContent {
                            TextField("payment_full_refund_placeholder", text: $refundedAmountInput)
                                .keyboardType(.decimalPad)
                                .multilineTextAlignment(.trailing)
                                .font(RecuraTypography.moneySecondary)
                        } label: {
                            Text(String(format: String(localized: "payment_refund_amount_format"), record.currencyBase))
                        }
                    }
                } header: {
                    Text("payment_refund_section")
                } footer: {
                    Text("payment_refund_footer")
                }
                .listRowBackground(RecuraColors.surface)

                Section("detail_notes_label") {
                    TextField("payment_notes_placeholder", text: $notes, axis: .vertical)
                        .lineLimit(2...4)
                }
                .listRowBackground(RecuraColors.surface)
            }
            .scrollContentBackground(.hidden)
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle("payment_edit_title")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("action_cancel") { dismiss() }
                        .disabled(store.isMutating)
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button {
                        Task { await submit() }
                    } label: {
                        if store.isMutating {
                            ProgressView()
                        } else {
                            Text("action_save").fontWeight(.semibold)
                        }
                    }
                    .disabled(store.isMutating)
                }
            }
        }
    }

    private func submit() async {
        errorMessage = nil
        guard let amountOrig = SubscriptionFormValidator.parseMoney(amountOriginalInput) else {
            errorMessage = String(localized: "form_error_invalid_amount")
            return
        }

        let rateValue: DecimalNumber?
        if isDifferentCurrency {
            guard let parsedRate = FinanceCalculations.parseExchangeRate(exchangeRateInput) else {
                errorMessage = String(localized: "payment_error_invalid_rate")
                return
            }
            rateValue = DecimalNumber(parsedRate)
        } else {
            rateValue = nil
        }

        guard let amountBase = SubscriptionFormValidator.parseMoney(amountBaseInput) else {
            errorMessage = String(localized: "form_error_invalid_amount")
            return
        }

        var refundedAmount: DecimalNumber? = nil
        if isRefunded {
            let trimmedRefund = refundedAmountInput.trimmingCharacters(in: .whitespacesAndNewlines)
            if !trimmedRefund.isEmpty {
                guard let parsedRefund = SubscriptionFormValidator.parseMoney(trimmedRefund), parsedRefund > 0 else {
                    errorMessage = String(localized: "payment_error_invalid_refund")
                    return
                }
                if parsedRefund > amountBase {
                    errorMessage = String(localized: "payment_error_refund_exceeds_base")
                    return
                }
                refundedAmount = DecimalNumber(parsedRefund)
            }
        }

        let cleanNotes = notes.trimmingCharacters(in: .whitespacesAndNewlines)
        let origChanged = amountOrig != record.amountOriginal.value
        let baseChanged = amountBase != record.amountBase.value
        let rateChanged = rateValue.map { $0.value != record.exchangeRateUsed.value } ?? false

        let request = UpdatePaymentRecordRequestDTO(
            amountOriginal: origChanged ? DecimalNumber(amountOrig) : nil,
            exchangeRateUsed: rateChanged ? rateValue : nil,
            amountBase: baseChanged ? DecimalNumber(amountBase) : nil,
            isRefunded: isRefunded,
            refundedAmountBase: refundedAmount,
            notes: cleanNotes.isEmpty ? nil : String(cleanNotes.prefix(500))
        )

        let result = await store.updatePaymentRecord(id: record.id, request: request)
        if result.record != nil {
            onSaved()
            dismiss()
        } else {
            errorMessage = result.error ?? String(localized: "error_generic_load")
        }
    }
}

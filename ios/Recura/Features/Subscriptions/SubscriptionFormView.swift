import SwiftUI

struct SubscriptionFormView: View {
    let store: LedgerStore
    let defaultCurrency: String
    let editing: SubscriptionDTO?

    @Environment(\.dismiss) private var dismiss
    @State private var draft: SubscriptionFormDraft
    @State private var validationError: SubscriptionFormError?
    @State private var serverError: String?
    @State private var showCatalog = false

    private static let statuses = ["Active", "Trial", "Paused", "Cancelled"]
    private static let intervalUnits = ["Day", "Week", "Month", "Year"]

    init(store: LedgerStore, defaultCurrency: String, editing: SubscriptionDTO? = nil) {
        self.store = store
        self.defaultCurrency = defaultCurrency
        self.editing = editing

        if let sub = editing {
            _draft = State(
                initialValue: SubscriptionFormDraft(
                    name: sub.name,
                    notes: sub.notes ?? "",
                    icon: sub.icon,
                    catalogSlug: sub.catalogSlug,
                    categoryId: sub.categoryId,
                    paymentMethodId: sub.paymentMethodId,
                    status: sub.status,
                    amountInput: "\(sub.amount.value)",
                    currency: sub.currency,
                    intervalUnit: sub.intervalUnit,
                    intervalCountInput: "\(sub.intervalCount)",
                    billingAnchorDate: sub.billingAnchorDate,
                    trialEndDate: sub.trialEndDate,
                    notifyDaysBeforeInput: "\(sub.notifyDaysBefore)",
                    cancelUrl: sub.cancelUrl ?? "",
                    promoEnabled: sub.promoAmount != nil && sub.promoEndsOn != nil,
                    promoAmountInput: sub.promoAmount.map { "\($0.value)" } ?? "",
                    promoEndsOn: sub.promoEndsOn,
                    isUnderReview: sub.isUnderReview,
                    auditIntervalMonths: sub.auditIntervalMonths,
                    contractEndDate: sub.contractEndDate,
                    noticePeriodDaysInput: sub.noticePeriodDays.map(String.init) ?? "",
                    autoRenewMonthsInput: sub.autoRenewMonths.map(String.init) ?? ""
                )
            )
        } else {
            _draft = State(
                initialValue: SubscriptionFormDraft(
                    currency: defaultCurrency.isEmpty ? "PLN" : defaultCurrency,
                    billingAnchorDate: .today()
                )
            )
        }
    }

    var body: some View {
        NavigationStack {
            Form {
                if editing == nil {
                    Section {
                        Button {
                            showCatalog = true
                        } label: {
                            HStack(spacing: 12) {
                                ServiceIconView(
                                    icon: draft.icon ?? draft.catalogSlug,
                                    fallbackName: draft.name.isEmpty ? "R" : draft.name,
                                    size: 36
                                )
                                VStack(alignment: .leading, spacing: 2) {
                                    Text("form_pick_from_catalog")
                                        .font(.body.weight(.medium))
                                        .foregroundStyle(RecuraColors.accent)
                                    Text("form_pick_from_catalog_subtitle")
                                        .font(.caption)
                                        .foregroundStyle(RecuraColors.textSecondary)
                                }
                                Spacer()
                                Image(systemName: "chevron.right")
                                    .font(.caption.weight(.semibold))
                                    .foregroundStyle(RecuraColors.textMuted)
                            }
                        }
                    }
                    .listRowBackground(RecuraColors.surface)
                }

                if let validationError {
                    Section {
                        Label(validationError.localizationKey, systemImage: "exclamationmark.triangle")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .listRowBackground(RecuraColors.dangerSoft)
                } else if let serverError {
                    Section {
                        Label(serverError, systemImage: "exclamationmark.triangle")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .listRowBackground(RecuraColors.dangerSoft)
                }

                if let budgetWarning = FinanceCalculations.evaluateBudgetOverflow(
                    draft: draft,
                    editing: editing,
                    budgetSummary: store.dashboard?.budgetSummary,
                    baseCurrency: store.dashboard?.baseCurrency ?? defaultCurrency
                ) {
                    Section {
                        VStack(alignment: .leading, spacing: 4) {
                            Label("form_budget_warning_title", systemImage: "exclamationmark.triangle")
                                .font(.footnote.weight(.semibold))
                                .foregroundStyle(RecuraColors.warning)
                            if let overall = budgetWarning.overall {
                                Text(
                                    String(
                                        format: String(localized: "form_budget_warning_overall_format"),
                                        MoneyFormatter.format(overall.projectedSpend, currencyCode: overall.currency),
                                        MoneyFormatter.format(overall.limit, currencyCode: overall.currency)
                                    )
                                )
                                .font(.caption)
                                .foregroundStyle(RecuraColors.warning)
                            }
                            if let cat = budgetWarning.category {
                                Text(
                                    String(
                                        format: String(localized: "form_budget_warning_category_format"),
                                        cat.label,
                                        MoneyFormatter.format(cat.projectedSpend, currencyCode: cat.currency),
                                        MoneyFormatter.format(cat.limit, currencyCode: cat.currency)
                                    )
                                )
                                .font(.caption)
                                .foregroundStyle(RecuraColors.warning)
                            }
                        }
                    }
                    .listRowBackground(RecuraColors.warningSoft)
                }

                Section("form_section_service") {
                    TextField("form_name_placeholder", text: $draft.name)

                    Picker("filter_status", selection: $draft.status) {
                        ForEach(Self.statuses, id: \.self) { status in
                            Text(statusTitleKey(status)).tag(status)
                        }
                    }

                    Picker("filter_category", selection: $draft.categoryId) {
                        Text("form_none_option").tag(String?.none)
                        ForEach(store.categories) { cat in
                            Text(cat.name).tag(String?.some(cat.id))
                        }
                    }

                    Picker("filter_payment_method", selection: $draft.paymentMethodId) {
                        Text("form_none_option").tag(String?.none)
                        ForEach(store.paymentMethods) { pm in
                            Text(pm.name).tag(String?.some(pm.id))
                        }
                    }
                }
                .listRowBackground(RecuraColors.surface)

                Section("form_section_pricing") {
                    HStack {
                        TextField("form_amount_placeholder", text: $draft.amountInput)
                            .keyboardType(.decimalPad)
                            .font(RecuraTypography.moneyPrimary)

                        Divider()
                            .frame(height: 20)

                        TextField("PLN", text: $draft.currency)
                            .textInputAutocapitalization(.characters)
                            .autocorrectionDisabled()
                            .frame(width: 64)
                            .multilineTextAlignment(.trailing)
                            .font(RecuraTypography.monoTechnical)
                    }

                    HStack {
                        Text("form_interval_label")
                        Spacer()
                        TextField("1", text: $draft.intervalCountInput)
                            .keyboardType(.numberPad)
                            .multilineTextAlignment(.trailing)
                            .frame(width: 56)
                            .font(RecuraTypography.moneyPrimary)
                        Picker("form_interval_unit_label", selection: $draft.intervalUnit) {
                            ForEach(Self.intervalUnits, id: \.self) { unit in
                                Text(unitTitleKey(unit)).tag(unit)
                            }
                        }
                        .labelsHidden()
                    }

                    DatePicker(
                        "detail_anchor_date",
                        selection: calendarDateBinding(
                            get: { draft.billingAnchorDate },
                            set: { draft.billingAnchorDate = $0 }
                        ),
                        displayedComponents: .date
                    )

                    if draft.status.caseInsensitiveCompare("Trial") == .orderedSame {
                        DatePicker(
                            "detail_trial_end",
                            selection: calendarDateBinding(
                                get: { draft.trialEndDate ?? draft.billingAnchorDate },
                                set: { draft.trialEndDate = $0 }
                            ),
                            displayedComponents: .date
                        )
                    }
                }
                .listRowBackground(RecuraColors.surface)

                Section("form_section_promo") {
                    Toggle("form_promo_toggle", isOn: $draft.promoEnabled)
                        .tint(RecuraColors.accent)

                    if draft.promoEnabled {
                        TextField("form_promo_amount_placeholder", text: $draft.promoAmountInput)
                            .keyboardType(.decimalPad)
                            .font(RecuraTypography.moneyPrimary)

                        DatePicker(
                            "form_promo_ends_on",
                            selection: calendarDateBinding(
                                get: { draft.promoEndsOn ?? .today() },
                                set: { draft.promoEndsOn = $0 }
                            ),
                            displayedComponents: .date
                        )
                    }
                }
                .listRowBackground(RecuraColors.surface)

                Section("form_section_review") {
                    if draft.status.caseInsensitiveCompare("Cancelled") != .orderedSame {
                        Toggle("form_under_review_toggle", isOn: $draft.isUnderReview)
                            .tint(RecuraColors.warning)
                    }

                    Picker("form_audit_interval_label", selection: $draft.auditIntervalMonths) {
                        Text("audit_cycle_none").tag(Int?.none)
                        Text(String(format: String(localized: "audit_cycle_months_format"), 3)).tag(Int?.some(3))
                        Text(String(format: String(localized: "audit_cycle_months_format"), 6)).tag(Int?.some(6))
                        Text(String(format: String(localized: "audit_cycle_months_format"), 12)).tag(Int?.some(12))
                        if let existing = draft.auditIntervalMonths, ![3, 6, 12].contains(existing) {
                            Text(String(format: String(localized: "audit_cycle_months_format"), existing)).tag(Int?.some(existing))
                        }
                    }
                }
                .listRowBackground(RecuraColors.surface)

                Section("form_section_contract") {
                    Toggle(
                        "contract_enable_toggle",
                        isOn: Binding(
                            get: { draft.contractEndDate != nil },
                            set: { enabled in
                                if enabled {
                                    draft.contractEndDate = draft.contractEndDate ?? .today()
                                } else {
                                    draft.contractEndDate = nil
                                    draft.noticePeriodDaysInput = ""
                                    draft.autoRenewMonthsInput = ""
                                }
                            }
                        )
                    )
                    .tint(RecuraColors.accent)

                    if draft.contractEndDate != nil {
                        DatePicker(
                            "contract_end_date_label",
                            selection: calendarDateBinding(
                                get: { draft.contractEndDate ?? .today() },
                                set: { draft.contractEndDate = $0 }
                            ),
                            displayedComponents: .date
                        )

                        HStack {
                            Text("contract_notice_period_label")
                            Spacer()
                            TextField("30", text: $draft.noticePeriodDaysInput)
                                .keyboardType(.numberPad)
                                .multilineTextAlignment(.trailing)
                                .frame(width: 64)
                                .font(RecuraTypography.moneyPrimary)
                        }

                        HStack {
                            Text("contract_auto_renew_label")
                            Spacer()
                            TextField("12", text: $draft.autoRenewMonthsInput)
                                .keyboardType(.numberPad)
                                .multilineTextAlignment(.trailing)
                                .frame(width: 64)
                                .font(RecuraTypography.moneyPrimary)
                        }

                        if let noticeDays = Int(draft.noticePeriodDaysInput.trimmingCharacters(in: .whitespacesAndNewlines)),
                           (0...365).contains(noticeDays),
                           let deadline = FinanceCalculations.cancellationDeadline(
                               contractEndDate: draft.contractEndDate,
                               noticePeriodDays: noticeDays
                           ) {
                            LabeledContent("contract_cancel_deadline_label") {
                                Text(BillingFormatters.shortDate(deadline))
                                    .font(.subheadline.weight(.semibold).monospacedDigit())
                                    .foregroundStyle(RecuraColors.warning)
                            }
                        }
                    }
                }
                .listRowBackground(RecuraColors.surface)

                Section("form_section_details") {
                    HStack {
                        Text("form_notify_days_label")
                        Spacer()
                        TextField("3", text: $draft.notifyDaysBeforeInput)
                            .keyboardType(.numberPad)
                            .multilineTextAlignment(.trailing)
                            .frame(width: 64)
                            .font(RecuraTypography.moneyPrimary)
                    }

                    TextField("form_cancel_url_placeholder", text: $draft.cancelUrl)
                        .keyboardType(.URL)
                        .textContentType(.URL)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .font(RecuraTypography.monoTechnical)

                    TextField("detail_notes_label", text: $draft.notes, axis: .vertical)
                        .lineLimit(2...5)
                }
                .listRowBackground(RecuraColors.surface)
            }
            .scrollContentBackground(.hidden)
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle(editing == nil ? "form_add_title" : "form_edit_title")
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
                            Text("action_save")
                                .fontWeight(.semibold)
                        }
                    }
                    .disabled(store.isMutating)
                }
            }
            .sheet(isPresented: $showCatalog) {
                CatalogPickerView(store: store) { service, plan in
                    applyCatalogSelection(service: service, plan: plan)
                }
            }
            .onChange(of: draft.status) { _, newStatus in
                if newStatus.caseInsensitiveCompare("Trial") == .orderedSame, draft.trialEndDate == nil {
                    draft.trialEndDate = draft.billingAnchorDate
                }
            }
            .onChange(of: draft.promoEnabled) { _, enabled in
                if enabled, draft.promoEndsOn == nil {
                    draft.promoEndsOn = .today()
                }
            }
        }
    }

    private func applyCatalogSelection(service: CatalogServiceDTO, plan: CatalogPlanDTO?) {
        draft.name = service.name
        draft.icon = service.icon
        draft.catalogSlug = service.slug
        draft.currency = service.defaultCurrency
        if !service.cancelUrl.isEmpty {
            draft.cancelUrl = service.cancelUrl
        }
        if let matched = SubscriptionFormValidator.matchCategoryId(
            catalogCategory: service.category,
            categories: store.categories
        ) {
            draft.categoryId = matched
        }
        if let plan {
            draft.amountInput = "\(plan.price.value)"
            draft.intervalUnit = plan.intervalUnit
            draft.intervalCountInput = "\(plan.intervalCount)"
        }
    }

    private func submit() async {
        validationError = nil
        serverError = nil

        switch SubscriptionFormValidator.validate(draft) {
        case .invalid(let error):
            validationError = error
        case .valid(let request):
            if let errorMsg = await store.saveSubscription(editingId: editing?.id, request: request) {
                serverError = errorMsg
            } else {
                dismiss()
            }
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

    private func statusTitleKey(_ status: String) -> LocalizedStringKey {
        switch status.lowercased() {
        case "active": "status_active"
        case "trial": "status_trial"
        case "paused": "status_paused"
        case "cancelled": "status_cancelled"
        default: LocalizedStringKey(status)
        }
    }

    private func unitTitleKey(_ unit: String) -> LocalizedStringKey {
        switch unit.lowercased() {
        case "day": "unit_day"
        case "week": "unit_week"
        case "month": "unit_month"
        case "year": "unit_year"
        default: LocalizedStringKey(unit)
        }
    }
}

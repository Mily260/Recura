import Charts
import SafariServices
import SwiftUI

struct SubscriptionDetailView: View {
    let subscriptionId: String
    let store: LedgerStore
    let privacyMode: Bool
    var onDeleted: (() -> Void)? = nil

    @Environment(\.dismiss) private var dismiss
    @State private var detail: SubscriptionDetailBundle?
    @State private var isLoadingDetail = true
    @State private var safariURL: IdentifiableURL?
    @State private var showDeleteConfirm = false
    @State private var showEditSheet = false
    @State private var showSharesSheet = false
    @State private var showAddPaymentSheet = false
    @State private var editingPaymentRecord: PaymentRecordDTO?
    @State private var pendingDeletePaymentRecord: PaymentRecordDTO?
    @State private var financeError: String?

    private var subscription: SubscriptionDTO? {
        store.subscription(byId: subscriptionId)
    }

    private var baseCurrency: String {
        store.dashboard?.baseCurrency ?? detail?.priceHistory?.baseCurrency ?? subscription?.currency ?? "PLN"
    }

    var body: some View {
        Group {
            if let sub = subscription {
                ScrollView {
                    VStack(alignment: .leading, spacing: 22) {
                        if let financeError {
                            Label(financeError, systemImage: "exclamationmark.triangle")
                                .font(.footnote)
                                .foregroundStyle(RecuraColors.danger)
                                .padding(10)
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .background(RecuraColors.dangerSoft, in: RoundedRectangle(cornerRadius: 10, style: .continuous))
                        }

                        headerSection(sub)
                        HairlineDivider()
                        billingDetailsSection(sub)
                        HairlineDivider()
                        costSplittingSection(sub)
                        HairlineDivider()
                        priceHistorySection(sub)
                        HairlineDivider()
                        paymentRecordsSection(sub)

                        HairlineDivider()
                        actionsSection(sub)
                    }
                    .padding(20)
                }
                .background(RecuraColors.background.ignoresSafeArea())
                .navigationTitle(sub.name)
                .navigationBarTitleDisplayMode(.inline)
                .toolbar {
                    ToolbarItem(placement: .topBarTrailing) {
                        Button("action_edit") {
                            showEditSheet = true
                        }
                    }
                }
                .sheet(isPresented: $showEditSheet) {
                    SubscriptionFormView(
                        store: store,
                        defaultCurrency: sub.currency,
                        editing: sub
                    )
                }
                .sheet(isPresented: $showSharesSheet) {
                    SubscriptionSharesSheet(
                        subscription: sub,
                        initialShares: detail?.shares?.shares ?? [],
                        store: store,
                        privacyMode: privacyMode
                    ) { _ in
                        Task { await reloadDetail() }
                    }
                }
                .sheet(isPresented: $showAddPaymentSheet) {
                    AddPaymentRecordSheet(
                        subscription: sub,
                        baseCurrency: baseCurrency,
                        store: store
                    ) {
                        Task { await reloadDetail() }
                    }
                }
                .sheet(item: $editingPaymentRecord) { rec in
                    EditPaymentRecordSheet(
                        record: rec,
                        store: store
                    ) {
                        Task { await reloadDetail() }
                    }
                }
                .sheet(item: $safariURL) { item in
                    SafariSheetView(url: item.url)
                        .ignoresSafeArea()
                }
                .confirmationDialog(
                    "confirm_delete_payment_title",
                    isPresented: Binding(
                        get: { pendingDeletePaymentRecord != nil },
                        set: { if !$0 { pendingDeletePaymentRecord = nil } }
                    ),
                    titleVisibility: .visible,
                    presenting: pendingDeletePaymentRecord
                ) { rec in
                    Button("action_delete", role: .destructive) {
                        pendingDeletePaymentRecord = nil
                        Task {
                            financeError = await store.deleteManualPaymentRecord(id: rec.id)
                            await reloadDetail()
                        }
                    }
                    Button("action_cancel", role: .cancel) {
                        pendingDeletePaymentRecord = nil
                    }
                } message: { rec in
                    Text(String(format: String(localized: "confirm_delete_payment_message"), BillingFormatters.shortDate(rec.billingDate)))
                }
                .confirmationDialog(
                    "confirm_delete_subscription_title",
                    isPresented: $showDeleteConfirm,
                    titleVisibility: .visible
                ) {
                    Button("action_delete", role: .destructive) {
                        Task {
                            if await store.deleteSubscription(id: sub.id) {
                                if let onDeleted {
                                    onDeleted()
                                } else {
                                    dismiss()
                                }
                            }
                        }
                    }
                    Button("action_cancel", role: .cancel) {}
                } message: {
                    Text(String(format: String(localized: "confirm_delete_subscription_message"), sub.name))
                }
            } else {
                ContentUnavailableView("detail_not_found", systemImage: "doc.questionmark")
                    .background(RecuraColors.background.ignoresSafeArea())
            }
        }
        .task(id: subscriptionId) {
            await reloadDetail()
        }
    }

    private func reloadDetail() async {
        isLoadingDetail = true
        detail = await store.loadSubscriptionDetail(subscriptionId: subscriptionId)
        isLoadingDetail = false
    }

    private func headerSection(_ sub: SubscriptionDTO) -> some View {
        let promoActive = SubscriptionFilter.isPromoActive(sub)
        let effective = SubscriptionFilter.effectiveAmount(sub)

        return VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 14) {
                ServiceIconView(icon: sub.icon ?? sub.catalogSlug, fallbackName: sub.name, size: 52)
                VStack(alignment: .leading, spacing: 4) {
                    Text(sub.name)
                        .font(RecuraTypography.screenTitle)
                        .foregroundStyle(RecuraColors.text)
                    HStack(spacing: 6) {
                        StatusPill(text: statusTitleKey(sub.status), tone: statusTone(sub.status))
                        if sub.isUnderReview {
                            StatusPill(text: "badge_under_review", tone: .warning)
                        } else if SubscriptionFilter.isAuditDue(sub) {
                            StatusPill(text: "badge_audit_due", tone: .warning)
                        }
                        if promoActive {
                            StatusPill(text: "badge_promo", tone: .warning)
                        }
                    }
                }
            }

            VStack(alignment: .leading, spacing: 4) {
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    MaskedMoneyText(
                        formattedAmount: MoneyFormatter.format(effective, currencyCode: sub.currency),
                        isPrivate: privacyMode,
                        font: RecuraTypography.heroAmount
                    )
                    Text(BillingFormatters.cadence(unit: sub.intervalUnit, count: sub.intervalCount))
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                }

                if promoActive, let endsOn = sub.promoEndsOn {
                    Text(
                        String(
                            format: String(localized: "detail_promo_until_format"),
                            BillingFormatters.shortDate(endsOn),
                            MoneyFormatter.format(sub.amount.value, currencyCode: sub.currency)
                        )
                    )
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.warning)
                }
            }
        }
    }

    private func billingDetailsSection(_ sub: SubscriptionDTO) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("detail_billing_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            detailRow(label: "detail_next_billing", value: BillingFormatters.shortDate(sub.nextBillingDate))
            detailRow(label: "detail_anchor_date", value: BillingFormatters.shortDate(sub.billingAnchorDate))

            if let trialEnd = sub.trialEndDate {
                detailRow(label: "detail_trial_end", value: BillingFormatters.shortDate(trialEnd))
            }

            if let categoryName = sub.categoryName {
                HStack {
                    Text("filter_category")
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                    Spacer()
                    HStack(spacing: 6) {
                        Circle()
                            .fill(RecuraColors.fromHex(sub.categoryColorHex))
                            .frame(width: 8, height: 8)
                        Text(categoryName)
                            .font(.subheadline.weight(.medium))
                            .foregroundStyle(RecuraColors.text)
                    }
                }
            }

            if let pmName = sub.paymentMethodName {
                detailRow(label: "filter_payment_method", value: pmName)
            }

            detailRow(
                label: "detail_reminder_label",
                value: String(format: String(localized: "detail_reminder_days_format"), sub.notifyDaysBefore)
            )

            if let auditMonths = sub.auditIntervalMonths {
                detailRow(
                    label: "form_audit_interval_label",
                    value: String(format: String(localized: "audit_cycle_months_format"), auditMonths)
                )
            }

            if let nextAudit = sub.nextAuditDate {
                detailRow(label: "detail_next_audit", value: BillingFormatters.shortDate(nextAudit))
            }

            if let contractEnd = sub.contractEndDate {
                detailRow(label: "contract_end_date_label", value: BillingFormatters.shortDate(contractEnd))
            }
            if let noticeDays = sub.noticePeriodDays {
                detailRow(
                    label: "contract_notice_period_label",
                    value: String(format: String(localized: "detail_reminder_days_format"), noticeDays)
                )
            }
            if let autoRenew = sub.autoRenewMonths {
                detailRow(
                    label: "contract_auto_renew_label",
                    value: String(format: String(localized: "audit_cycle_months_format"), autoRenew)
                )
            }
            if let deadline = sub.cancellationDeadline {
                let daysLeft = CalendarDate.today().days(until: deadline)
                HStack {
                    Text("contract_cancel_deadline_label")
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                    Spacer()
                    Text(BillingFormatters.shortDate(deadline))
                        .font(.subheadline.weight(.semibold).monospacedDigit())
                        .foregroundStyle(daysLeft <= 14 ? RecuraColors.warning : RecuraColors.text)
                }
            }

            if let notes = sub.notes, !notes.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                VStack(alignment: .leading, spacing: 4) {
                    Text("detail_notes_label")
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.textSecondary)
                    Text(notes)
                        .font(.subheadline)
                        .foregroundStyle(RecuraColors.text)
                }
                .padding(.top, 4)
            }
        }
    }

    private func priceHistorySection(_ sub: SubscriptionDTO) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("detail_price_history_section")
                .font(RecuraTypography.sectionHeader)
                .foregroundStyle(RecuraColors.textSecondary)
                .textCase(.uppercase)

            if isLoadingDetail {
                ProgressView()
                    .frame(maxWidth: .infinity, alignment: .center)
                    .padding(.vertical, 12)
            } else if let history = detail?.priceHistory {
                HStack {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("detail_lifetime_spend")
                            .font(.caption)
                            .foregroundStyle(RecuraColors.textMuted)
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(
                                history.lifetimeSpendBase.value,
                                currencyCode: history.baseCurrency
                            ),
                            isPrivate: privacyMode,
                            font: .title3.weight(.semibold).monospacedDigit()
                        )
                    }
                    Spacer()
                    StatusPill(
                        text: "\(history.paymentCount) \(Text("detail_payments_count_suffix"))",
                        tone: .neutral
                    )
                }

                if history.points.count >= 2 && !privacyMode {
                    Chart(history.points) { point in
                        LineMark(
                            x: .value("Date", point.billingDate.toDate() ?? Date()),
                            y: .value("Amount", point.amountOriginal.value)
                        )
                        .interpolationMethod(.stepEnd)
                        .foregroundStyle(RecuraColors.accent)
                        .lineStyle(StrokeStyle(lineWidth: 2))

                        PointMark(
                            x: .value("Date", point.billingDate.toDate() ?? Date()),
                            y: .value("Amount", point.amountOriginal.value)
                        )
                        .foregroundStyle(RecuraColors.accent)
                    }
                    .chartYAxis {
                        AxisMarks(position: .leading)
                    }
                    .frame(height: 160)
                } else if privacyMode && history.points.count >= 2 {
                    Text("detail_chart_hidden_privacy")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.textMuted)
                } else {
                    Text("detail_price_history_empty")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.textSecondary)
                }
            } else if detail?.isOffline == true {
                Text("offline_banner_message")
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.textSecondary)
            } else {
                Text("detail_price_history_empty")
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.textSecondary)
            }
        }
    }

    private func costSplittingSection(_ sub: SubscriptionDTO) -> some View {
        let sharesResp = detail?.shares

        return VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text("shares_section_title")
                    .font(RecuraTypography.sectionHeader)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .textCase(.uppercase)
                Spacer()
                Button {
                    showSharesSheet = true
                } label: {
                    Text("shares_manage_button")
                        .font(.caption.weight(.semibold))
                }
                .recuraGlassButtonStyle(prominent: false)
                .tint(RecuraColors.accent)
            }

            if let sharesResp, !sharesResp.shares.isEmpty {
                HStack {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("shares_owner_share_label")
                            .font(.caption)
                            .foregroundStyle(RecuraColors.textMuted)
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(
                                sharesResp.ownerAmountOriginal.value,
                                currencyCode: sharesResp.currency
                            ),
                            isPrivate: privacyMode,
                            font: RecuraTypography.moneyPrimary,
                            color: RecuraColors.accent
                        )
                    }
                    Spacer()
                    VStack(alignment: .trailing, spacing: 2) {
                        Text("shares_full_amount_label")
                            .font(.caption)
                            .foregroundStyle(RecuraColors.textMuted)
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(
                                sharesResp.fullAmountOriginal.value,
                                currencyCode: sharesResp.currency
                            ),
                            isPrivate: privacyMode,
                            font: RecuraTypography.moneySecondary,
                            color: RecuraColors.textSecondary
                        )
                    }
                }

                VStack(spacing: 0) {
                    ForEach(Array(sharesResp.shares.enumerated()), id: \.element.id) { index, share in
                        HStack(spacing: 10) {
                            VStack(alignment: .leading, spacing: 3) {
                                HStack(spacing: 6) {
                                    Text(share.participantName)
                                        .font(.subheadline.weight(.medium))
                                        .foregroundStyle(share.isActive ? RecuraColors.text : RecuraColors.textMuted)
                                    if share.linkedUserId != nil {
                                        StatusPill(text: "shares_linked_badge", tone: .accent)
                                    }
                                    if !share.isActive {
                                        StatusPill(text: "shares_inactive_badge", tone: .neutral)
                                    }
                                }
                                HStack(spacing: 6) {
                                    Text(splitLabel(share, currency: sharesResp.currency))
                                    if let email = share.participantEmail, !email.isEmpty {
                                        Text("·")
                                        Text(email)
                                            .lineLimit(1)
                                            .truncationMode(.middle)
                                    }
                                }
                                .font(.caption)
                                .foregroundStyle(RecuraColors.textSecondary)
                            }
                            Spacer(minLength: 8)
                            MaskedMoneyText(
                                formattedAmount: MoneyFormatter.format(
                                    share.calculatedAmountOriginal.value,
                                    currencyCode: sharesResp.currency
                                ),
                                isPrivate: privacyMode,
                                font: RecuraTypography.moneySecondary,
                                color: share.isActive ? RecuraColors.text : RecuraColors.textMuted
                            )
                        }
                        .padding(.vertical, 8)

                        if index < sharesResp.shares.count - 1 {
                            HairlineDivider()
                        }
                    }
                }
            } else {
                Text("shares_empty_hint")
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.textSecondary)
            }
        }
    }

    private func splitLabel(_ share: SubscriptionShareDTO, currency: String) -> String {
        switch share.splitType {
        case .equal:
            String(localized: "shares_split_equal")
        case .fixedAmount:
            MoneyFormatter.format(share.splitValue.value, currencyCode: currency)
        case .percentage:
            "\(share.splitValue.value)%"
        }
    }

    private func paymentRecordsSection(_ sub: SubscriptionDTO) -> some View {
        let records = detail?.paymentRecords ?? []

        return VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text("detail_payment_records_section")
                    .font(RecuraTypography.sectionHeader)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .textCase(.uppercase)
                Spacer()
                Button {
                    showAddPaymentSheet = true
                } label: {
                    Label("payment_add_button", systemImage: "plus")
                        .font(.caption.weight(.semibold))
                }
                .recuraGlassButtonStyle(prominent: false)
                .tint(RecuraColors.accent)
            }

            if records.isEmpty {
                Text("payment_records_empty")
                    .font(.footnote)
                    .foregroundStyle(RecuraColors.textSecondary)
            } else {
                VStack(spacing: 0) {
                    ForEach(Array(records.prefix(24).enumerated()), id: \.element.id) { index, rec in
                        paymentRecordRow(rec)
                        if index < min(records.count, 24) - 1 {
                            HairlineDivider()
                        }
                    }
                }
            }
        }
    }

    private func paymentRecordRow(_ rec: PaymentRecordDTO) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(alignment: .top) {
                VStack(alignment: .leading, spacing: 4) {
                    Text(BillingFormatters.shortDate(rec.billingDate))
                        .font(.subheadline.weight(.medium).monospacedDigit())
                        .foregroundStyle(RecuraColors.text)

                    HStack(spacing: 4) {
                        if rec.isManualEntry {
                            StatusPill(text: "payment_badge_manual", tone: .neutral)
                        }
                        if rec.isManualOverride {
                            StatusPill(text: "payment_badge_override", tone: .accent)
                        }
                        if rec.isRefunded {
                            StatusPill(text: "payment_badge_refunded", tone: .warning)
                        }
                    }
                }

                Spacer(minLength: 8)

                VStack(alignment: .trailing, spacing: 2) {
                    if rec.isRefunded {
                        MaskedMoneyText(
                            formattedAmount: String(
                                format: String(localized: "payment_net_amount_format"),
                                MoneyFormatter.format(rec.effectiveNetAmountBase, currencyCode: rec.currencyBase)
                            ),
                            isPrivate: privacyMode,
                            font: RecuraTypography.moneySecondary,
                            color: RecuraColors.text
                        )
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(rec.amountBase.value, currencyCode: rec.currencyBase),
                            isPrivate: privacyMode,
                            font: .caption2.monospacedDigit(),
                            color: RecuraColors.textMuted
                        )
                        .strikethrough(!privacyMode)
                    } else {
                        MaskedMoneyText(
                            formattedAmount: MoneyFormatter.format(
                                rec.amountOriginal.value,
                                currencyCode: rec.currencyOriginal
                            ),
                            isPrivate: privacyMode,
                            font: RecuraTypography.moneySecondary
                        )
                        if rec.currencyOriginal.caseInsensitiveCompare(rec.currencyBase) != .orderedSame {
                            MaskedMoneyText(
                                formattedAmount: MoneyFormatter.format(
                                    rec.amountBase.value,
                                    currencyCode: rec.currencyBase
                                ),
                                isPrivate: privacyMode,
                                font: .caption2.monospacedDigit(),
                                color: RecuraColors.textMuted
                            )
                        }
                    }
                }
            }

            if let notes = rec.notes, !notes.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                Text(notes)
                    .font(.caption)
                    .foregroundStyle(RecuraColors.textSecondary)
            }

            if !rec.settlements.isEmpty {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        ForEach(rec.settlements) { settlement in
                            Button {
                                Task {
                                    let res = await store.setSettlementPaid(id: settlement.id, isPaid: !settlement.isPaid)
                                    financeError = res.error
                                    await reloadDetail()
                                }
                            } label: {
                                HStack(spacing: 4) {
                                    Image(systemName: settlement.isPaid ? "checkmark.circle.fill" : "circle")
                                        .font(.caption2)
                                    Text(verbatim: settlement.participantName)
                                        .font(.caption2.weight(.medium))
                                    Text(
                                        MoneyMasker.display(
                                            MoneyFormatter.format(
                                                settlement.amountOriginal.value,
                                                currencyCode: settlement.currencyOriginal
                                            ),
                                            isPrivate: privacyMode
                                        )
                                    )
                                    .font(.caption2.monospacedDigit())
                                }
                                .foregroundStyle(settlement.isPaid ? RecuraColors.accent : RecuraColors.warning)
                                .padding(.horizontal, 8)
                                .padding(.vertical, 4)
                                .background(
                                    settlement.isPaid ? RecuraColors.accentSoft : RecuraColors.warningSoft,
                                    in: Capsule()
                                )
                            }
                            .buttonStyle(.plain)
                            .disabled(store.isMutating)
                        }
                    }
                }
            }

            HStack(spacing: 16) {
                Button {
                    editingPaymentRecord = rec
                } label: {
                    Label("action_edit", systemImage: "pencil")
                        .font(.caption.weight(.medium))
                        .foregroundStyle(RecuraColors.textSecondary)
                }
                .buttonStyle(.plain)

                if rec.isManualEntry {
                    Button(role: .destructive) {
                        pendingDeletePaymentRecord = rec
                    } label: {
                        Label("action_delete", systemImage: "trash")
                            .font(.caption.weight(.medium))
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .buttonStyle(.plain)
                }
            }
        }
        .padding(.vertical, 10)
    }

    private func actionsSection(_ sub: SubscriptionDTO) -> some View {
        VStack(spacing: 10) {
            if let rawCancel = sub.cancelUrl,
               let url = URL(string: rawCancel),
               let scheme = url.scheme?.lowercased(),
               scheme == "https" || scheme == "http" {
                Button {
                    safariURL = IdentifiableURL(url: url)
                } label: {
                    Label("detail_open_cancel_url", systemImage: "safari")
                        .font(.body.weight(.medium))
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 6)
                }
                .recuraGlassButtonStyle(prominent: false)
                .tint(RecuraColors.text)
            }

            if sub.status.caseInsensitiveCompare("Cancelled") != .orderedSame {
                if sub.isUnderReview || SubscriptionFilter.isAuditDue(sub) || sub.auditIntervalMonths != nil {
                    Button {
                        Task { _ = await store.confirmSubscriptionUsage(id: sub.id) }
                    } label: {
                        Label("action_still_using", systemImage: "checkmark.seal")
                            .font(.body.weight(.medium))
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 6)
                    }
                    .recuraGlassButtonStyle(prominent: true)
                    .tint(RecuraColors.accent)
                    .disabled(store.isMutating)
                }

                Button {
                    Task { _ = await store.setSubscriptionReview(id: sub.id, isUnderReview: !sub.isUnderReview) }
                } label: {
                    Label(
                        sub.isUnderReview ? "action_clear_review" : "action_flag_review",
                        systemImage: sub.isUnderReview ? "flag.slash" : "flag"
                    )
                    .font(.body.weight(.medium))
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)
                }
                .recuraGlassButtonStyle(prominent: false)
                .tint(RecuraColors.warning)
                .disabled(store.isMutating)

                let isPaused = sub.status.caseInsensitiveCompare("Paused") == .orderedSame
                Button {
                    Task { _ = await store.togglePauseResume(sub) }
                } label: {
                    Label(
                        isPaused ? "action_resume" : "action_pause",
                        systemImage: isPaused ? "play.fill" : "pause.fill"
                    )
                    .font(.body.weight(.medium))
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)
                }
                .recuraGlassButtonStyle(prominent: false)
                .tint(RecuraColors.accent)
                .disabled(store.isMutating)
            }

            Button(role: .destructive) {
                showDeleteConfirm = true
            } label: {
                Label("action_delete", systemImage: "trash")
                    .font(.body.weight(.medium))
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 6)
            }
            .recuraGlassButtonStyle(prominent: false)
            .tint(RecuraColors.danger)
            .disabled(store.isMutating)
        }
    }

    private func detailRow(label: LocalizedStringKey, value: String) -> some View {
        HStack {
            Text(label)
                .font(.subheadline)
                .foregroundStyle(RecuraColors.textSecondary)
            Spacer()
            Text(value)
                .font(.subheadline.weight(.medium).monospacedDigit())
                .foregroundStyle(RecuraColors.text)
        }
    }

    private func statusTone(_ status: String) -> StatusPill.Tone {
        switch status.lowercased() {
        case "active": .accent
        case "trial": .warning
        case "cancelled": .danger
        default: .neutral
        }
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
}

private struct IdentifiableURL: Identifiable {
    let url: URL
    var id: String { url.absoluteString }
}

private struct SafariSheetView: UIViewControllerRepresentable {
    let url: URL

    func makeUIViewController(context: Context) -> SFSafariViewController {
        SFSafariViewController(url: url)
    }

    func updateUIViewController(_ uiViewController: SFSafariViewController, context: Context) {}
}

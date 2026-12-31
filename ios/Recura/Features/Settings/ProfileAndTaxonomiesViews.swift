import SwiftUI

struct ProfileSettingsView: View {
    let user: UserProfileDTO
    let store: SettingsStore
    let onUserUpdated: (UserProfileDTO) -> Void

    @State private var baseCurrency: String
    @State private var timezone: String
    @State private var locale: String
    @State private var notifyTime: Date
    @State private var validationError: String?

    init(user: UserProfileDTO, store: SettingsStore, onUserUpdated: @escaping (UserProfileDTO) -> Void) {
        self.user = user
        self.store = store
        self.onUserUpdated = onUserUpdated
        _baseCurrency = State(initialValue: user.baseCurrency)
        _timezone = State(initialValue: user.timezone)
        _locale = State(initialValue: user.locale)
        _notifyTime = State(initialValue: Self.dateFromTime(user.notifyTimeLocal))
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
            } else if let error = store.errorMessage {
                Section {
                    Label(error, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }
                .listRowBackground(RecuraColors.dangerSoft)
            } else if let status = store.statusMessage {
                Section {
                    Label(status, systemImage: "checkmark.circle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.accent)
                }
                .listRowBackground(RecuraColors.accentSoft)
            }

            Section("profile_preferences_section") {
                LabeledContent("profile_currency_label") {
                    TextField("PLN", text: $baseCurrency)
                        .textInputAutocapitalization(.characters)
                        .autocorrectionDisabled()
                        .multilineTextAlignment(.trailing)
                        .font(RecuraTypography.monoTechnical)
                        .frame(width: 72)
                }

                VStack(alignment: .leading, spacing: 6) {
                    HStack {
                        Text("profile_timezone_label")
                        Spacer()
                        Button("profile_use_device_tz") {
                            timezone = TimeZone.current.identifier
                        }
                        .font(.caption.weight(.medium))
                        .foregroundStyle(RecuraColors.accent)
                    }
                    TextField("Europe/Warsaw", text: $timezone)
                        .font(RecuraTypography.monoTechnical)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                }

                Picker("profile_language_label", selection: $locale) {
                    Text("Polski (pl)").tag("pl")
                    Text("English (en)").tag("en")
                }

                DatePicker(
                    "profile_notify_time_label",
                    selection: $notifyTime,
                    displayedComponents: .hourAndMinute
                )
            }
            .listRowBackground(RecuraColors.surface)

            Section {
                Button {
                    Task { await save() }
                } label: {
                    HStack {
                        if store.isBusy { ProgressView().tint(.white) }
                        Text("action_save")
                            .font(.body.weight(.semibold))
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 4)
                }
                .recuraGlassButtonStyle(prominent: true)
                .tint(RecuraColors.accent)
                .disabled(store.isBusy)
                .listRowBackground(Color.clear)
                .listRowInsets(EdgeInsets())
            }
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("settings_item_profile")
        .navigationBarTitleDisplayMode(.inline)
        .onAppear { store.clearMessages() }
    }

    private func save() async {
        validationError = nil
        let comps = Calendar.current.dateComponents([.hour, .minute], from: notifyTime)
        let hhmm = String(format: "%02d:%02d", comps.hour ?? 9, comps.minute ?? 0)
        guard let request = SettingsValidators.buildProfileRequest(
            baseCurrency: baseCurrency,
            timezone: timezone,
            locale: locale,
            notifyTimeHHmm: hhmm
        ) else {
            validationError = String(localized: "profile_validation_error")
            return
        }
        if let updated = await store.saveProfile(request) {
            onUserUpdated(updated)
        }
    }

    private static func dateFromTime(_ raw: String) -> Date {
        let short = SettingsValidators.formatTimeShort(raw)
        let parts = short.split(separator: ":")
        let hour = parts.first.flatMap { Int($0) } ?? 9
        let minute = parts.dropFirst().first.flatMap { Int($0) } ?? 0
        return Calendar.current.date(from: DateComponents(hour: hour, minute: minute)) ?? Date()
    }
}

struct CategoriesSettingsView: View {
    let ledgerStore: LedgerStore
    let settingsStore: SettingsStore

    @State private var editingCategory: CategoryDTO?
    @State private var showEditor = false
    @State private var pendingDelete: CategoryDTO?

    var body: some View {
        List {
            if let error = settingsStore.errorMessage {
                Section {
                    Label(error, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }
                .listRowBackground(RecuraColors.dangerSoft)
            }

            if ledgerStore.categories.isEmpty {
                Text("categories_empty_body")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .listRowBackground(RecuraColors.background)
            } else {
                ForEach(ledgerStore.categories) { cat in
                    Button {
                        editingCategory = cat
                        showEditor = true
                    } label: {
                        HStack(spacing: 12) {
                            Circle()
                                .fill(RecuraColors.fromHex(cat.colorHex))
                                .frame(width: 14, height: 14)
                            Text(cat.name)
                                .foregroundStyle(RecuraColors.text)
                            Spacer()
                            Text(cat.colorHex.uppercased())
                                .font(RecuraTypography.monoTechnical)
                                .foregroundStyle(RecuraColors.textMuted)
                        }
                    }
                    .listRowBackground(RecuraColors.surface)
                    .swipeActions(edge: .trailing, allowsFullSwipe: false) {
                        Button(role: .destructive) {
                            pendingDelete = cat
                        } label: {
                            Label("action_delete", systemImage: "trash")
                        }
                    }
                }
            }
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("settings_item_categories")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                Button {
                    editingCategory = nil
                    showEditor = true
                } label: {
                    Image(systemName: "plus")
                }
                .accessibilityLabel(Text("category_add_title"))
            }
        }
        .sheet(isPresented: $showEditor) {
            CategoryEditorSheet(editing: editingCategory, store: settingsStore)
                .presentationDetents([.medium])
        }
        .alert(
            "confirm_delete_category_title",
            isPresented: Binding(get: { pendingDelete != nil }, set: { if !$0 { pendingDelete = nil } }),
            presenting: pendingDelete
        ) { cat in
            Button("action_delete", role: .destructive) {
                pendingDelete = nil
                Task { await settingsStore.deleteCategory(id: cat.id) }
            }
            Button("action_cancel", role: .cancel) { pendingDelete = nil }
        } message: { cat in
            Text(String(format: String(localized: "confirm_delete_named_message"), cat.name))
        }
        .onAppear { settingsStore.clearMessages() }
    }
}

private struct CategoryEditorSheet: View {
    let editing: CategoryDTO?
    let store: SettingsStore

    @Environment(\.dismiss) private var dismiss
    @State private var name: String
    @State private var colorHex: String
    @State private var monthlyBudgetInput: String
    @State private var invalidInput = false

    init(editing: CategoryDTO?, store: SettingsStore) {
        self.editing = editing
        self.store = store
        _name = State(initialValue: editing?.name ?? "")
        _colorHex = State(initialValue: editing?.colorHex ?? SettingsValidators.presetCategoryColors[0])
        _monthlyBudgetInput = State(initialValue: editing?.monthlyBudgetLimit.map { "\($0.value)" } ?? "")
    }

    var body: some View {
        NavigationStack {
            Form {
                if invalidInput {
                    Section {
                        Text("category_validation_error")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .listRowBackground(RecuraColors.dangerSoft)
                }

                Section {
                    TextField("category_name_placeholder", text: $name)

                    LazyVGrid(columns: Array(repeating: GridItem(.flexible()), count: 4), spacing: 12) {
                        ForEach(SettingsValidators.presetCategoryColors, id: \.self) { hex in
                            Button {
                                colorHex = hex
                            } label: {
                                Circle()
                                    .fill(RecuraColors.fromHex(hex))
                                    .frame(width: 34, height: 34)
                                    .overlay(
                                        Circle()
                                            .stroke(
                                                colorHex.caseInsensitiveCompare(hex) == .orderedSame ? RecuraColors.text : .clear,
                                                lineWidth: 2.5
                                            )
                                            .padding(-3)
                                    )
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(.vertical, 6)

                    TextField("#047857", text: $colorHex)
                        .font(RecuraTypography.monoTechnical)
                        .textInputAutocapitalization(.characters)
                        .autocorrectionDisabled()

                    LabeledContent("category_monthly_budget_label") {
                        TextField("budgets_no_limit_placeholder", text: $monthlyBudgetInput)
                            .keyboardType(.decimalPad)
                            .multilineTextAlignment(.trailing)
                            .font(RecuraTypography.moneySecondary)
                            .frame(width: 110)
                    }
                }
                .listRowBackground(RecuraColors.surface)
            }
            .scrollContentBackground(.hidden)
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle(editing == nil ? "category_add_title" : "category_edit_title")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("action_cancel") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("action_save") {
                        Task { await save() }
                    }
                    .disabled(store.isBusy)
                }
            }
        }
    }

    private func save() async {
        invalidInput = false
        let parsedBudget = SettingsValidators.parseOptionalBudgetLimit(monthlyBudgetInput)
        guard parsedBudget.isValid,
              let request = SettingsValidators.buildCategoryRequest(
                  name: name,
                  colorHex: colorHex,
                  monthlyBudgetLimit: parsedBudget.value.map { DecimalNumber($0) }
              )
        else {
            invalidInput = true
            return
        }
        if await store.saveCategory(id: editing?.id, request: request) {
            dismiss()
        }
    }
}

struct PaymentMethodsSettingsView: View {
    let ledgerStore: LedgerStore
    let settingsStore: SettingsStore

    @State private var editingMethod: PaymentMethodDTO?
    @State private var showEditor = false
    @State private var pendingDelete: PaymentMethodDTO?

    var body: some View {
        List {
            if let error = settingsStore.errorMessage {
                Section {
                    Label(error, systemImage: "exclamationmark.triangle")
                        .font(.footnote)
                        .foregroundStyle(RecuraColors.danger)
                }
                .listRowBackground(RecuraColors.dangerSoft)
            }

            if ledgerStore.paymentMethods.isEmpty {
                Text("payment_methods_empty_body")
                    .font(.subheadline)
                    .foregroundStyle(RecuraColors.textSecondary)
                    .listRowBackground(RecuraColors.background)
            } else {
                ForEach(ledgerStore.paymentMethods) { method in
                    Button {
                        editingMethod = method
                        showEditor = true
                    } label: {
                        HStack {
                            VStack(alignment: .leading, spacing: 2) {
                                Text(method.name)
                                    .foregroundStyle(RecuraColors.text)
                                Text(paymentTypeKey(method.type))
                                    .font(.caption)
                                    .foregroundStyle(RecuraColors.textSecondary)
                            }
                            Spacer()
                            if let m = method.expiryMonth, let y = method.expiryYear {
                                Text(String(format: "%02d/%04d", m, y))
                                    .font(.caption.monospacedDigit())
                                    .foregroundStyle(RecuraColors.textMuted)
                            }
                        }
                    }
                    .listRowBackground(RecuraColors.surface)
                    .swipeActions(edge: .trailing, allowsFullSwipe: false) {
                        Button(role: .destructive) {
                            pendingDelete = method
                        } label: {
                            Label("action_delete", systemImage: "trash")
                        }
                    }
                }
            }
        }
        .scrollContentBackground(.hidden)
        .background(RecuraColors.background.ignoresSafeArea())
        .navigationTitle("settings_item_payment_methods")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                Button {
                    editingMethod = nil
                    showEditor = true
                } label: {
                    Image(systemName: "plus")
                }
                .accessibilityLabel(Text("payment_method_add_title"))
            }
        }
        .sheet(isPresented: $showEditor) {
            PaymentMethodEditorSheet(editing: editingMethod, store: settingsStore)
                .presentationDetents([.medium])
        }
        .alert(
            "confirm_delete_payment_method_title",
            isPresented: Binding(get: { pendingDelete != nil }, set: { if !$0 { pendingDelete = nil } }),
            presenting: pendingDelete
        ) { pm in
            Button("action_delete", role: .destructive) {
                pendingDelete = nil
                Task { await settingsStore.deletePaymentMethod(id: pm.id) }
            }
            Button("action_cancel", role: .cancel) { pendingDelete = nil }
        } message: { pm in
            Text(String(format: String(localized: "confirm_delete_named_message"), pm.name))
        }
        .onAppear { settingsStore.clearMessages() }
    }

    private func paymentTypeKey(_ type: String) -> LocalizedStringKey {
        switch type {
        case "Card": "pm_type_card"
        case "BankAccount": "pm_type_bank"
        case "PayPal": "pm_type_paypal"
        default: "pm_type_other"
        }
    }
}

private struct PaymentMethodEditorSheet: View {
    let editing: PaymentMethodDTO?
    let store: SettingsStore

    @Environment(\.dismiss) private var dismiss
    @State private var name: String
    @State private var type: String
    @State private var expiryMonth: String
    @State private var expiryYear: String
    @State private var invalidInput = false

    init(editing: PaymentMethodDTO?, store: SettingsStore) {
        self.editing = editing
        self.store = store
        _name = State(initialValue: editing?.name ?? "")
        _type = State(initialValue: editing?.type ?? "Card")
        _expiryMonth = State(initialValue: editing?.expiryMonth.map(String.init) ?? "")
        _expiryYear = State(initialValue: editing?.expiryYear.map(String.init) ?? "")
    }

    var body: some View {
        NavigationStack {
            Form {
                if invalidInput {
                    Section {
                        Text("payment_method_validation_error")
                            .font(.footnote)
                            .foregroundStyle(RecuraColors.danger)
                    }
                    .listRowBackground(RecuraColors.dangerSoft)
                }

                Section {
                    TextField("payment_method_name_placeholder", text: $name)

                    Picker("payment_method_type_label", selection: $type) {
                        Text("pm_type_card").tag("Card")
                        Text("pm_type_bank").tag("BankAccount")
                        Text("pm_type_paypal").tag("PayPal")
                        Text("pm_type_other").tag("Other")
                    }

                    HStack {
                        TextField("pm_expiry_month_placeholder", text: $expiryMonth)
                            .keyboardType(.numberPad)
                        Divider().frame(height: 18)
                        TextField("pm_expiry_year_placeholder", text: $expiryYear)
                            .keyboardType(.numberPad)
                    }
                }
                .listRowBackground(RecuraColors.surface)
            }
            .scrollContentBackground(.hidden)
            .background(RecuraColors.background.ignoresSafeArea())
            .navigationTitle(editing == nil ? "payment_method_add_title" : "payment_method_edit_title")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("action_cancel") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("action_save") {
                        Task { await save() }
                    }
                    .disabled(store.isBusy)
                }
            }
        }
    }

    private func save() async {
        invalidInput = false
        guard let request = SettingsValidators.buildPaymentMethodRequest(
            name: name,
            type: type,
            expiryMonthInput: expiryMonth,
            expiryYearInput: expiryYear
        ) else {
            invalidInput = true
            return
        }
        if await store.savePaymentMethod(id: editing?.id, request: request) {
            dismiss()
        }
    }
}

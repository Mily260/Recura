import Foundation

enum SettingsValidators {
    static let maxImportBytes = 5 * 1024 * 1024
    static let webhookPresets = ["Generic", "Discord", "Ntfy", "Gotify", "Telegram", "HomeAssistant"]
    static let paymentMethodTypes = ["Card", "BankAccount", "PayPal", "Other"]
    static let presetCategoryColors = [
        "#047857", "#2563EB", "#D97706", "#DC2626",
        "#7C3AED", "#0891B2", "#4B5563", "#DB2777",
    ]
    static let supportedLocales = ["pl", "en"]
    static let apiTokenScopes = ["ReadOnly", "ReadWrite"]
    private static let loopbackHosts: Set<String> = ["localhost", "127.0.0.1", "::1", "0:0:0:0:0:0:0:1"]

    static func buildProfileRequest(
        baseCurrency: String,
        timezone: String,
        locale: String,
        notifyTimeHHmm: String
    ) -> UpdateProfileRequestDTO? {
        let currency = baseCurrency.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        guard currency.count == 3, currency.allSatisfy({ $0.isASCII && $0.isLetter }) else { return nil }

        let tz = timezone.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !tz.isEmpty, tz.count <= 64, TimeZone(identifier: tz) != nil else { return nil }

        let loc = locale.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard supportedLocales.contains(loc) else { return nil }

        guard let normalizedTime = normalizeTimeToIso(notifyTimeHHmm) else { return nil }

        return UpdateProfileRequestDTO(
            baseCurrency: currency,
            timezone: tz,
            locale: loc,
            notifyTimeLocal: normalizedTime
        )
    }

    static func normalizeTimeToIso(_ raw: String) -> String? {
        let parts = raw.trimmingCharacters(in: .whitespacesAndNewlines).split(separator: ":")
        guard parts.count == 2 || parts.count == 3,
              let hour = Int(parts[0]), (0...23).contains(hour),
              let minute = Int(parts[1]), (0...59).contains(minute)
        else { return nil }
        let second: Int
        if parts.count == 3 {
            guard let s = Int(parts[2]), (0...59).contains(s) else { return nil }
            second = s
        } else {
            second = 0
        }
        return String(format: "%02d:%02d:%02d", hour, minute, second)
    }

    static func formatTimeShort(_ raw: String) -> String {
        let parts = raw.trimmingCharacters(in: .whitespacesAndNewlines).split(separator: ":")
        guard parts.count >= 2,
              let hour = Int(parts[0]), (0...23).contains(hour),
              let minute = Int(parts[1]), (0...59).contains(minute)
        else { return String(raw.prefix(5)) }
        return String(format: "%02d:%02d", hour, minute)
    }

    static func buildCategoryRequest(
        name: String,
        colorHex: String,
        monthlyBudgetLimit: DecimalNumber? = nil
    ) -> CategoryRequestDTO? {
        let cleanName = name.trimmingCharacters(in: .whitespacesAndNewlines)
        let cleanColor = colorHex.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        guard !cleanName.isEmpty, cleanName.count <= 100 else { return nil }
        guard isValidHexColor(cleanColor) else { return nil }
        if let limit = monthlyBudgetLimit?.value, limit <= 0 { return nil }
        return CategoryRequestDTO(
            name: cleanName,
            colorHex: cleanColor,
            monthlyBudgetLimit: monthlyBudgetLimit
        )
    }

    static func parseOptionalBudgetLimit(_ raw: String) -> (isValid: Bool, value: Decimal?) {
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.isEmpty {
            return (true, nil)
        }
        guard let parsed = SubscriptionFormValidator.parseMoney(trimmed), parsed > 0 else {
            return (false, nil)
        }
        return (true, parsed)
    }

    static func buildPaymentMethodRequest(
        name: String,
        type: String,
        expiryMonthInput: String,
        expiryYearInput: String
    ) -> PaymentMethodRequestDTO? {
        let cleanName = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !cleanName.isEmpty, cleanName.count <= 100 else { return nil }
        guard paymentMethodTypes.contains(type) else { return nil }

        let mRaw = expiryMonthInput.trimmingCharacters(in: .whitespacesAndNewlines)
        let yRaw = expiryYearInput.trimmingCharacters(in: .whitespacesAndNewlines)
        if mRaw.isEmpty && yRaw.isEmpty {
            return PaymentMethodRequestDTO(name: cleanName, type: type, expiryMonth: nil, expiryYear: nil)
        }
        guard let month = Int(mRaw), (1...12).contains(month),
              let year = Int(yRaw), (2000...2100).contains(year)
        else { return nil }
        return PaymentMethodRequestDTO(name: cleanName, type: type, expiryMonth: month, expiryYear: year)
    }

    static func buildEmailConfigJson(email: String?) -> String {
        let trimmed = email?.trimmingCharacters(in: .whitespacesAndNewlines)
        let clean = (trimmed?.isEmpty == false) ? trimmed : nil
        guard let data = try? JSONEncoder().encode(EmailChannelConfigDTO(email: clean)),
              let json = String(data: data, encoding: .utf8)
        else { return "{}" }
        return json
    }

    static func parseWebhookConfig(_ configJson: String) -> WebhookChannelConfigDTO {
        (try? JSONDecoder().decode(WebhookChannelConfigDTO.self, from: Data(configJson.utf8)))
            ?? WebhookChannelConfigDTO()
    }

    /// Builds webhook configJson, omitting `token` when blank so backend PUT preserves any stored secret.
    static func buildWebhookConfigJson(
        url: String,
        preset: String,
        chatId: String,
        token: String
    ) -> String? {
        let cleanUrl = url.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let parsed = URL(string: cleanUrl),
              let scheme = parsed.scheme?.lowercased(),
              scheme == "https" || scheme == "http",
              let host = parsed.host, !host.isEmpty,
              webhookPresets.contains(preset)
        else { return nil }

        let cleanChatId = chatId.trimmingCharacters(in: .whitespacesAndNewlines)
        if preset == "Telegram" && cleanChatId.isEmpty { return nil }

        var payload: [String: String] = [
            "url": cleanUrl,
            "preset": preset,
        ]
        if !cleanChatId.isEmpty {
            payload["chatId"] = cleanChatId
        }
        let cleanToken = token.trimmingCharacters(in: .whitespacesAndNewlines)
        if !cleanToken.isEmpty {
            payload["token"] = cleanToken
        }

        guard let data = try? JSONSerialization.data(withJSONObject: payload, options: [.sortedKeys]),
              let json = String(data: data, encoding: .utf8)
        else { return nil }
        return json
    }

    static func buildOidcProviderRequest(
        slug: String,
        displayName: String,
        issuer: String,
        clientId: String,
        clientSecret: String,
        clearClientSecret: Bool,
        scopes: String,
        isEnabled: Bool,
        autoRegister: Bool
    ) -> UpsertOidcProviderRequestDTO? {
        let cleanSlug = slug.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard !cleanSlug.isEmpty, cleanSlug.count <= 64, isValidSlug(cleanSlug) else { return nil }

        let cleanName = displayName.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !cleanName.isEmpty, cleanName.count <= 100 else { return nil }

        let cleanIssuer = issuer.trimmingCharacters(in: .whitespacesAndNewlines)
            .trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        guard let issuerURL = URL(string: cleanIssuer),
              let scheme = issuerURL.scheme?.lowercased(),
              let rawHost = issuerURL.host, !rawHost.isEmpty
        else { return nil }
        let normalizedHost = rawHost.lowercased().trimmingCharacters(in: CharacterSet(charactersIn: "[]"))
        let isValidIssuer = scheme == "https" || (scheme == "http" && loopbackHosts.contains(normalizedHost))
        guard isValidIssuer else { return nil }

        let cleanClientId = clientId.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !cleanClientId.isEmpty, cleanClientId.count <= 255 else { return nil }

        let scopeTokens = scopes.split(whereSeparator: \.isWhitespace).map(String.init)
        guard scopeTokens.contains("openid") else { return nil }

        let trimmedSecret = clientSecret.trimmingCharacters(in: .whitespacesAndNewlines)
        return UpsertOidcProviderRequestDTO(
            slug: cleanSlug,
            displayName: cleanName,
            issuer: cleanIssuer,
            clientId: cleanClientId,
            clientSecret: trimmedSecret.isEmpty ? nil : trimmedSecret,
            clearClientSecret: clearClientSecret,
            scopes: scopeTokens.joined(separator: " "),
            isEnabled: isEnabled,
            autoRegister: autoRegister
        )
    }

    static func buildOidcCallbackUrl(serverUrl: String, slug: String) -> String {
        let cleanBase = serverUrl.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        let cleanSlug = slug.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        return "\(cleanBase)/api/v1/auth/oidc/\(cleanSlug)/callback"
    }

    static func maskWebhookUrlForDisplay(_ rawUrl: String) -> String {
        var masked = rawUrl.replacingOccurrences(
            of: #"(https?://)[^/@]+@"#,
            with: "$1••••@",
            options: [.regularExpression, .caseInsensitive]
        )
        masked = masked.replacingOccurrences(
            of: #"(/api/webhooks/[^/]+/)[^/?#]+"#,
            with: "$1••••",
            options: [.regularExpression, .caseInsensitive]
        )
        masked = masked.replacingOccurrences(
            of: #"(/bot)[^/?#]+"#,
            with: "$1••••",
            options: [.regularExpression, .caseInsensitive]
        )
        masked = masked.replacingOccurrences(
            of: #"\?[^#]*"#,
            with: "?••••",
            options: [.regularExpression]
        )
        return masked
    }

    static func readDataWithLimit(from url: URL, maxBytes: Int = maxImportBytes) -> Data? {
        if let fileSize = try? url.resourceValues(forKeys: [.fileSizeKey]).fileSize,
           fileSize > maxBytes {
            return nil
        }
        guard let handle = try? FileHandle(forReadingFrom: url) else { return nil }
        defer { try? handle.close() }
        var data = Data()
        let chunkSize = 8 * 1024
        while data.count <= maxBytes {
            let chunk: Data?
            do {
                chunk = try handle.read(upToCount: chunkSize)
            } catch {
                return nil
            }
            guard let chunk, !chunk.isEmpty else { break }
            data.append(chunk)
            if data.count > maxBytes { return nil }
        }
        return data
    }

    static func wrapImportBackupJson(rawDocumentData: Data, mode: String) -> Data? {
        guard mode == "Merge" || mode == "Replace",
              let obj = try? JSONSerialization.jsonObject(with: rawDocumentData),
              obj is [String: Any]
        else { return nil }
        let wrapper: [String: Any] = ["mode": mode, "data": obj]
        return try? JSONSerialization.data(withJSONObject: wrapper, options: [])
    }

    private static func isValidHexColor(_ value: String) -> Bool {
        guard value.count == 7, value.first == "#" else { return false }
        return value.dropFirst().allSatisfy { $0.isHexDigit }
    }

    private static func isValidSlug(_ value: String) -> Bool {
        let parts = value.split(separator: "-", omittingEmptySubsequences: false)
        guard !parts.isEmpty else { return false }
        return parts.allSatisfy { part in
            !part.isEmpty && part.allSatisfy { $0.isASCII && ($0.isLowercase || $0.isNumber) }
        }
    }
}

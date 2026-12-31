package io.github.mily260.recura.domain

import io.github.mily260.recura.data.remote.CatalogServiceDto
import io.github.mily260.recura.data.remote.CategoryDto
import io.github.mily260.recura.data.remote.SubscriptionRequestDto
import java.math.BigDecimal
import java.net.URI
import java.time.LocalDate
import java.util.Locale

data class SubscriptionFormDraft(
    val name: String,
    val notes: String,
    val icon: String?,
    val catalogSlug: String?,
    val categoryId: String?,
    val paymentMethodId: String?,
    val status: String,
    val amountInput: String,
    val currency: String,
    val intervalUnit: String,
    val intervalCountInput: String,
    val billingAnchorDate: LocalDate,
    val trialEndDate: LocalDate?,
    val notifyDaysBeforeInput: String,
    val cancelUrl: String,
    val promoEnabled: Boolean,
    val promoAmountInput: String,
    val promoEndsOn: LocalDate?,
    val isUnderReview: Boolean = false,
    val auditIntervalMonths: Int? = null,
    val contractEndDate: LocalDate? = null,
    val noticePeriodDaysInput: String = "",
    val autoRenewMonthsInput: String = "",
)

enum class SubscriptionFormError {
    NameRequired,
    InvalidAmount,
    InvalidCurrency,
    InvalidIntervalCount,
    InvalidBillingDate,
    TrialEndDateRequired,
    InvalidTrialEndDate,
    InvalidNotifyDays,
    InvalidCancelUrl,
    InvalidPromoAmount,
    PromoEndDateRequired,
    InvalidPromoEndDate,
    InvalidAuditInterval,
    ContractEndDateRequired,
    InvalidContractEndDate,
    InvalidNoticePeriodDays,
    InvalidAutoRenewMonths,
}

sealed interface SubscriptionFormValidationResult {
    data class Valid(val request: SubscriptionRequestDto) : SubscriptionFormValidationResult
    data class Invalid(val error: SubscriptionFormError) : SubscriptionFormValidationResult
}

object SubscriptionFormValidator {
    private val MIN_DATE = LocalDate.of(1970, 1, 1)
    private val MAX_DATE = LocalDate.of(2100, 12, 31)
    private val MAX_AMOUNT = BigDecimal("9999999999.99")

    fun parseMoney(raw: String): BigDecimal? {
        val normalized = raw.trim().replace(" ", "").replace(',', '.')
        if (normalized.isEmpty()) return null
        val value = runCatching { BigDecimal(normalized) }.getOrNull() ?: return null
        if (value < BigDecimal.ZERO || value > MAX_AMOUNT) return null
        if (value.stripTrailingZeros().scale() > 2) return null
        return value
    }

    fun isAllowedDate(date: LocalDate): Boolean = !date.isBefore(MIN_DATE) && !date.isAfter(MAX_DATE)

    fun maxIntervalCount(unit: String): Int = when (unit.lowercase(Locale.ROOT)) {
        "day" -> 3650
        "week" -> 520
        "month" -> 120
        "year" -> 100
        else -> 0
    }

    fun validate(draft: SubscriptionFormDraft): SubscriptionFormValidationResult {
        val name = draft.name.trim()
        if (name.isEmpty() || name.length > 150) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.NameRequired)
        }

        val amount = parseMoney(draft.amountInput)
            ?: return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidAmount)

        val currency = draft.currency.trim().uppercase(Locale.ROOT)
        if (currency.length != 3 || !currency.all { it in 'A'..'Z' }) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidCurrency)
        }

        val intervalCount = draft.intervalCountInput.trim().toIntOrNull()
        val maxInterval = maxIntervalCount(draft.intervalUnit)
        if (intervalCount == null || intervalCount <= 0 || intervalCount > maxInterval) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidIntervalCount)
        }

        if (!isAllowedDate(draft.billingAnchorDate)) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidBillingDate)
        }

        val isTrial = draft.status.equals("Trial", ignoreCase = true)
        if (isTrial && draft.trialEndDate == null) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.TrialEndDateRequired)
        }
        if (draft.trialEndDate != null && !isAllowedDate(draft.trialEndDate)) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidTrialEndDate)
        }

        val notifyDays = draft.notifyDaysBeforeInput.trim().toIntOrNull()
        if (notifyDays == null || notifyDays !in 0..365) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidNotifyDays)
        }

        val cancelUrl = draft.cancelUrl.trim().ifEmpty { null }
        if (cancelUrl != null && !isValidHttpUrl(cancelUrl)) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidCancelUrl)
        }

        var promoAmount: BigDecimal? = null
        var promoEndsOn: LocalDate? = null
        if (draft.promoEnabled) {
            promoAmount = parseMoney(draft.promoAmountInput)
                ?: return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidPromoAmount)
            promoEndsOn = draft.promoEndsOn
                ?: return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.PromoEndDateRequired)
            if (!isAllowedDate(promoEndsOn)) {
                return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidPromoEndDate)
            }
        }

        val auditIntervalMonths = draft.auditIntervalMonths
        if (auditIntervalMonths != null && auditIntervalMonths !in 1..24) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidAuditInterval)
        }

        val noticePeriodRaw = draft.noticePeriodDaysInput.trim()
        val noticePeriodDays = if (noticePeriodRaw.isEmpty()) {
            null
        } else {
            val parsed = noticePeriodRaw.toIntOrNull()
            if (parsed == null || parsed !in 0..365) {
                return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidNoticePeriodDays)
            }
            parsed
        }

        val autoRenewRaw = draft.autoRenewMonthsInput.trim()
        val autoRenewMonths = if (autoRenewRaw.isEmpty()) {
            null
        } else {
            val parsed = autoRenewRaw.toIntOrNull()
            if (parsed == null || parsed !in 1..120) {
                return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidAutoRenewMonths)
            }
            parsed
        }

        val contractEndDate = draft.contractEndDate
        if ((noticePeriodDays != null || autoRenewMonths != null) && contractEndDate == null) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.ContractEndDateRequired)
        }
        if (contractEndDate != null && !isAllowedDate(contractEndDate)) {
            return SubscriptionFormValidationResult.Invalid(SubscriptionFormError.InvalidContractEndDate)
        }

        val isCancelled = draft.status.equals("Cancelled", ignoreCase = true)

        return SubscriptionFormValidationResult.Valid(
            SubscriptionRequestDto(
                name = name,
                notes = draft.notes.trim().ifEmpty { null }?.take(2000),
                icon = draft.icon?.trim()?.ifEmpty { null },
                catalogSlug = draft.catalogSlug?.trim()?.ifEmpty { null },
                categoryId = draft.categoryId,
                paymentMethodId = draft.paymentMethodId,
                status = draft.status,
                amount = amount,
                currency = currency,
                intervalUnit = draft.intervalUnit,
                intervalCount = intervalCount,
                billingAnchorDate = draft.billingAnchorDate,
                trialEndDate = if (isTrial) draft.trialEndDate else null,
                notifyDaysBefore = notifyDays,
                cancelUrl = cancelUrl,
                promoAmount = promoAmount,
                promoEndsOn = promoEndsOn,
                isUnderReview = !isCancelled && draft.isUnderReview,
                auditIntervalMonths = auditIntervalMonths,
                contractEndDate = contractEndDate,
                noticePeriodDays = noticePeriodDays,
                autoRenewMonths = autoRenewMonths,
            ),
        )
    }

    fun computeCancellationDeadline(contractEndDate: LocalDate?, noticePeriodDays: Int?): LocalDate? {
        if (contractEndDate == null || noticePeriodDays == null || noticePeriodDays !in 0..365) {
            return null
        }
        return contractEndDate.minusDays(noticePeriodDays.toLong())
    }

    fun filterCatalog(services: List<CatalogServiceDto>, query: String): List<CatalogServiceDto> {
        val q = query.trim()
        if (q.isEmpty()) return services
        return services.filter { svc ->
            svc.name.contains(q, ignoreCase = true) ||
                svc.slug.contains(q, ignoreCase = true) ||
                svc.category.contains(q, ignoreCase = true) ||
                svc.aliases.any { it.contains(q, ignoreCase = true) }
        }
    }

    fun matchCategoryId(catalogCategory: String, categories: List<CategoryDto>): String? {
        val needle = catalogCategory.trim().lowercase(Locale.ROOT)
        if (needle.isEmpty()) return null
        return categories.firstOrNull { it.name.trim().lowercase(Locale.ROOT) == needle }?.id
            ?: categories.firstOrNull { it.name.trim().lowercase(Locale.ROOT).contains(needle) }?.id
    }

    fun resolveFullFeedUrl(rawUrl: String, serverBaseUrl: String): String {
        val trimmed = rawUrl.trim()
        if (trimmed.startsWith("https://", ignoreCase = true) || trimmed.startsWith("http://", ignoreCase = true)) {
            return trimmed
        }
        val cleanBase = serverBaseUrl.trimEnd('/')
        val cleanPath = if (trimmed.startsWith("/")) trimmed else "/$trimmed"
        return "$cleanBase$cleanPath"
    }

    private fun isValidHttpUrl(value: String): Boolean {
        if (value.length > 500) return false
        val uri = runCatching { URI(value) }.getOrNull() ?: return false
        val scheme = uri.scheme?.lowercase(Locale.ROOT)
        return (scheme == "https" || scheme == "http") && !uri.host.isNullOrBlank()
    }
}

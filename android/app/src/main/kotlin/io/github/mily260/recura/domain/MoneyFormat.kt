package io.github.mily260.recura.domain

import java.math.BigDecimal
import java.text.NumberFormat
import java.util.Currency
import java.util.Locale

/**
 * Formats monetary amounts strictly from [BigDecimal] (never Float/Double),
 * masking the output when Privacy Mode is enabled.
 */
object MoneyFormat {
    const val MASKED_PLACEHOLDER = "••••"

    fun format(
        amount: BigDecimal,
        currencyCode: String,
        privacyMode: Boolean = false,
        locale: Locale = Locale.getDefault(),
    ): String {
        if (privacyMode) {
            return MASKED_PLACEHOLDER
        }
        val formatter = NumberFormat.getCurrencyInstance(locale).apply {
            maximumFractionDigits = 2
            minimumFractionDigits = 2
            runCatching {
                currency = Currency.getInstance(currencyCode.uppercase(Locale.ROOT))
            }
        }
        return formatter.format(amount)
    }
}

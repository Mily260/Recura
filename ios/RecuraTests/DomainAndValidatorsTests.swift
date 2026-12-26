import Foundation
import Testing
@testable import Recura

struct DomainAndValidatorsTests {
    @Test func calendarDateParsesValidatesAndRoundTripsJson() throws {
        let valid = try #require(CalendarDate(isoString: "2024-02-29"))
        #expect(valid.year == 2024 && valid.month == 2 && valid.day == 29)
        #expect(valid.isoString == "2024-02-29")

        #expect(CalendarDate(isoString: "2025-02-29") == nil)
        #expect(CalendarDate(isoString: "2026-04-31") == nil)
        #expect(CalendarDate(isoString: "2026-4-1") == nil)
        #expect(CalendarDate(isoString: "not-a-date") == nil)

        let earlier = try #require(CalendarDate(isoString: "2026-01-31"))
        let later = try #require(CalendarDate(isoString: "2026-02-28"))
        #expect(earlier < later)

        let encoded = try JSONEncoder().encode(earlier)
        #expect(String(data: encoded, encoding: .utf8) == "\"2026-01-31\"")
        let decoded = try JSONDecoder().decode(CalendarDate.self, from: encoded)
        #expect(decoded == earlier)
    }

    @Test func decimalNumberDecodesJsonStringAndNumberExactly() throws {
        let fromNumber = try JSONDecoder().decode(DecimalNumber.self, from: Data("23.99".utf8))
        let fromString = try JSONDecoder().decode(DecimalNumber.self, from: Data("\"23.99\"".utf8))
        #expect(fromNumber.value == Decimal(string: "23.99", locale: Locale(identifier: "en_US_POSIX")))
        #expect(fromNumber == fromString)

        let commaInput = try #require(DecimalNumber(string: "123,45"))
        #expect(commaInput.value == Decimal(string: "123.45", locale: Locale(identifier: "en_US_POSIX")))

        let formatted = MoneyFormatter.format(fromNumber.value, currencyCode: "PLN", locale: Locale(identifier: "pl_PL"))
        #expect(formatted.contains("23,99"))
    }

    @Test func serverUrlValidatorEnforcesHttpsAndLanHttpConsent() {
        #expect(
            ServerUrlValidator.validate("https://recura.mojdom.pl/", allowLanHttp: false)
                == .valid(normalizedUrl: "https://recura.mojdom.pl", isLanHttp: false)
        )
        #expect(
            ServerUrlValidator.validate("https://recura.mojdom.pl:443/app/", allowLanHttp: false)
                == .valid(normalizedUrl: "https://recura.mojdom.pl/app", isLanHttp: false)
        )
        #expect(
            ServerUrlValidator.validate("http://recura.example.com", allowLanHttp: true)
                == .publicHttpNotAllowed
        )
        #expect(
            ServerUrlValidator.validate("http://192.168.1.25:5080/", allowLanHttp: false)
                == .needsLanHttpConsent(normalizedUrl: "http://192.168.1.25:5080")
        )
        #expect(
            ServerUrlValidator.validate("http://192.168.1.25:5080/", allowLanHttp: true)
                == .valid(normalizedUrl: "http://192.168.1.25:5080", isLanHttp: true)
        )
        #expect(
            ServerUrlValidator.validate("http://100.88.10.2:8080", allowLanHttp: true)
                == .valid(normalizedUrl: "http://100.88.10.2:8080", isLanHttp: true)
        )
        #expect(
            ServerUrlValidator.validate("http://recura.local:5080", allowLanHttp: true)
                == .valid(normalizedUrl: "http://recura.local:5080", isLanHttp: true)
        )
        #expect(ServerUrlValidator.validate("https://user:pass@recura.mojdom.pl", allowLanHttp: false) == .invalidUrl)
        #expect(ServerUrlValidator.validate("ftp://recura.mojdom.pl", allowLanHttp: false) == .invalidUrl)
        #expect(ServerUrlValidator.validate("not a url", allowLanHttp: false) == .invalidUrl)

        let oidcURL = ServerUrlValidator.buildOidcLoginURL(
            serverBaseUrl: "https://recura.mojdom.pl/",
            slug: "pocket-id"
        )
        #expect(oidcURL?.absoluteString == "https://recura.mojdom.pl/api/v1/auth/oidc/pocket-id/login?client=mobile")
    }

    @Test func oidcCallbackParserExtractsCodeAndErrors() {
        #expect(
            OidcCallbackParser.parse("recura://auth/callback?oidc_code=abc-123")
                == .success(code: "abc-123")
        )
        #expect(
            OidcCallbackParser.parse("recura://auth/callback?oidc_error=access_denied")
                == .failure(error: "access_denied")
        )
        #expect(OidcCallbackParser.parse("https://recura.mojdom.pl/callback?oidc_code=abc") == nil)
        #expect(OidcCallbackParser.parse("recura://other/callback?oidc_code=abc") == nil)
        #expect(OidcCallbackParser.parse("recura://auth/callback") == nil)
    }
}

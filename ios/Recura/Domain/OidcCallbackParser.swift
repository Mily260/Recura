import Foundation

enum OidcCallbackResult: Equatable, Sendable {
    case success(code: String)
    case failure(error: String)
}

/// Parses `recura://auth/callback?oidc_code=...` or `?oidc_error=...` deep-links.
enum OidcCallbackParser {
    static let callbackScheme = "recura"
    private static let callbackHost = "auth"
    private static let callbackPath = "/callback"

    static func parse(_ url: URL) -> OidcCallbackResult? {
        guard let components = URLComponents(url: url, resolvingAgainstBaseURL: false),
              components.scheme?.lowercased() == callbackScheme,
              components.host?.lowercased() == callbackHost,
              components.path == callbackPath
        else {
            return nil
        }

        let items = components.queryItems ?? []
        if let error = items.first(where: { $0.name == "oidc_error" })?.value, !error.isEmpty {
            return .failure(error: error)
        }
        if let code = items.first(where: { $0.name == "oidc_code" })?.value, !code.isEmpty {
            return .success(code: code)
        }
        return nil
    }

    static func parse(_ urlString: String?) -> OidcCallbackResult? {
        guard let urlString, !urlString.isEmpty, let url = URL(string: urlString) else { return nil }
        return parse(url)
    }
}

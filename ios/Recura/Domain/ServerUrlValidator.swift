import Foundation

enum ServerUrlValidationResult: Equatable, Sendable {
    case valid(normalizedUrl: String, isLanHttp: Bool)
    case needsLanHttpConsent(normalizedUrl: String)
    case publicHttpNotAllowed
    case invalidUrl
}

/// Validates self-hosted Recura instance URLs.
/// HTTPS is allowed for any valid host; cleartext HTTP is blocked for public hosts
/// and permitted for private LAN / loopback / Tailscale hosts only after explicit user opt-in.
enum ServerUrlValidator {
    static func validate(_ rawInput: String, allowLanHttp: Bool) -> ServerUrlValidationResult {
        var trimmed = rawInput.trimmingCharacters(in: .whitespacesAndNewlines)
        while trimmed.hasSuffix("/") {
            trimmed.removeLast()
        }
        guard !trimmed.isEmpty, let components = URLComponents(string: trimmed) else {
            return .invalidUrl
        }
        guard let scheme = components.scheme?.lowercased(), scheme == "https" || scheme == "http" else {
            return .invalidUrl
        }
        if components.user != nil || components.password != nil || components.query != nil || components.fragment != nil {
            return .invalidUrl
        }
        guard let rawHost = components.host?.lowercased(), !rawHost.isEmpty else {
            return .invalidUrl
        }
        let host = rawHost.trimmingCharacters(in: CharacterSet(charactersIn: "[]"))
        guard !host.isEmpty else { return .invalidUrl }

        if let port = components.port, !(1...65535).contains(port) {
            return .invalidUrl
        }

        let formattedHost = host.contains(":") ? "[\(host)]" : host
        let portSuffix: String
        if let port = components.port,
           !((scheme == "https" && port == 443) || (scheme == "http" && port == 80)) {
            portSuffix = ":\(port)"
        } else {
            portSuffix = ""
        }

        var cleanPath = components.percentEncodedPath
        while cleanPath.hasSuffix("/") {
            cleanPath.removeLast()
        }
        let normalized = "\(scheme)://\(formattedHost)\(portSuffix)\(cleanPath)"

        if scheme == "https" {
            return .valid(normalizedUrl: normalized, isLanHttp: false)
        }

        guard isPrivateOrLocalHost(host) else {
            return .publicHttpNotAllowed
        }

        return allowLanHttp
            ? .valid(normalizedUrl: normalized, isLanHttp: true)
            : .needsLanHttpConsent(normalizedUrl: normalized)
    }

    static func isPrivateOrLocalHost(_ rawHost: String) -> Bool {
        let host = rawHost.lowercased().trimmingCharacters(in: CharacterSet(charactersIn: "[]"))
        if host == "localhost" || host == "::1" || host == "0:0:0:0:0:0:0:1" { return true }
        if host.hasSuffix(".local") || host.hasSuffix(".lan") || host.hasSuffix(".home.arpa") { return true }

        // IPv6 ULA (fc00::/7)
        if host.contains(":") {
            guard let firstPart = host.split(separator: ":", maxSplits: 1).first,
                  let firstGroup = UInt16(firstPart, radix: 16)
            else {
                return false
            }
            return (firstGroup & 0xFE00) == 0xFC00
        }

        guard let octets = parseIPv4(host) else { return false }
        let (a, b) = (octets[0], octets[1])
        return a == 127
            || a == 10
            || (a == 172 && (16...31).contains(b))
            || (a == 192 && b == 168)
            || (a == 100 && (64...127).contains(b)) // CGNAT / Tailscale
    }

    static func buildOidcLoginURL(serverBaseUrl: String, slug: String) -> URL? {
        let cleanBase = serverBaseUrl.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        let trimmedSlug = slug.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !cleanBase.isEmpty, !trimmedSlug.isEmpty else { return nil }
        var allowed = CharacterSet.urlPathAllowed
        allowed.remove(charactersIn: "/")
        guard let encodedSlug = trimmedSlug.addingPercentEncoding(withAllowedCharacters: allowed) else {
            return nil
        }
        return URL(string: "\(cleanBase)/api/v1/auth/oidc/\(encodedSlug)/login?client=mobile")
    }

    private static func parseIPv4(_ host: String) -> [Int]? {
        let parts = host.split(separator: ".", omittingEmptySubsequences: false)
        guard parts.count == 4 else { return nil }
        var octets: [Int] = []
        octets.reserveCapacity(4)
        for part in parts {
            guard let value = Int(part), (0...255).contains(value) else { return nil }
            octets.append(value)
        }
        return octets
    }
}

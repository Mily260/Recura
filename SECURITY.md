# Security Policy

## Supported Versions

Only the latest release and the `main` branch receive security fixes.

## Reporting a Vulnerability

Please **do not** open a public issue for security problems.

Report privately via one of:

- GitHub: Security → "Report a vulnerability"
- Email: m.smolinski@hackwell.eu

Include: a description, reproduction steps, affected version, and impact.

You can expect an acknowledgement within 7 days and a fix or mitigation plan
within 90 days. We follow coordinated disclosure and will credit reporters
unless they prefer to stay anonymous.

## Scope

In scope: Recura API, web app, Docker image, webhook handling.

Out of scope: misconfigured self-hosted instances (weak secrets, exposed
database), attacks requiring prior access to the server.

## Hardening Tips for Self-Hosters

- Set strong, unique `JWT_SECRET` and `POSTGRES_PASSWORD` values.
- Serve over HTTPS behind a reverse proxy.
- Set `ALLOW_REGISTRATION=false` for private instances.
- Keep `ALLOW_LAN_HTTP_WEBHOOKS=false` unless you need it.

#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"

# Default configuration (overridable via flags or environment variables)
PROJECT="${SANDBOX_PROJECT:-recura-sandbox}"
APP_PORT="${SANDBOX_PORT:-8088}"
APP_BIND_ADDRESS="${SANDBOX_BIND:-127.0.0.1}"
POSTGRES_PORT="${SANDBOX_PG_PORT:-5439}"
MAILPIT_PORT="${SANDBOX_MAILPIT_PORT:-8025}"
MAILPIT_SMTP_PORT="${SANDBOX_SMTP_PORT:-1025}"
USE_MAILPIT="${SANDBOX_MAILPIT:-1}"
POSTGRES_DB="${SANDBOX_PG_DB:-recura}"
POSTGRES_USER="${SANDBOX_PG_USER:-recura}"
POSTGRES_PASSWORD="${SANDBOX_PG_PASSWORD:-recura_sandbox_pass}"
JWT_SECRET="${SANDBOX_JWT_SECRET:-recura_sandbox_jwt_secret_key_min_32_characters_long_01}"
PROFILE="${SANDBOX_PROFILE:-full}"
LOCALE="${SANDBOX_LOCALE:-pl}"
CURRENCY="${SANDBOX_CURRENCY:-PLN}"
DEMO_EMAIL="${SANDBOX_EMAIL:-demo@recura.local}"
DEMO_PASSWORD="${SANDBOX_PASSWORD:-RecuraDemo123!}"

NO_SEED=0
FRESH=0
DO_PULL=0
NO_CACHE=0
RESEED=0
CLEAN_VOLUMES=0
FOLLOW_LOGS=0
LOG_SERVICE=""

usage() {
  cat <<EOF
Recura Sandbox Manager — isolated Docker sandbox with realistic demo data and zero-loss code updates.

Usage:
  $(basename "$0") <command> [options]

Commands:
  up              Build (if needed), start sandbox, wait for healthcheck, and seed demo data
  update          Rebuild Recura image from current code and restart container (keeps database & applies migrations)
  seed            Seed sample data into running sandbox (idempotent — skips existing items)
  reset           Wipe sandbox database volume, rebuild/start fresh, and re-seed demo data
  status          Show container status, URL, demo credentials, and record counts
  logs [service]  Show Docker logs (service: recura | postgres | mailpit, optional -f/--follow)
  down            Stop sandbox containers (keeps DB volume unless --clean / -v is passed)
  help            Show this help message

Options:
  -p, --port <port>          Web/API port on host (default: ${APP_PORT})
      --bind <addr>          Host bind address, e.g. 0.0.0.0 for LAN/mobile (default: ${APP_BIND_ADDRESS})
      --pg-port <port>       PostgreSQL port on host (default: ${POSTGRES_PORT})
      --mailpit-port <port>  Mailpit Web UI port on host (default: ${MAILPIT_PORT})
      --smtp-port <port>     Mailpit SMTP port on host (default: ${MAILPIT_SMTP_PORT})
      --no-mailpit           Disable Mailpit e-mail catcher container
      --project <name>       Docker Compose project name (default: ${PROJECT})
      --profile <full|min>   Seed data profile: full (10 subs) or minimal (4 subs) (default: ${PROFILE})
      --locale <pl|en>       Demo user locale and category names (default: ${LOCALE})
      --currency <ISO>       Demo user base currency, e.g. PLN, EUR, USD (default: ${CURRENCY})
      --email <email>        Demo admin account email (default: ${DEMO_EMAIL})
      --password <pass>      Demo account password (default: ${DEMO_PASSWORD})
      --no-seed              (up) Start without seeding demo data
      --fresh                (up) Remove existing DB volume before starting
      --pull                 (update) Run 'git pull --ff-only' before rebuilding
      --no-cache             (up/update/reset) Rebuild Docker image without build cache
      --reseed               (update) Re-run idempotent seed after updating code
  -v, --clean                (down) Also remove PostgreSQL data volume
  -f, --follow               (logs) Follow log output

Examples:
  ./scripts/sandbox.sh up
  ./scripts/sandbox.sh up --profile minimal --locale en --currency EUR --port 8090
  ./scripts/sandbox.sh up --bind 0.0.0.0 --port 8088
  ./scripts/sandbox.sh update
  ./scripts/sandbox.sh update --pull --reseed
  ./scripts/sandbox.sh reset --profile full
  ./scripts/sandbox.sh down --clean
EOF
}

log_info() { printf '\033[1;34m[sandbox]\033[0m %s\n' "$*"; }
log_ok()   { printf '\033[1;32m[sandbox]\033[0m %s\n' "$*"; }
log_warn() { printf '\033[1;33m[sandbox]\033[0m %s\n' "$*"; }
log_err()  { printf '\033[1;31m[sandbox]\033[0m %s\n' "$*" >&2; }

require_cmd() {
  command -v "$1" >/dev/null 2>&1 || {
    log_err "Required command not found: $1"
    exit 1
  }
}

require_arg() {
  if [[ "$1" -lt 2 ]]; then
    log_err "Option $2 requires a value."
    exit 1
  fi
}

sandbox_public_base_url() {
  if [[ -n "${SANDBOX_PUBLIC_BASE_URL:-}" ]]; then
    echo "${SANDBOX_PUBLIC_BASE_URL}"
  elif [[ "${APP_BIND_ADDRESS}" == "0.0.0.0" || "${APP_BIND_ADDRESS}" == "::" ]]; then
    echo "http://127.0.0.1:${APP_PORT}"
  else
    echo "http://${APP_BIND_ADDRESS}:${APP_PORT}"
  fi
}

compose() {
  local compose_files=(-f docker-compose.yml -f docker-compose.dev.yml)
  if [[ "${USE_MAILPIT}" -eq 1 ]]; then
    compose_files+=(-f docker-compose.sandbox.yml)
  fi
  local public_base_url
  public_base_url="$(sandbox_public_base_url)"
  (
    cd "${REPO_ROOT}"
    POSTGRES_DB="${POSTGRES_DB}" \
    POSTGRES_USER="${POSTGRES_USER}" \
    POSTGRES_PASSWORD="${POSTGRES_PASSWORD}" \
    POSTGRES_PORT="${POSTGRES_PORT}" \
    APP_BIND_ADDRESS="${APP_BIND_ADDRESS}" \
    APP_PORT="${APP_PORT}" \
    MAILPIT_PORT="${MAILPIT_PORT}" \
    MAILPIT_SMTP_PORT="${MAILPIT_SMTP_PORT}" \
    JWT_SECRET="${JWT_SECRET}" \
    PUBLIC_BASE_URL="${public_base_url}" \
    SMTP_HOST="" \
    SMTP_USERNAME="" \
    SMTP_PASSWORD="" \
    SMTP_FROM="" \
    SMTP_USE_SSL="false" \
    ENCRYPTION_KEY="" \
    WEBPUSH_SUBJECT="" \
    WEBPUSH_PUBLIC_KEY="" \
    WEBPUSH_PRIVATE_KEY="" \
    ALLOW_REGISTRATION="true" \
    AUTO_MIGRATE="true" \
    ALLOW_LAN_HTTP_WEBHOOKS="true" \
    ADMIN_EMAIL="${DEMO_EMAIL}" \
    docker compose "${compose_files[@]}" -p "${PROJECT}" "$@"
  )
}

base_url() {
  echo "http://127.0.0.1:${APP_PORT}"
}

wait_for_health() {
  local url
  url="$(base_url)/api/v1/health"
  log_info "Waiting for API health at ${url}..."
  for _ in $(seq 1 60); do
    if curl -fsS "${url}" >/dev/null 2>&1; then
      return 0
    fi
    sleep 1
  done
  log_err "API did not become healthy within 60s. Check logs: ./scripts/sandbox.sh logs"
  return 1
}

ensure_fallback_exchange_rates() {
  if [[ -z "$(compose ps -q --status running postgres 2>/dev/null)" ]]; then
    return 0
  fi

  local count
  if ! count="$(compose exec -T postgres psql -U "${POSTGRES_USER}" -d "${POSTGRES_DB}" -tAc "SELECT COUNT(*) FROM exchange_rates;")"; then
    log_err "Failed to query exchange_rates table in sandbox PostgreSQL."
    return 1
  fi
  count="$(echo "${count}" | tr -d '[:space:]')"
  if [[ "${count}" == "0" ]]; then
    log_info "No exchange rates synced yet — inserting fallback FX rates (EUR/PLN/USD/GBP) for offline sandbox..."
    compose exec -T postgres psql -U "${POSTGRES_USER}" -d "${POSTGRES_DB}" >/dev/null <<'SQL'
INSERT INTO exchange_rates (id, base_currency, target_currency, rate_date, rate, fetched_at)
VALUES
  (gen_random_uuid(), 'EUR', 'PLN', CURRENT_DATE, 4.280000, NOW()),
  (gen_random_uuid(), 'EUR', 'USD', CURRENT_DATE, 1.080000, NOW()),
  (gen_random_uuid(), 'EUR', 'GBP', CURRENT_DATE, 0.850000, NOW()),
  (gen_random_uuid(), 'EUR', 'CHF', CURRENT_DATE, 0.940000, NOW())
ON CONFLICT DO NOTHING;
SQL
  fi
}

run_seed() {
  require_cmd python3
  ensure_fallback_exchange_rates

  log_info "Seeding sandbox data (profile=${PROFILE}, locale=${LOCALE}, currency=${CURRENCY})..."
  SANDBOX_BASE_URL="$(base_url)" \
  SANDBOX_PROFILE="${PROFILE}" \
  SANDBOX_LOCALE="${LOCALE}" \
  SANDBOX_CURRENCY="${CURRENCY}" \
  SANDBOX_EMAIL="${DEMO_EMAIL}" \
  SANDBOX_PASSWORD="${DEMO_PASSWORD}" \
  SANDBOX_MAILPIT="${USE_MAILPIT}" \
  python3 - <<'PY'
import datetime
import json
import os
import sys
import urllib.error
import urllib.request

BASE = os.environ["SANDBOX_BASE_URL"].rstrip("/")
PROFILE = os.environ["SANDBOX_PROFILE"].lower()
LOCALE = "en" if os.environ["SANDBOX_LOCALE"].lower().startswith("en") else "pl"
CURRENCY = os.environ["SANDBOX_CURRENCY"].upper()
EMAIL = os.environ["SANDBOX_EMAIL"]
PASSWORD = os.environ["SANDBOX_PASSWORD"]
FRIEND_EMAIL = "anna@recura.local"

TODAY = datetime.date.today()

def iso(d: datetime.date) -> str:
    return d.isoformat()

def shift_months(d: datetime.date, delta_months: int) -> datetime.date:
    y = d.year + (d.month - 1 + delta_months) // 12
    m = (d.month - 1 + delta_months) % 12 + 1
    # Clamp day to last day of target month
    next_m = datetime.date(y + (m // 12), (m % 12) + 1, 1)
    last_day = (next_m - datetime.timedelta(days=1)).day
    return datetime.date(y, m, min(d.day, last_day))

def api(method: str, path: str, body=None, token=None):
    headers = {}
    data = None
    if body is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(body).encode("utf-8")
    if token:
        headers["Authorization"] = f"Bearer {token}"
    req = urllib.request.Request(f"{BASE}{path}", data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=15) as resp:
            raw = resp.read().decode("utf-8")
            parsed = json.loads(raw) if raw and raw.strip()[:1] in "{[" else raw
            return resp.status, parsed
    except urllib.error.HTTPError as err:
        raw = err.read().decode("utf-8")
        try:
            parsed = json.loads(raw) if raw else {}
        except Exception:
            parsed = raw
        return err.code, parsed

def register_or_login(email: str, password: str):
    status, data = api("POST", "/api/v1/auth/register", {
        "email": email,
        "password": password,
        "deviceName": "Recura Sandbox Seeder",
    })
    if status in (200, 201):
        return data["accessToken"], data["user"], True
    status, data = api("POST", "/api/v1/auth/login", {
        "email": email,
        "password": password,
        "deviceName": "Recura Sandbox Seeder",
    })
    if status != 200:
        raise RuntimeError(f"Failed to register or login {email}: HTTP {status} {data}")
    return data["accessToken"], data["user"], False

# 1. Users (admin/demo + secondary friend account for LinkedUserId & Admin panel)
token, demo_user, demo_created = register_or_login(EMAIL, PASSWORD)
_, _, friend_created = register_or_login(FRIEND_EMAIL, PASSWORD)

# Update profile settings (baseCurrency, locale, timezone)
api("PUT", "/api/v1/auth/me", {
    "baseCurrency": CURRENCY,
    "timezone": "Europe/Warsaw" if LOCALE == "pl" else "UTC",
    "locale": LOCALE,
    "notifyTimeLocal": "09:00",
}, token=token)

# 2. Categories (idempotent by name)
is_pl = LOCALE == "pl"
cat_defs = [
    ("Rozrywka" if is_pl else "Streaming", "#10B981", 120.0),
    ("Chmura i AI" if is_pl else "Cloud & AI", "#3B82F6", 180.0),
    ("Produktywność" if is_pl else "Productivity", "#8B5CF6", 100.0),
    ("Zdrowie i Sport" if is_pl else "Health & Fitness", "#F59E0B", 160.0),
    ("Dom i Usługi" if is_pl else "Home & Utilities", "#EC4899", None),
]

_, existing_cats = api("GET", "/api/v1/categories", token=token)
cats_by_name = {c["name"].lower(): c for c in (existing_cats if isinstance(existing_cats, list) else [])}
cat_ids = []
for name, color, budget_limit in cat_defs:
    existing = cats_by_name.get(name.lower())
    if existing:
        cat_ids.append(existing["id"])
    else:
        payload = {"name": name, "colorHex": color}
        if budget_limit is not None:
            payload["monthlyBudgetLimit"] = budget_limit
        st, created = api("POST", "/api/v1/categories", payload, token=token)
        if st in (200, 201):
            cat_ids.append(created["id"])
        else:
            raise RuntimeError(f"Category '{name}' failed: {st} {created}")

c_stream, c_cloud, c_prod, c_health, c_home = cat_ids

# 3. Payment methods (idempotent by name)
next_month = shift_months(TODAY, 1)
pm_defs = [
    ("Revolut Visa", "Card", next_month.month, next_month.year),
    ("mBank Mastercard" if is_pl else "Main Mastercard", "Card", 11, TODAY.year + 2),
    ("PayPal", "PayPal", None, None),
    ("Konto główne" if is_pl else "Checking Account", "BankAccount", None, None),
]

_, existing_pms = api("GET", "/api/v1/payment-methods", token=token)
pms_by_name = {p["name"].lower(): p for p in (existing_pms if isinstance(existing_pms, list) else [])}
pm_ids = []
for name, pm_type, exp_m, exp_y in pm_defs:
    existing = pms_by_name.get(name.lower())
    if existing:
        pm_ids.append(existing["id"])
    else:
        st, created = api("POST", "/api/v1/payment-methods", {
            "name": name,
            "type": pm_type,
            "expiryMonth": exp_m,
            "expiryYear": exp_y,
        }, token=token)
        if st in (200, 201):
            pm_ids.append(created["id"])
        else:
            raise RuntimeError(f"PaymentMethod '{name}' failed: {st} {created}")

pm_revolut, pm_card, pm_paypal, pm_bank = pm_ids

# 4. Subscriptions (idempotent by name)
_, existing_subs = api("GET", "/api/v1/subscriptions", token=token)
subs_by_name = {s["name"].lower(): s for s in (existing_subs if isinstance(existing_subs, list) else [])}

sub_defs = [
    {
        "name": "Netflix Family",
        "catalogSlug": "netflix",
        "icon": "netflix",
        "categoryId": c_stream,
        "paymentMethodId": pm_card,
        "status": "Active",
        "amount": 60.00,
        "currency": "PLN",
        "intervalUnit": "Month",
        "intervalCount": 1,
        "billingAnchorDate": iso(shift_months(TODAY, -4) + datetime.timedelta(days=3)),
        "notifyDaysBefore": 3,
        "cancelUrl": "https://www.netflix.com/cancelplan",
        "notes": "Plan 4K współdzielony z rodziną" if is_pl else "4K plan shared with family",
        "auditIntervalMonths": 6,
        "_shares": [
            {"participantName": "Anna", "participantEmail": FRIEND_EMAIL, "splitType": "Equal", "splitValue": 0, "isActive": True},
            {"participantName": "Tomek", "participantEmail": None, "splitType": "Equal", "splitValue": 0, "isActive": True},
        ],
        "_payments": [
            (shift_months(TODAY, -3), 52.00, "PLN", None, None, False, None, "Poprzednia cena" if is_pl else "Previous tier price"),
            (shift_months(TODAY, -2), 52.00, "PLN", None, None, False, None, None),
            (shift_months(TODAY, -1), 60.00, "PLN", None, None, False, None, "Podwyżka planu" if is_pl else "Plan price increase"),
            (TODAY - datetime.timedelta(days=2), 60.00, "PLN", None, None, False, None, None),
        ],
        "_mark_first_settlement_paid": True,
    },
    {
        "name": "Spotify Duo",
        "catalogSlug": "spotify",
        "icon": "spotify",
        "categoryId": c_stream,
        "paymentMethodId": pm_revolut,
        "status": "Active",
        "amount": 29.99,
        "currency": "PLN",
        "intervalUnit": "Month",
        "intervalCount": 1,
        "billingAnchorDate": iso(TODAY + datetime.timedelta(days=4)),
        "notifyDaysBefore": 2,
        "cancelUrl": "https://www.spotify.com/account/subscription/",
        "notes": "Muzyka z Anną" if is_pl else "Shared music plan with Anna",
        "_shares": [
            {"participantName": "Anna", "participantEmail": FRIEND_EMAIL, "splitType": "Equal", "splitValue": 0, "isActive": True},
        ],
        "_payments": [
            (shift_months(TODAY, -2), 29.99, "PLN", None, None, False, None, None),
            (shift_months(TODAY, -1), 29.99, "PLN", None, None, False, None, None),
        ],
    },
    {
        "name": "ChatGPT Plus",
        "catalogSlug": "chatgpt",
        "icon": "openai",
        "categoryId": c_cloud,
        "paymentMethodId": pm_revolut,
        "status": "Active",
        "amount": 20.00,
        "currency": "USD",
        "intervalUnit": "Month",
        "intervalCount": 1,
        "billingAnchorDate": iso(TODAY + datetime.timedelta(days=6)),
        "notifyDaysBefore": 3,
        "cancelUrl": "https://chatgpt.com/#settings/Subscription",
        "notes": "Rozliczane w USD przez Revolut" if is_pl else "Billed in USD via Revolut",
        "auditIntervalMonths": 3,
        "_payments": [
            (shift_months(TODAY, -2), 20.00, "USD", 81.40 if CURRENCY == "PLN" else 18.90, None, False, None, "Faktyczne obciążenie karty" if is_pl else "Actual card charge"),
            (shift_months(TODAY, -1), 20.00, "USD", 82.95 if CURRENCY == "PLN" else 19.20, None, False, None, "Spread bankowy" if is_pl else "Bank FX spread"),
        ],
    },
    {
        "name": "CityFit Gym" if not is_pl else "Siłownia CityFit",
        "categoryId": c_health,
        "paymentMethodId": pm_bank,
        "status": "Active",
        "amount": 149.00,
        "currency": CURRENCY,
        "intervalUnit": "Month",
        "intervalCount": 1,
        "billingAnchorDate": iso(TODAY + datetime.timedelta(days=10)),
        "notifyDaysBefore": 5,
        "notes": "Umowa roczna z okresem wypowiedzenia" if is_pl else "Annual contract with notice period",
        "contractEndDate": iso(TODAY + datetime.timedelta(days=34)),
        "noticePeriodDays": 20,
        "autoRenewMonths": 12,
        "_payments": [
            (shift_months(TODAY, -2), 149.00, CURRENCY, None, None, False, None, None),
            (shift_months(TODAY, -1), 149.00, CURRENCY, None, None, False, None, None),
        ],
    },
]

if PROFILE != "minimal" and PROFILE != "min":
    sub_defs.extend([
        {
            "name": "iCloud+ 2TB",
            "catalogSlug": "icloud",
            "icon": "icloud",
            "categoryId": c_cloud,
            "paymentMethodId": pm_card,
            "status": "Active",
            "amount": 49.99,
            "currency": "PLN",
            "intervalUnit": "Month",
            "intervalCount": 1,
            "billingAnchorDate": iso(TODAY + datetime.timedelta(days=2)),
            "notifyDaysBefore": 2,
            "notes": "Backup zdjęć i urządzeń" if is_pl else "Photos & device backup",
            "_payments": [
                (shift_months(TODAY, -1), 49.99, "PLN", None, None, False, None, None),
            ],
        },
        {
            "name": "Hetzner Cloud",
            "catalogSlug": "hetzner",
            "icon": "hetzner",
            "categoryId": c_cloud,
            "paymentMethodId": pm_paypal,
            "status": "Active",
            "amount": 11.90,
            "currency": "EUR",
            "intervalUnit": "Month",
            "intervalCount": 1,
            "billingAnchorDate": iso(TODAY + datetime.timedelta(days=5)),
            "notifyDaysBefore": 3,
            "notes": "VPS self-hosting (Recura)" if is_pl else "Self-hosting VPS",
            "_payments": [
                (shift_months(TODAY, -2), 11.90, "EUR", 51.00 if CURRENCY == "PLN" else 11.90, None, False, None, None),
                (shift_months(TODAY, -1), 11.90, "EUR", 51.20 if CURRENCY == "PLN" else 11.90, None, True, 15.00 if CURRENCY == "PLN" else 3.50, "Częściowy zwrot (SLA credit)" if is_pl else "Partial SLA refund"),
            ],
        },
        {
            "name": "Notion Plus",
            "catalogSlug": "notion",
            "icon": "notion",
            "categoryId": c_prod,
            "paymentMethodId": pm_revolut,
            "status": "Active",
            "amount": 10.00,
            "currency": "USD",
            "intervalUnit": "Month",
            "intervalCount": 1,
            "billingAnchorDate": iso(TODAY + datetime.timedelta(days=14)),
            "notifyDaysBefore": 3,
            "isUnderReview": True,
            "auditIntervalMonths": 3,
            "notes": "Sprawdzić czy nie przenieść do darmowego planu" if is_pl else "Check if free tier is enough",
            "_payments": [
                (shift_months(TODAY, -1), 10.00, "USD", 40.50 if CURRENCY == "PLN" else 9.30, None, False, None, None),
            ],
        },
        {
            "name": "Disney+ Promo",
            "catalogSlug": "disney-plus",
            "icon": "disneyplus",
            "categoryId": c_stream,
            "paymentMethodId": pm_card,
            "status": "Active",
            "amount": 49.99,
            "promoAmount": 19.99,
            "promoEndsOn": iso(TODAY + datetime.timedelta(days=40)),
            "currency": "PLN",
            "intervalUnit": "Month",
            "intervalCount": 1,
            "billingAnchorDate": iso(TODAY + datetime.timedelta(days=12)),
            "notifyDaysBefore": 5,
            "notes": "Promocja powitalna 3 miesiące" if is_pl else "3-month intro promo",
        },
        {
            "name": "Apple TV+ Trial",
            "catalogSlug": "apple-tv-plus",
            "icon": "appletv",
            "categoryId": c_stream,
            "paymentMethodId": pm_card,
            "status": "Trial",
            "amount": 34.99,
            "currency": "PLN",
            "intervalUnit": "Month",
            "intervalCount": 1,
            "billingAnchorDate": iso(TODAY + datetime.timedelta(days=4)),
            "trialEndDate": iso(TODAY + datetime.timedelta(days=4)),
            "notifyDaysBefore": 3,
            "notes": "Anulować przed końcem okresu próbnego" if is_pl else "Cancel before trial converts",
        },
        {
            "name": "Adobe Creative Cloud",
            "catalogSlug": "adobe-creative-cloud",
            "icon": "adobe",
            "categoryId": c_prod,
            "paymentMethodId": pm_card,
            "status": "Cancelled",
            "amount": 119.00,
            "currency": CURRENCY,
            "intervalUnit": "Month",
            "intervalCount": 1,
            "billingAnchorDate": iso(shift_months(TODAY, -5)),
            "notifyDaysBefore": 3,
            "notes": "Anulowana — oszczędność w Wrapped" if is_pl else "Cancelled — tracked in Wrapped savings",
            "_payments": [
                (shift_months(TODAY, -3), 119.00, CURRENCY, None, None, False, None, None),
                (shift_months(TODAY, -2), 119.00, CURRENCY, None, None, False, None, None),
            ],
        },
        {
            "name": "Domena + DNS (roczna)" if is_pl else "Domain & DNS (Annual)",
            "categoryId": c_home,
            "paymentMethodId": pm_bank,
            "status": "Active",
            "amount": 180.00,
            "currency": CURRENCY,
            "intervalUnit": "Year",
            "intervalCount": 1,
            "billingAnchorDate": iso(TODAY + datetime.timedelta(days=24)),
            "notifyDaysBefore": 14,
            "notes": "Odnowienie roczne domeny" if is_pl else "Annual domain renewal",
        },
    ])

created_subs = 0
created_payments = 0
skipped_features = []

for spec in sub_defs:
    shares = spec.pop("_shares", None)
    payments = spec.pop("_payments", None)
    mark_first_paid = spec.pop("_mark_first_settlement_paid", False)

    existing = subs_by_name.get(spec["name"].lower())
    if existing:
        sub_id = existing["id"]
    else:
        st, created = api("POST", "/api/v1/subscriptions", spec, token=token)
        if st not in (200, 201):
            raise RuntimeError(f"Subscription '{spec['name']}' failed: {st} {created}")
        sub_id = created["id"]
        created_subs += 1

    # Cost splitting (graceful 404 if running against older branch without Section 1)
    if shares:
        st, _ = api("PUT", f"/api/v1/subscriptions/{sub_id}/shares", {"shares": shares}, token=token)
        if st == 404 and "shares" not in skipped_features:
            skipped_features.append("shares")

    # Historical payment records + overrides/refunds
    if payments:
        first_settlement_marked = False
        for (bdate, amt_orig, curr_orig, amt_base, fx_rate, is_ref, ref_amt, note) in payments:
            pay_body = {
                "subscriptionId": sub_id,
                "billingDate": iso(bdate),
                "amountOriginal": amt_orig,
                "currencyOriginal": curr_orig,
                "notes": note,
            }
            if amt_base is not None:
                pay_body["amountBase"] = amt_base
            if fx_rate is not None:
                pay_body["exchangeRateUsed"] = fx_rate

            st, pay_res = api("POST", "/api/v1/payment-records", pay_body, token=token)
            if st == 404:
                if "manual-payments" not in skipped_features:
                    skipped_features.append("manual-payments")
                break
            if st == 409:
                continue  # Already seeded
            if st in (200, 201):
                created_payments += 1
                if is_ref:
                    api("PUT", f"/api/v1/payment-records/{pay_res['id']}", {
                        "amountBase": amt_base if amt_base is not None else pay_res["amountBase"],
                        "isRefunded": True,
                        "refundedAmountBase": ref_amt,
                        "notes": note,
                    }, token=token)
                if mark_first_paid and not first_settlement_marked and pay_res.get("settlements"):
                    first_sett = pay_res["settlements"][0]
                    api("PATCH", f"/api/v1/settlements/{first_sett['id']}", {"isPaid": True}, token=token)
                    first_settlement_marked = True

# 5. Monthly budgets (overall + categories)
st, _ = api("PUT", "/api/v1/budgets", {
    "overallMonthlyLimit": 420.00 if CURRENCY == "PLN" else 120.00,
    "categoryLimits": [
        {"categoryId": c_stream, "monthlyBudgetLimit": 120.00 if CURRENCY == "PLN" else 35.00},
        {"categoryId": c_cloud, "monthlyBudgetLimit": 160.00 if CURRENCY == "PLN" else 45.00},
        {"categoryId": c_health, "monthlyBudgetLimit": 160.00 if CURRENCY == "PLN" else 45.00},
    ],
}, token=token)
if st == 404:
    skipped_features.append("budgets")

# 6. Enable Email notification channel when Mailpit is active (idempotent)
email_channel_enabled = False
if os.environ.get("SANDBOX_MAILPIT", "1") == "1":
    st, channels = api("GET", "/api/v1/notifications/channels", token=token)
    has_email = isinstance(channels, list) and any(c.get("type") == "Email" for c in channels)
    if not has_email:
        st_ch, _ = api("POST", "/api/v1/notifications/channels", {
            "type": "Email",
            "isEnabled": True,
            "configJson": "{}",
        }, token=token)
        email_channel_enabled = st_ch in (200, 201)
    else:
        email_channel_enabled = True

print(f"Seed complete: subscriptions_added={created_subs}, payments_added={created_payments}, demo_account_new={demo_created}, friend_account_new={friend_created}, email_channel={email_channel_enabled}")
if skipped_features:
    print(f"Note: skipped newer endpoints unavailable on this branch: {', '.join(skipped_features)}")
PY
}

print_summary() {
  local branch commit
  branch="$(git -C "${REPO_ROOT}" branch --show-current 2>/dev/null || echo 'detached')"
  commit="$(git -C "${REPO_ROOT}" rev-parse --short HEAD 2>/dev/null || echo 'unknown')"
  echo ""
  log_ok "Sandbox is ready!"
  echo "  URL:         http://${APP_BIND_ADDRESS}:${APP_PORT}"
  if [[ "${USE_MAILPIT}" -eq 1 ]]; then
    echo "  Mailpit UI:  http://${APP_BIND_ADDRESS}:${MAILPIT_PORT} (SMTP 127.0.0.1:${MAILPIT_SMTP_PORT})"
  fi
  echo "  Postgres:    127.0.0.1:${POSTGRES_PORT} (db=${POSTGRES_DB}, user=${POSTGRES_USER}, pass=${POSTGRES_PASSWORD})"
  echo "  Project:     ${PROJECT}"
  echo "  Code:        ${branch} @ ${commit}"
  echo "  Admin demo:  ${DEMO_EMAIL} / ${DEMO_PASSWORD}"
  echo "  Friend demo: anna@recura.local / ${DEMO_PASSWORD}"
  echo ""
  echo "  Update to new code (keeps DB): ./scripts/sandbox.sh update"
  echo "  Reset with fresh demo data:    ./scripts/sandbox.sh reset"
  echo "  Stop & remove everything:      ./scripts/sandbox.sh down --clean"
}

cmd_up() {
  require_cmd docker
  require_cmd curl

  if [[ "${FRESH}" -eq 1 ]]; then
    log_warn "Removing existing sandbox containers and DB volume (--fresh)..."
    compose down -v --remove-orphans || true
  fi

  if [[ "${NO_CACHE}" -eq 1 ]]; then
    log_info "Building Recura image (--no-cache)..."
    compose build --no-cache recura
  fi

  if [[ "${APP_BIND_ADDRESS}" == "0.0.0.0" || "${APP_BIND_ADDRESS}" == "::" ]]; then
    log_warn "Binding to ${APP_BIND_ADDRESS} exposes default-credential sandbox Recura (and unauthenticated Mailpit UI if enabled) to the network."
    log_warn "PUBLIC_BASE_URL is set to $(sandbox_public_base_url) (override with SANDBOX_PUBLIC_BASE_URL for reachable links)."
  fi

  log_info "Starting sandbox '${PROJECT}' on ${APP_BIND_ADDRESS}:${APP_PORT} (Postgres :${POSTGRES_PORT})..."
  compose up -d --build --wait
  wait_for_health

  if [[ "${NO_SEED}" -eq 0 ]]; then
    run_seed
  else
    log_info "Skipping seed (--no-seed)."
  fi

  print_summary
}

cmd_update() {
  require_cmd docker
  require_cmd curl

  if [[ "${DO_PULL}" -eq 1 ]]; then
    log_info "Pulling latest git changes (--ff-only)..."
    git -C "${REPO_ROOT}" pull --ff-only
  fi

  log_info "Rebuilding Recura container from current code (keeping PostgreSQL volume & data)..."
  if [[ "${NO_CACHE}" -eq 1 ]]; then
    compose build --no-cache recura
  else
    compose build recura
  fi

  compose up -d --wait
  wait_for_health

  if [[ "${RESEED}" -eq 1 ]]; then
    run_seed
  fi

  log_ok "Sandbox updated to latest code with all existing data preserved!"
  print_summary
}

cmd_seed() {
  require_cmd curl
  wait_for_health
  run_seed
  print_summary
}

cmd_reset() {
  FRESH=1
  NO_SEED=0
  cmd_up
}

cmd_down() {
  require_cmd docker
  if [[ "${CLEAN_VOLUMES}" -eq 1 ]]; then
    log_warn "Stopping sandbox '${PROJECT}' and removing database volume..."
    compose down -v --remove-orphans
    log_ok "Sandbox stopped and cleaned."
  else
    log_info "Stopping sandbox '${PROJECT}' (preserving database volume)..."
    compose down --remove-orphans
    log_ok "Sandbox stopped. Data preserved; resume with './scripts/sandbox.sh up --no-seed'."
  fi
}

cmd_status() {
  require_cmd docker
  local branch commit
  branch="$(git -C "${REPO_ROOT}" branch --show-current 2>/dev/null || echo 'detached')"
  commit="$(git -C "${REPO_ROOT}" rev-parse --short HEAD 2>/dev/null || echo 'unknown')"
  echo "Project: ${PROJECT} | Code: ${branch} @ ${commit} | URL: http://${APP_BIND_ADDRESS}:${APP_PORT}"
  compose ps
  if curl -fsS "$(base_url)/api/v1/health" >/dev/null 2>&1; then
    log_ok "API health: healthy ($(base_url)/api/v1/health)"
  else
    log_warn "API health: not reachable at $(base_url)/api/v1/health"
  fi
}

cmd_logs() {
  require_cmd docker
  local args=(logs --tail 100)
  if [[ "${FOLLOW_LOGS}" -eq 1 ]]; then
    args+=(-f)
  fi
  if [[ -n "${LOG_SERVICE}" ]]; then
    args+=("${LOG_SERVICE}")
  fi
  compose "${args[@]}"
}

# Parse command + options
if [[ $# -lt 1 ]]; then
  usage
  exit 1
fi

COMMAND="$1"
shift

while [[ $# -gt 0 ]]; do
  case "$1" in
    -p|--port)        require_arg "$#" "$1"; APP_PORT="$2"; shift 2 ;;
    --bind)           require_arg "$#" "$1"; APP_BIND_ADDRESS="$2"; shift 2 ;;
    --pg-port)        require_arg "$#" "$1"; POSTGRES_PORT="$2"; shift 2 ;;
    --mailpit-port)   require_arg "$#" "$1"; MAILPIT_PORT="$2"; shift 2 ;;
    --smtp-port)      require_arg "$#" "$1"; MAILPIT_SMTP_PORT="$2"; shift 2 ;;
    --no-mailpit)     USE_MAILPIT=0; shift ;;
    --project)        require_arg "$#" "$1"; PROJECT="$2"; shift 2 ;;
    --profile)        require_arg "$#" "$1"; PROFILE="$2"; shift 2 ;;
    --locale)         require_arg "$#" "$1"; LOCALE="$2"; shift 2 ;;
    --currency)       require_arg "$#" "$1"; CURRENCY="$2"; shift 2 ;;
    --email)          require_arg "$#" "$1"; DEMO_EMAIL="$2"; shift 2 ;;
    --password)       require_arg "$#" "$1"; DEMO_PASSWORD="$2"; shift 2 ;;
    --no-seed)        NO_SEED=1; shift ;;
    --fresh)          FRESH=1; shift ;;
    --pull)           DO_PULL=1; shift ;;
    --no-cache)       NO_CACHE=1; shift ;;
    --reseed)         RESEED=1; shift ;;
    -v|--clean)       CLEAN_VOLUMES=1; shift ;;
    -f|--follow)      FOLLOW_LOGS=1; shift ;;
    -h|--help)        usage; exit 0 ;;
    recura|postgres|mailpit) LOG_SERVICE="$1"; shift ;;
    *)
      log_err "Unknown option: $1"
      usage
      exit 1
      ;;
  esac
done

case "${COMMAND}" in
  up)     cmd_up ;;
  update) cmd_update ;;
  seed)   cmd_seed ;;
  reset)  cmd_reset ;;
  down)   cmd_down ;;
  status) cmd_status ;;
  logs)   cmd_logs ;;
  help|-h|--help) usage ;;
  *)
    log_err "Unknown command: ${COMMAND}"
    usage
    exit 1
    ;;
esac

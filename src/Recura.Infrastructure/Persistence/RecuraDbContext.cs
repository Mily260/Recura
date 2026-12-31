using Microsoft.EntityFrameworkCore;
using Recura.Domain.ExchangeRates;
using Recura.Domain.Notifications;
using Recura.Domain.Payments;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;
using Recura.Domain.Workers;

namespace Recura.Infrastructure.Persistence;

public sealed class RecuraDbContext(DbContextOptions<RecuraDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();
    public DbSet<OidcProvider> OidcProviders => Set<OidcProvider>();
    public DbSet<UserExternalLogin> UserExternalLogins => Set<UserExternalLogin>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionShare> SubscriptionShares => Set<SubscriptionShare>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<PaymentRecord> PaymentRecords => Set<PaymentRecord>();
    public DbSet<ShareSettlement> ShareSettlements => Set<ShareSettlement>();
    public DbSet<NotificationChannel> NotificationChannels => Set<NotificationChannel>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<WorkerRun> WorkerRuns => Set<WorkerRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(u => u.Id);

            entity.Property(u => u.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(u => u.Email)
                .HasColumnName("email")
                .HasMaxLength(255)
                .IsRequired();

            entity.HasIndex(u => u.Email)
                .IsUnique()
                .HasDatabaseName("ix_users_email");

            entity.Property(u => u.PasswordHash)
                .HasColumnName("password_hash")
                .HasColumnType("text");

            entity.Property(u => u.IsAdmin)
                .HasColumnName("is_admin")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(u => u.BaseCurrency)
                .HasColumnName("base_currency")
                .HasColumnType("char(3)")
                .HasMaxLength(3)
                .HasDefaultValue("PLN")
                .IsRequired();

            entity.Property(u => u.Timezone)
                .HasColumnName("timezone")
                .HasMaxLength(64)
                .HasDefaultValue("UTC")
                .IsRequired();

            entity.Property(u => u.Locale)
                .HasColumnName("locale")
                .HasMaxLength(10)
                .HasDefaultValue("en")
                .IsRequired();

            entity.Property(u => u.NotifyTimeLocal)
                .HasColumnName("notify_time_local")
                .HasColumnType("time")
                .HasDefaultValue(new TimeOnly(9, 0))
                .IsRequired();

            entity.Property(u => u.MonthlySummaryEnabled)
                .HasColumnName("monthly_summary_enabled")
                .HasDefaultValue(true)
                .IsRequired();

            entity.Property(u => u.YearlySummaryEnabled)
                .HasColumnName("yearly_summary_enabled")
                .HasDefaultValue(true)
                .IsRequired();

            entity.Property(u => u.MonthlyBudgetLimit)
                .HasColumnName("monthly_budget_limit")
                .HasColumnType("numeric(12,2)");

            entity.Property(u => u.CalendarFeedTokenHash)
                .HasColumnName("calendar_feed_token_hash")
                .HasMaxLength(255);

            entity.HasIndex(u => u.CalendarFeedTokenHash)
                .IsUnique()
                .HasDatabaseName("ix_users_calendar_feed_token_hash");

            entity.Property(u => u.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(u => u.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("refresh_tokens");
            entity.HasKey(rt => rt.Id);

            entity.Property(rt => rt.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(rt => rt.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.HasIndex(rt => rt.UserId)
                .HasDatabaseName("ix_refresh_tokens_user_id");

            entity.Property(rt => rt.TokenHash)
                .HasColumnName("token_hash")
                .HasMaxLength(255)
                .IsRequired();

            entity.HasIndex(rt => rt.TokenHash)
                .IsUnique()
                .HasDatabaseName("ix_refresh_tokens_token_hash");

            entity.Property(rt => rt.DeviceName)
                .HasColumnName("device_name")
                .HasMaxLength(100);

            entity.Property(rt => rt.ExpiresAt)
                .HasColumnName("expires_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(rt => rt.RevokedAt)
                .HasColumnName("revoked_at")
                .HasColumnType("timestamp with time zone");

            entity.Property(rt => rt.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.HasOne(rt => rt.User)
                .WithMany(u => u.RefreshTokens)
                .HasForeignKey(rt => rt.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PasswordResetToken>(entity =>
        {
            entity.ToTable("password_reset_tokens");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(t => t.UserId).HasColumnName("user_id").IsRequired();
            entity.HasIndex(t => t.UserId).HasDatabaseName("ix_password_reset_tokens_user_id");
            entity.Property(t => t.TokenHash).HasColumnName("token_hash").HasMaxLength(255).IsRequired();
            entity.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("ix_password_reset_tokens_token_hash");
            entity.Property(t => t.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(t => t.UsedAt).HasColumnName("used_at").HasColumnType("timestamp with time zone");
            entity.Property(t => t.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ApiToken>(entity =>
        {
            entity.ToTable("api_tokens");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(t => t.UserId).HasColumnName("user_id").IsRequired();
            entity.HasIndex(t => t.UserId).HasDatabaseName("ix_api_tokens_user_id");
            entity.Property(t => t.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            entity.Property(t => t.TokenPrefix).HasColumnName("token_prefix").HasMaxLength(20).IsRequired();
            entity.Property(t => t.TokenHash).HasColumnName("token_hash").HasMaxLength(255).IsRequired();
            entity.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("ix_api_tokens_token_hash");
            entity.Property(t => t.Scope).HasColumnName("scope").HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(t => t.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamp with time zone");
            entity.Property(t => t.LastUsedAt).HasColumnName("last_used_at").HasColumnType("timestamp with time zone");
            entity.Property(t => t.RevokedAt).HasColumnName("revoked_at").HasColumnType("timestamp with time zone");
            entity.Property(t => t.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OidcProvider>(entity =>
        {
            entity.ToTable("oidc_providers");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(p => p.Slug).HasColumnName("slug").HasMaxLength(64).IsRequired();
            entity.HasIndex(p => p.Slug).IsUnique().HasDatabaseName("ix_oidc_providers_slug");
            entity.Property(p => p.DisplayName).HasColumnName("display_name").HasMaxLength(100).IsRequired();
            entity.Property(p => p.Issuer).HasColumnName("issuer").HasMaxLength(500).IsRequired();
            entity.Property(p => p.ClientId).HasColumnName("client_id").HasMaxLength(255).IsRequired();
            entity.Property(p => p.ClientSecretEncrypted).HasColumnName("client_secret_encrypted").HasColumnType("text");
            entity.Property(p => p.Scopes).HasColumnName("scopes").HasMaxLength(255).HasDefaultValue("openid profile email").IsRequired();
            entity.Property(p => p.IsEnabled).HasColumnName("is_enabled").HasDefaultValue(true).IsRequired();
            entity.Property(p => p.AutoRegister).HasColumnName("auto_register").HasDefaultValue(true).IsRequired();
            entity.Property(p => p.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(p => p.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        });

        modelBuilder.Entity<UserExternalLogin>(entity =>
        {
            entity.ToTable("user_external_logins");
            entity.HasKey(l => l.Id);
            entity.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(l => l.UserId).HasColumnName("user_id").IsRequired();
            entity.HasIndex(l => l.UserId).HasDatabaseName("ix_user_external_logins_user_id");
            entity.Property(l => l.ProviderId).HasColumnName("provider_id").IsRequired();
            entity.Property(l => l.Subject).HasColumnName("subject").HasMaxLength(255).IsRequired();
            entity.HasIndex(l => new { l.ProviderId, l.Subject }).IsUnique().HasDatabaseName("ix_user_external_logins_provider_subject");
            entity.Property(l => l.Email).HasColumnName("email").HasMaxLength(255);
            entity.Property(l => l.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasOne(l => l.User)
                .WithMany()
                .HasForeignKey(l => l.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(l => l.Provider)
                .WithMany()
                .HasForeignKey(l => l.ProviderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.ToTable("categories");
            entity.HasKey(c => c.Id);

            entity.Property(c => c.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(c => c.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.HasIndex(c => c.UserId)
                .HasDatabaseName("ix_categories_user_id");

            entity.Property(c => c.Name)
                .HasColumnName("name")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(c => c.ColorHex)
                .HasColumnName("color_hex")
                .HasColumnType("char(7)")
                .HasMaxLength(7)
                .IsRequired();

            entity.Property(c => c.Icon)
                .HasColumnName("icon")
                .HasMaxLength(50);

            entity.Property(c => c.MonthlyBudgetLimit)
                .HasColumnName("monthly_budget_limit")
                .HasColumnType("numeric(12,2)");

            entity.Property(c => c.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(c => c.DeletedAt)
                .HasColumnName("deleted_at")
                .HasColumnType("timestamp with time zone");

            entity.HasOne(c => c.User)
                .WithMany(u => u.Categories)
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PaymentMethod>(entity =>
        {
            entity.ToTable("payment_methods");
            entity.HasKey(pm => pm.Id);

            entity.Property(pm => pm.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(pm => pm.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.HasIndex(pm => pm.UserId)
                .HasDatabaseName("ix_payment_methods_user_id");

            entity.Property(pm => pm.Name)
                .HasColumnName("name")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(pm => pm.Type)
                .HasColumnName("type")
                .HasConversion<string>()
                .HasMaxLength(30)
                .IsRequired();

            entity.Property(pm => pm.ExpiryMonth)
                .HasColumnName("expiry_month")
                .HasColumnType("smallint");

            entity.Property(pm => pm.ExpiryYear)
                .HasColumnName("expiry_year")
                .HasColumnType("smallint");

            entity.Property(pm => pm.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(pm => pm.DeletedAt)
                .HasColumnName("deleted_at")
                .HasColumnType("timestamp with time zone");

            entity.HasOne(pm => pm.User)
                .WithMany(u => u.PaymentMethods)
                .HasForeignKey(pm => pm.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Subscription>(entity =>
        {
            entity.ToTable("subscriptions", table =>
                table.HasCheckConstraint("ck_subscriptions_interval_count_positive", "interval_count > 0"));

            entity.HasKey(s => s.Id);

            entity.Property(s => s.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(s => s.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.HasIndex(s => s.UserId)
                .HasDatabaseName("ix_subscriptions_user_id");

            entity.Property(s => s.CategoryId)
                .HasColumnName("category_id");

            entity.HasIndex(s => s.CategoryId)
                .HasDatabaseName("ix_subscriptions_category_id");

            entity.Property(s => s.PaymentMethodId)
                .HasColumnName("payment_method_id");

            entity.HasIndex(s => s.PaymentMethodId)
                .HasDatabaseName("ix_subscriptions_payment_method_id");

            entity.Property(s => s.CatalogSlug)
                .HasColumnName("catalog_slug")
                .HasMaxLength(100);

            entity.Property(s => s.Name)
                .HasColumnName("name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(s => s.Notes)
                .HasColumnName("notes")
                .HasColumnType("text");

            entity.Property(s => s.Icon)
                .HasColumnName("icon")
                .HasMaxLength(255);

            entity.Property(s => s.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(s => s.Amount)
                .HasColumnName("amount")
                .HasColumnType("numeric(12,2)")
                .IsRequired();

            entity.Property(s => s.PromoAmount)
                .HasColumnName("promo_amount")
                .HasColumnType("numeric(12,2)");

            entity.Property(s => s.PromoEndsOn)
                .HasColumnName("promo_ends_on")
                .HasColumnType("date");

            entity.Property(s => s.Currency)
                .HasColumnName("currency")
                .HasColumnType("char(3)")
                .HasMaxLength(3)
                .IsRequired();

            entity.Property(s => s.IntervalUnit)
                .HasColumnName("interval_unit")
                .HasConversion<string>()
                .HasMaxLength(10)
                .IsRequired();

            entity.Property(s => s.IntervalCount)
                .HasColumnName("interval_count")
                .IsRequired();

            entity.Property(s => s.BillingAnchorDate)
                .HasColumnName("billing_anchor_date")
                .HasColumnType("date")
                .IsRequired();

            entity.Property(s => s.NextBillingDate)
                .HasColumnName("next_billing_date")
                .HasColumnType("date")
                .IsRequired();

            entity.Property(s => s.TrialEndDate)
                .HasColumnName("trial_end_date")
                .HasColumnType("date");

            entity.Property(s => s.NotifyDaysBefore)
                .HasColumnName("notify_days_before")
                .HasDefaultValue(3)
                .IsRequired();

            entity.Property(s => s.CancelUrl)
                .HasColumnName("cancel_url")
                .HasMaxLength(500);

            entity.Property(s => s.IsUnderReview)
                .HasColumnName("is_under_review")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(s => s.AuditIntervalMonths)
                .HasColumnName("audit_interval_months");

            entity.Property(s => s.LastAuditedAt)
                .HasColumnName("last_audited_at")
                .HasColumnType("timestamp with time zone");

            entity.Property(s => s.NextAuditDate)
                .HasColumnName("next_audit_date")
                .HasColumnType("date");

            entity.Property(s => s.CancelledAt)
                .HasColumnName("cancelled_at")
                .HasColumnType("timestamp with time zone");

            entity.Property(s => s.ContractEndDate)
                .HasColumnName("contract_end_date")
                .HasColumnType("date");

            entity.Property(s => s.NoticePeriodDays)
                .HasColumnName("notice_period_days");

            entity.Property(s => s.AutoRenewMonths)
                .HasColumnName("auto_renew_months");

            entity.Property(s => s.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(s => s.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(s => s.DeletedAt)
                .HasColumnName("deleted_at")
                .HasColumnType("timestamp with time zone");

            entity.HasOne(s => s.User)
                .WithMany(u => u.Subscriptions)
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(s => s.Category)
                .WithMany(c => c.Subscriptions)
                .HasForeignKey(s => s.CategoryId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(s => s.PaymentMethod)
                .WithMany(pm => pm.Subscriptions)
                .HasForeignKey(s => s.PaymentMethodId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ExchangeRate>(entity =>
        {
            entity.ToTable("exchange_rates");
            entity.HasKey(er => new { er.BaseCurrency, er.TargetCurrency, er.RateDate });

            entity.Property(er => er.BaseCurrency)
                .HasColumnName("base_currency")
                .HasColumnType("char(3)")
                .HasMaxLength(3)
                .IsRequired();

            entity.Property(er => er.TargetCurrency)
                .HasColumnName("target_currency")
                .HasColumnType("char(3)")
                .HasMaxLength(3)
                .IsRequired();

            entity.Property(er => er.RateDate)
                .HasColumnName("rate_date")
                .HasColumnType("date")
                .IsRequired();

            entity.Property(er => er.Rate)
                .HasColumnName("rate")
                .HasColumnType("numeric(12,6)")
                .IsRequired();

            entity.Property(er => er.FetchedAt)
                .HasColumnName("fetched_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.HasIndex(er => new { er.BaseCurrency, er.RateDate })
                .IsDescending(false, true)
                .HasDatabaseName("ix_exchange_rates_base_rate_date");
        });

        modelBuilder.Entity<PaymentRecord>(entity =>
        {
            entity.ToTable("payment_records");
            entity.HasKey(pr => pr.Id);

            entity.Property(pr => pr.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(pr => pr.SubscriptionId)
                .HasColumnName("subscription_id")
                .IsRequired();

            entity.Property(pr => pr.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.Property(pr => pr.BillingDate)
                .HasColumnName("billing_date")
                .HasColumnType("date")
                .IsRequired();

            entity.Property(pr => pr.AmountOriginal)
                .HasColumnName("amount_original")
                .HasColumnType("numeric(12,2)")
                .IsRequired();

            entity.Property(pr => pr.CurrencyOriginal)
                .HasColumnName("currency_original")
                .HasColumnType("char(3)")
                .HasMaxLength(3)
                .IsRequired();

            entity.Property(pr => pr.ExchangeRateUsed)
                .HasColumnName("exchange_rate_used")
                .HasColumnType("numeric(12,6)")
                .IsRequired();

            entity.Property(pr => pr.AmountBase)
                .HasColumnName("amount_base")
                .HasColumnType("numeric(12,2)")
                .IsRequired();

            entity.Property(pr => pr.CurrencyBase)
                .HasColumnName("currency_base")
                .HasColumnType("char(3)")
                .HasMaxLength(3)
                .IsRequired();

            entity.Property(pr => pr.IsManualOverride)
                .HasColumnName("is_manual_override")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(pr => pr.IsManualEntry)
                .HasColumnName("is_manual_entry")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(pr => pr.IsRefunded)
                .HasColumnName("is_refunded")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(pr => pr.RefundedAmountBase)
                .HasColumnName("refunded_amount_base")
                .HasColumnType("numeric(12,2)");

            entity.Property(pr => pr.Notes)
                .HasColumnName("notes")
                .HasColumnType("text");

            entity.Property(pr => pr.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(pr => pr.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.HasIndex(pr => new { pr.SubscriptionId, pr.BillingDate })
                .IsUnique()
                .HasDatabaseName("ix_payment_records_subscription_billing_date");

            entity.HasIndex(pr => new { pr.UserId, pr.BillingDate })
                .HasDatabaseName("ix_payment_records_user_billing_date");

            entity.HasOne(pr => pr.Subscription)
                .WithMany(s => s.PaymentRecords)
                .HasForeignKey(pr => pr.SubscriptionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(pr => pr.User)
                .WithMany(u => u.PaymentRecords)
                .HasForeignKey(pr => pr.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NotificationChannel>(entity =>
        {
            entity.ToTable("notification_channels");
            entity.HasKey(nc => nc.Id);

            entity.Property(nc => nc.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(nc => nc.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.HasIndex(nc => nc.UserId)
                .HasDatabaseName("ix_notification_channels_user_id");

            entity.Property(nc => nc.Type)
                .HasColumnName("type")
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(nc => nc.IsEnabled)
                .HasColumnName("is_enabled")
                .IsRequired();

            entity.Property(nc => nc.ConfigJson)
                .HasColumnName("config_json")
                .HasColumnType("jsonb")
                .IsRequired();

            entity.Property(nc => nc.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(nc => nc.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.HasOne(nc => nc.User)
                .WithMany(u => u.NotificationChannels)
                .HasForeignKey(nc => nc.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NotificationLog>(entity =>
        {
            entity.ToTable("notification_logs");
            entity.HasKey(nl => nl.Id);

            entity.Property(nl => nl.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(nl => nl.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.HasIndex(nl => new { nl.UserId, nl.SentAt })
                .HasDatabaseName("ix_notification_logs_user_sent_at");

            entity.HasIndex(nl => new { nl.Status, nl.SentAt })
                .HasDatabaseName("ix_notification_logs_status_sent_at");

            entity.Property(nl => nl.SubscriptionId)
                .HasColumnName("subscription_id");

            entity.Property(nl => nl.PaymentMethodId)
                .HasColumnName("payment_method_id");

            entity.Property(nl => nl.ChannelType)
                .HasColumnName("channel_type")
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(nl => nl.TargetDate)
                .HasColumnName("target_date")
                .HasColumnType("date")
                .IsRequired();

            entity.Property(nl => nl.NotificationKind)
                .HasColumnName("notification_kind")
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(nl => nl.SentAt)
                .HasColumnName("sent_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(nl => nl.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(nl => nl.ErrorMessage)
                .HasColumnName("error_message")
                .HasColumnType("text");

            entity.HasIndex(nl => new { nl.SubscriptionId, nl.TargetDate, nl.NotificationKind, nl.ChannelType })
                .IsUnique()
                .HasFilter("status IN ('Pending', 'Sent') AND subscription_id IS NOT NULL")
                .HasDatabaseName("ix_notification_logs_sub_idempotency");

            entity.HasIndex(nl => new { nl.PaymentMethodId, nl.TargetDate, nl.NotificationKind, nl.ChannelType })
                .IsUnique()
                .HasFilter("status IN ('Pending', 'Sent') AND payment_method_id IS NOT NULL")
                .HasDatabaseName("ix_notification_logs_card_idempotency");

            entity.HasIndex(nl => new { nl.UserId, nl.TargetDate, nl.NotificationKind, nl.ChannelType })
                .IsUnique()
                .HasFilter("status IN ('Pending', 'Sent') AND subscription_id IS NULL AND payment_method_id IS NULL")
                .HasDatabaseName("ix_notification_logs_user_summary_idempotency");

            entity.HasOne(nl => nl.User)
                .WithMany()
                .HasForeignKey(nl => nl.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(nl => nl.Subscription)
                .WithMany()
                .HasForeignKey(nl => nl.SubscriptionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(nl => nl.PaymentMethod)
                .WithMany()
                .HasForeignKey(nl => nl.PaymentMethodId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkerRun>(entity =>
        {
            entity.ToTable("worker_runs");
            entity.HasKey(r => r.Id);

            entity.Property(r => r.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(r => r.WorkerName)
                .HasColumnName("worker_name")
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(r => r.TriggerSource)
                .HasColumnName("trigger_source")
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(r => r.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(r => r.StartedAt)
                .HasColumnName("started_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(r => r.CompletedAt)
                .HasColumnName("completed_at")
                .HasColumnType("timestamp with time zone");

            entity.Property(r => r.DurationMs)
                .HasColumnName("duration_ms");

            entity.Property(r => r.SummaryJson)
                .HasColumnName("summary_json")
                .HasColumnType("jsonb");

            entity.Property(r => r.ErrorMessage)
                .HasColumnName("error_message")
                .HasColumnType("text");

            entity.Property(r => r.TriggeredByUserId)
                .HasColumnName("triggered_by_user_id");

            entity.HasIndex(r => new { r.WorkerName, r.StartedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_worker_runs_name_started_at");

            entity.HasOne(r => r.TriggeredByUser)
                .WithMany()
                .HasForeignKey(r => r.TriggeredByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<SubscriptionShare>(entity =>
        {
            entity.ToTable("subscription_shares");
            entity.HasKey(sh => sh.Id);

            entity.Property(sh => sh.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(sh => sh.SubscriptionId)
                .HasColumnName("subscription_id")
                .IsRequired();

            entity.HasIndex(sh => sh.SubscriptionId)
                .HasDatabaseName("ix_subscription_shares_subscription_id");

            entity.Property(sh => sh.ParticipantName)
                .HasColumnName("participant_name")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(sh => sh.ParticipantEmail)
                .HasColumnName("participant_email")
                .HasMaxLength(255);

            entity.Property(sh => sh.LinkedUserId)
                .HasColumnName("linked_user_id");

            entity.HasIndex(sh => sh.LinkedUserId)
                .HasDatabaseName("ix_subscription_shares_linked_user_id");

            entity.Property(sh => sh.SplitType)
                .HasColumnName("split_type")
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(sh => sh.SplitValue)
                .HasColumnName("split_value")
                .HasColumnType("numeric(12,2)")
                .IsRequired();

            entity.Property(sh => sh.IsActive)
                .HasColumnName("is_active")
                .HasDefaultValue(true)
                .IsRequired();

            entity.Property(sh => sh.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(sh => sh.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.HasOne(sh => sh.Subscription)
                .WithMany(s => s.Shares)
                .HasForeignKey(sh => sh.SubscriptionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(sh => sh.LinkedUser)
                .WithMany()
                .HasForeignKey(sh => sh.LinkedUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ShareSettlement>(entity =>
        {
            entity.ToTable("share_settlements");
            entity.HasKey(st => st.Id);

            entity.Property(st => st.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(st => st.PaymentRecordId)
                .HasColumnName("payment_record_id")
                .IsRequired();

            entity.HasIndex(st => st.PaymentRecordId)
                .HasDatabaseName("ix_share_settlements_payment_record_id");

            entity.Property(st => st.SubscriptionShareId)
                .HasColumnName("subscription_share_id");

            entity.HasIndex(st => st.SubscriptionShareId)
                .HasDatabaseName("ix_share_settlements_subscription_share_id");

            entity.Property(st => st.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.HasIndex(st => new { st.UserId, st.IsPaid })
                .HasDatabaseName("ix_share_settlements_user_paid");

            entity.Property(st => st.ParticipantName)
                .HasColumnName("participant_name")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(st => st.AmountOriginal)
                .HasColumnName("amount_original")
                .HasColumnType("numeric(12,2)")
                .IsRequired();

            entity.Property(st => st.CurrencyOriginal)
                .HasColumnName("currency_original")
                .HasColumnType("char(3)")
                .HasMaxLength(3)
                .IsRequired();

            entity.Property(st => st.AmountBase)
                .HasColumnName("amount_base")
                .HasColumnType("numeric(12,2)")
                .IsRequired();

            entity.Property(st => st.CurrencyBase)
                .HasColumnName("currency_base")
                .HasColumnType("char(3)")
                .HasMaxLength(3)
                .IsRequired();

            entity.Property(st => st.IsPaid)
                .HasColumnName("is_paid")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(st => st.PaidAt)
                .HasColumnName("paid_at")
                .HasColumnType("timestamp with time zone");

            entity.Property(st => st.CreatedAt)
                .HasColumnName("created_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.Property(st => st.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamp with time zone")
                .IsRequired();

            entity.HasOne(st => st.PaymentRecord)
                .WithMany(pr => pr.Settlements)
                .HasForeignKey(st => st.PaymentRecordId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(st => st.SubscriptionShare)
                .WithMany()
                .HasForeignKey(st => st.SubscriptionShareId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(st => st.User)
                .WithMany()
                .HasForeignKey(st => st.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

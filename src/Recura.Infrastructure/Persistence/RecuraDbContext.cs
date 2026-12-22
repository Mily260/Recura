using Microsoft.EntityFrameworkCore;
using Recura.Domain.ExchangeRates;
using Recura.Domain.Subscriptions;
using Recura.Domain.Users;

namespace Recura.Infrastructure.Persistence;

public sealed class RecuraDbContext(DbContextOptions<RecuraDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();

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
                .HasColumnType("text")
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
        });
    }
}

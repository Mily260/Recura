using Microsoft.EntityFrameworkCore;
using Recura.Domain.Users;

namespace Recura.Infrastructure.Persistence;

public sealed class RecuraDbContext(DbContextOptions<RecuraDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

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
    }
}

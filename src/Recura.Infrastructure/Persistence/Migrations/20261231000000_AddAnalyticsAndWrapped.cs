using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recura.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddAnalyticsAndWrapped : Migration
{
    private static readonly string[] UserSummaryIdempotencyColumns =
        ["user_id", "target_date", "notification_kind", "channel_type"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "monthly_summary_enabled",
            table: "users",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "yearly_summary_enabled",
            table: "users",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<int>(
            name: "audit_interval_months",
            table: "subscriptions",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "cancelled_at",
            table: "subscriptions",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_under_review",
            table: "subscriptions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "last_audited_at",
            table: "subscriptions",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "next_audit_date",
            table: "subscriptions",
            type: "date",
            nullable: true);

        migrationBuilder.Sql(
            "UPDATE subscriptions SET cancelled_at = updated_at WHERE status = 'Cancelled' AND cancelled_at IS NULL;");

        migrationBuilder.CreateIndex(
            name: "ix_notification_logs_user_summary_idempotency",
            table: "notification_logs",
            columns: UserSummaryIdempotencyColumns,
            unique: true,
            filter: "status IN ('Pending', 'Sent') AND subscription_id IS NULL AND payment_method_id IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_notification_logs_user_summary_idempotency",
            table: "notification_logs");

        migrationBuilder.DropColumn(
            name: "monthly_summary_enabled",
            table: "users");

        migrationBuilder.DropColumn(
            name: "yearly_summary_enabled",
            table: "users");

        migrationBuilder.DropColumn(
            name: "audit_interval_months",
            table: "subscriptions");

        migrationBuilder.DropColumn(
            name: "cancelled_at",
            table: "subscriptions");

        migrationBuilder.DropColumn(
            name: "is_under_review",
            table: "subscriptions");

        migrationBuilder.DropColumn(
            name: "last_audited_at",
            table: "subscriptions");

        migrationBuilder.DropColumn(
            name: "next_audit_date",
            table: "subscriptions");
    }
}

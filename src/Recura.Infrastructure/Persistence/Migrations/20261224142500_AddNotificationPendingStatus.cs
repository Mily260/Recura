using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recura.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddNotificationPendingStatus : Migration
{
    private static readonly string[] CardIdempotencyColumns = ["payment_method_id", "target_date", "notification_kind", "channel_type"];
    private static readonly string[] SubIdempotencyColumns = ["subscription_id", "target_date", "notification_kind", "channel_type"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_notification_logs_card_idempotency",
            table: "notification_logs");

        migrationBuilder.DropIndex(
            name: "ix_notification_logs_sub_idempotency",
            table: "notification_logs");

        migrationBuilder.CreateIndex(
            name: "ix_notification_logs_card_idempotency",
            table: "notification_logs",
            columns: CardIdempotencyColumns,
            unique: true,
            filter: "status IN ('Pending', 'Sent') AND payment_method_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_notification_logs_sub_idempotency",
            table: "notification_logs",
            columns: SubIdempotencyColumns,
            unique: true,
            filter: "status IN ('Pending', 'Sent') AND subscription_id IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_notification_logs_card_idempotency",
            table: "notification_logs");

        migrationBuilder.DropIndex(
            name: "ix_notification_logs_sub_idempotency",
            table: "notification_logs");

        migrationBuilder.CreateIndex(
            name: "ix_notification_logs_card_idempotency",
            table: "notification_logs",
            columns: CardIdempotencyColumns,
            unique: true,
            filter: "status = 'Sent' AND payment_method_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_notification_logs_sub_idempotency",
            table: "notification_logs",
            columns: SubIdempotencyColumns,
            unique: true,
            filter: "status = 'Sent' AND subscription_id IS NOT NULL");
    }
}

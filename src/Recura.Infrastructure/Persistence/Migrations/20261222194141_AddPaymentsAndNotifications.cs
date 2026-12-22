using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recura.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddPaymentsAndNotifications : Migration
{
    private static readonly string[] CardIdempotencyColumns = ["payment_method_id", "target_date", "notification_kind", "channel_type"];
    private static readonly string[] SubIdempotencyColumns = ["subscription_id", "target_date", "notification_kind", "channel_type"];
    private static readonly string[] LogUserSentAtColumns = ["user_id", "sent_at"];
    private static readonly string[] PaymentSubBillingColumns = ["subscription_id", "billing_date"];
    private static readonly string[] PaymentUserBillingColumns = ["user_id", "billing_date"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "notification_channels",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                config_json = table.Column<string>(type: "jsonb", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_notification_channels", x => x.id);
                table.ForeignKey(
                    name: "FK_notification_channels_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "notification_logs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                subscription_id = table.Column<Guid>(type: "uuid", nullable: true),
                payment_method_id = table.Column<Guid>(type: "uuid", nullable: true),
                channel_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                target_date = table.Column<DateOnly>(type: "date", nullable: false),
                notification_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                error_message = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_notification_logs", x => x.id);
                table.ForeignKey(
                    name: "FK_notification_logs_payment_methods_payment_method_id",
                    column: x => x.payment_method_id,
                    principalTable: "payment_methods",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_notification_logs_subscriptions_subscription_id",
                    column: x => x.subscription_id,
                    principalTable: "subscriptions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_notification_logs_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "payment_records",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                subscription_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                billing_date = table.Column<DateOnly>(type: "date", nullable: false),
                amount_original = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                currency_original = table.Column<string>(type: "char(3)", maxLength: 3, nullable: false),
                exchange_rate_used = table.Column<decimal>(type: "numeric(12,6)", nullable: false),
                amount_base = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                currency_base = table.Column<string>(type: "char(3)", maxLength: 3, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_payment_records", x => x.id);
                table.ForeignKey(
                    name: "FK_payment_records_subscriptions_subscription_id",
                    column: x => x.subscription_id,
                    principalTable: "subscriptions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_payment_records_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_notification_channels_user_id",
            table: "notification_channels",
            column: "user_id");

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

        migrationBuilder.CreateIndex(
            name: "ix_notification_logs_user_sent_at",
            table: "notification_logs",
            columns: LogUserSentAtColumns);

        migrationBuilder.CreateIndex(
            name: "ix_payment_records_subscription_billing_date",
            table: "payment_records",
            columns: PaymentSubBillingColumns,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_payment_records_user_billing_date",
            table: "payment_records",
            columns: PaymentUserBillingColumns);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "notification_channels");

        migrationBuilder.DropTable(
            name: "notification_logs");

        migrationBuilder.DropTable(
            name: "payment_records");
    }
}

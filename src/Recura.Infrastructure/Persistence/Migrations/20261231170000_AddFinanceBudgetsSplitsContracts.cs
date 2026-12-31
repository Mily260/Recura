using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recura.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddFinanceBudgetsSplitsContracts : Migration
{
    private static readonly string[] ShareSettlementUserPaidColumns = ["user_id", "is_paid"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "monthly_budget_limit",
            table: "users",
            type: "numeric(12,2)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "monthly_budget_limit",
            table: "categories",
            type: "numeric(12,2)",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "auto_renew_months",
            table: "subscriptions",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "contract_end_date",
            table: "subscriptions",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "notice_period_days",
            table: "subscriptions",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_manual_entry",
            table: "payment_records",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_manual_override",
            table: "payment_records",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_refunded",
            table: "payment_records",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "notes",
            table: "payment_records",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "refunded_amount_base",
            table: "payment_records",
            type: "numeric(12,2)",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "updated_at",
            table: "payment_records",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), TimeSpan.Zero));

        migrationBuilder.Sql("UPDATE payment_records SET updated_at = created_at;");

        migrationBuilder.CreateTable(
            name: "subscription_shares",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                subscription_id = table.Column<Guid>(type: "uuid", nullable: false),
                participant_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                participant_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                linked_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                split_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                split_value = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_subscription_shares", x => x.id);
                table.ForeignKey(
                    name: "FK_subscription_shares_subscriptions_subscription_id",
                    column: x => x.subscription_id,
                    principalTable: "subscriptions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_subscription_shares_users_linked_user_id",
                    column: x => x.linked_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "share_settlements",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                payment_record_id = table.Column<Guid>(type: "uuid", nullable: false),
                subscription_share_id = table.Column<Guid>(type: "uuid", nullable: true),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                participant_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                amount_original = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                currency_original = table.Column<string>(type: "char(3)", maxLength: 3, nullable: false),
                amount_base = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                currency_base = table.Column<string>(type: "char(3)", maxLength: 3, nullable: false),
                is_paid = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_share_settlements", x => x.id);
                table.ForeignKey(
                    name: "FK_share_settlements_payment_records_payment_record_id",
                    column: x => x.payment_record_id,
                    principalTable: "payment_records",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_share_settlements_subscription_shares_subscription_share_id",
                    column: x => x.subscription_share_id,
                    principalTable: "subscription_shares",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_share_settlements_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_subscription_shares_linked_user_id",
            table: "subscription_shares",
            column: "linked_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_subscription_shares_subscription_id",
            table: "subscription_shares",
            column: "subscription_id");

        migrationBuilder.CreateIndex(
            name: "ix_share_settlements_payment_record_id",
            table: "share_settlements",
            column: "payment_record_id");

        migrationBuilder.CreateIndex(
            name: "ix_share_settlements_subscription_share_id",
            table: "share_settlements",
            column: "subscription_share_id");

        migrationBuilder.CreateIndex(
            name: "ix_share_settlements_user_paid",
            table: "share_settlements",
            columns: ShareSettlementUserPaidColumns);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "share_settlements");

        migrationBuilder.DropTable(
            name: "subscription_shares");

        migrationBuilder.DropColumn(
            name: "monthly_budget_limit",
            table: "users");

        migrationBuilder.DropColumn(
            name: "monthly_budget_limit",
            table: "categories");

        migrationBuilder.DropColumn(
            name: "auto_renew_months",
            table: "subscriptions");

        migrationBuilder.DropColumn(
            name: "contract_end_date",
            table: "subscriptions");

        migrationBuilder.DropColumn(
            name: "notice_period_days",
            table: "subscriptions");

        migrationBuilder.DropColumn(
            name: "is_manual_entry",
            table: "payment_records");

        migrationBuilder.DropColumn(
            name: "is_manual_override",
            table: "payment_records");

        migrationBuilder.DropColumn(
            name: "is_refunded",
            table: "payment_records");

        migrationBuilder.DropColumn(
            name: "notes",
            table: "payment_records");

        migrationBuilder.DropColumn(
            name: "refunded_amount_base",
            table: "payment_records");

        migrationBuilder.DropColumn(
            name: "updated_at",
            table: "payment_records");
    }
}

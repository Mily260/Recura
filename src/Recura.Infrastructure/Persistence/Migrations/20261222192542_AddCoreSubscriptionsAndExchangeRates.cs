using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recura.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddCoreSubscriptionsAndExchangeRates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "categories",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                color_hex = table.Column<string>(type: "char(7)", maxLength: 7, nullable: false),
                icon = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_categories", x => x.id);
                table.ForeignKey(
                    name: "FK_categories_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "exchange_rates",
            columns: table => new
            {
                base_currency = table.Column<string>(type: "char(3)", maxLength: 3, nullable: false),
                target_currency = table.Column<string>(type: "char(3)", maxLength: 3, nullable: false),
                rate_date = table.Column<DateOnly>(type: "date", nullable: false),
                rate = table.Column<decimal>(type: "numeric(12,6)", nullable: false),
                fetched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_exchange_rates", x => new { x.base_currency, x.target_currency, x.rate_date });
            });

        migrationBuilder.CreateTable(
            name: "payment_methods",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                expiry_month = table.Column<short>(type: "smallint", nullable: true),
                expiry_year = table.Column<short>(type: "smallint", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_payment_methods", x => x.id);
                table.ForeignKey(
                    name: "FK_payment_methods_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "subscriptions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                category_id = table.Column<Guid>(type: "uuid", nullable: true),
                payment_method_id = table.Column<Guid>(type: "uuid", nullable: true),
                catalog_slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                notes = table.Column<string>(type: "text", nullable: true),
                icon = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                amount = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                currency = table.Column<string>(type: "char(3)", maxLength: 3, nullable: false),
                interval_unit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                interval_count = table.Column<int>(type: "integer", nullable: false),
                billing_anchor_date = table.Column<DateOnly>(type: "date", nullable: false),
                next_billing_date = table.Column<DateOnly>(type: "date", nullable: false),
                trial_end_date = table.Column<DateOnly>(type: "date", nullable: true),
                notify_days_before = table.Column<int>(type: "integer", nullable: false, defaultValue: 3),
                cancel_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_subscriptions", x => x.id);
                table.CheckConstraint("ck_subscriptions_interval_count_positive", "interval_count > 0");
                table.ForeignKey(
                    name: "FK_subscriptions_categories_category_id",
                    column: x => x.category_id,
                    principalTable: "categories",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_subscriptions_payment_methods_payment_method_id",
                    column: x => x.payment_method_id,
                    principalTable: "payment_methods",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_subscriptions_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_categories_user_id",
            table: "categories",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_payment_methods_user_id",
            table: "payment_methods",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_subscriptions_category_id",
            table: "subscriptions",
            column: "category_id");

        migrationBuilder.CreateIndex(
            name: "ix_subscriptions_payment_method_id",
            table: "subscriptions",
            column: "payment_method_id");

        migrationBuilder.CreateIndex(
            name: "ix_subscriptions_user_id",
            table: "subscriptions",
            column: "user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "exchange_rates");

        migrationBuilder.DropTable(
            name: "subscriptions");

        migrationBuilder.DropTable(
            name: "categories");

        migrationBuilder.DropTable(
            name: "payment_methods");
    }
}

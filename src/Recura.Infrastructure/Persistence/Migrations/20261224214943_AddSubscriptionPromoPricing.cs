using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recura.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddSubscriptionPromoPricing : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "promo_amount",
            table: "subscriptions",
            type: "numeric(12,2)",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "promo_ends_on",
            table: "subscriptions",
            type: "date",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "promo_amount",
            table: "subscriptions");

        migrationBuilder.DropColumn(
            name: "promo_ends_on",
            table: "subscriptions");
    }
}

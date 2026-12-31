using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recura.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddExchangeRateDateIndex : Migration
{
    private static readonly string[] BaseRateDateColumns = ["base_currency", "rate_date"];
    private static readonly bool[] BaseRateDateDescending = [false, true];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ix_exchange_rates_base_rate_date",
            table: "exchange_rates",
            columns: BaseRateDateColumns,
            descending: BaseRateDateDescending);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_exchange_rates_base_rate_date",
            table: "exchange_rates");
    }
}

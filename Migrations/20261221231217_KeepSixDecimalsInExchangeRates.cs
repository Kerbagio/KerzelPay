using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KerzelPay.Migrations
{
    /// <inheritdoc />
    public partial class KeepSixDecimalsInExchangeRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // InitialCreate made this column with 2 decimals, so live rates such as 0.93397 were saved as 0.93
            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRateToUsd",
                table: "Currencies",
                type: "decimal(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRateToUsd",
                table: "Currencies",
                type: "decimal(18,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,6)");
        }
    }
}

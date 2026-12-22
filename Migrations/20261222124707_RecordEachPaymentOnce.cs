using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KerzelPay.Migrations
{
    /// <inheritdoc />
    public partial class RecordEachPaymentOnce : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "Transfers",
                type: "decimal(24,12)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,6)");

            migrationBuilder.AddColumn<Guid>(
                name: "FormId",
                table: "Transfers",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecipientIdProof",
                table: "Transfers",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StripeSessionId",
                table: "Transfers",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            // The recipient's ID was kept inside the note, where the sender could read it. Move it to its own column.
            migrationBuilder.Sql(@"
                UPDATE Transfers
                SET RecipientIdProof = LEFT(SUBSTRING(Note, CHARINDEX(', ID verified: ', Note) + 15, 250), 50),
                    Note = NULLIF(LEFT(Note, CHARINDEX(' | Cashed out at ', Note) - 1), '')
                WHERE Type = 2 AND Note LIKE '% | Cashed out at %, ID verified: %';");

            // The same for the card payment behind a top-up. If one payment was added more than once in the past,
            // only the first record gets it, and the others keep their old note so they can still be found.
            migrationBuilder.Sql(@"
                WITH Payments AS (
                    SELECT Note, StripeSessionId,
                           SUBSTRING(Note, 26, 225) AS SessionId,
                           ROW_NUMBER() OVER (PARTITION BY Note ORDER BY Id) AS Position
                    FROM Transfers
                    WHERE Note LIKE 'Stripe top-up | session: %'
                )
                UPDATE Payments SET StripeSessionId = SessionId, Note = 'Card top-up' WHERE Position = 1;");

            migrationBuilder.CreateIndex(
                name: "IX_Transfers_FormId",
                table: "Transfers",
                column: "FormId",
                unique: true,
                filter: "[FormId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Transfers_StripeSessionId",
                table: "Transfers",
                column: "StripeSessionId",
                unique: true,
                filter: "[StripeSessionId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Put both back in the note, so nothing is lost
            migrationBuilder.Sql(@"
                UPDATE Transfers
                SET Note = LEFT(CONCAT(Note, ' | Cashed out at agent, ID verified: ', RecipientIdProof), 250)
                WHERE RecipientIdProof IS NOT NULL;
                UPDATE Transfers
                SET Note = CONCAT('Stripe top-up | session: ', StripeSessionId)
                WHERE StripeSessionId IS NOT NULL;");

            migrationBuilder.DropIndex(
                name: "IX_Transfers_FormId",
                table: "Transfers");

            migrationBuilder.DropIndex(
                name: "IX_Transfers_StripeSessionId",
                table: "Transfers");

            migrationBuilder.DropColumn(
                name: "FormId",
                table: "Transfers");

            migrationBuilder.DropColumn(
                name: "RecipientIdProof",
                table: "Transfers");

            migrationBuilder.DropColumn(
                name: "StripeSessionId",
                table: "Transfers");

            migrationBuilder.AlterColumn<decimal>(
                name: "ExchangeRate",
                table: "Transfers",
                type: "decimal(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(24,12)");
        }
    }
}

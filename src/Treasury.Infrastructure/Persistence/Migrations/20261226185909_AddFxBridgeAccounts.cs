using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Treasury.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFxBridgeAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "accounts",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                // Las cuentas que ya existen son de clientes. Vacío no sería un valor del enum.
                defaultValue: "Customer");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "ACC-ARS-1",
                column: "kind",
                value: "Customer");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "ACC-CLP-1",
                column: "kind",
                value: "Customer");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "ACC-USD-1",
                column: "kind",
                value: "Customer");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "ACC-USD-2",
                column: "kind",
                value: "Customer");

            migrationBuilder.InsertData(
                table: "accounts",
                columns: new[] { "id", "balance", "currency", "kind", "version" },
                values: new object[,]
                {
                    { "FX-BRIDGE-ARS", 0m, "ARS", "FxBridge", 0L },
                    { "FX-BRIDGE-CLP", 0m, "CLP", "FxBridge", 0L },
                    { "FX-BRIDGE-USD", 0m, "USD", "FxBridge", 0L }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "FX-BRIDGE-ARS");

            migrationBuilder.DeleteData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "FX-BRIDGE-CLP");

            migrationBuilder.DeleteData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "FX-BRIDGE-USD");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "accounts");
        }
    }
}

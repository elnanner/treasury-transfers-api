using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Treasury.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "accounts",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                // Las cuentas que ya existen quedan activas, igual que una cuenta nueva del dominio.
                defaultValue: "Active");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "ACC-ARS-1",
                column: "status",
                value: "Active");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "ACC-CLP-1",
                column: "status",
                value: "Active");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "ACC-USD-1",
                column: "status",
                value: "Active");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "ACC-USD-2",
                column: "status",
                value: "Active");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "FX-BRIDGE-ARS",
                column: "status",
                value: "Active");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "FX-BRIDGE-CLP",
                column: "status",
                value: "Active");

            migrationBuilder.UpdateData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "FX-BRIDGE-USD",
                column: "status",
                value: "Active");

            migrationBuilder.InsertData(
                table: "accounts",
                columns: new[] { "id", "balance", "currency", "kind", "status", "version" },
                values: new object[] { "ACC-FROZEN", 9999.00m, "USD", "Customer", "Frozen", 0L });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "accounts",
                keyColumn: "id",
                keyValue: "ACC-FROZEN");

            migrationBuilder.DropColumn(
                name: "status",
                table: "accounts");
        }
    }
}

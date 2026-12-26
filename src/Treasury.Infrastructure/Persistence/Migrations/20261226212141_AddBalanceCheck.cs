using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Treasury.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBalanceCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Si ya hay saldos negativos, esta migración falla y la API no arranca. No se corrigen acá: decidir qué pasó
            // con esa plata no es trabajo de una migración (ADR-017).
            migrationBuilder.AddCheckConstraint(
                name: "CK_accounts_balance_non_negative",
                table: "accounts",
                sql: "balance >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_accounts_balance_non_negative",
                table: "accounts");
        }
    }
}

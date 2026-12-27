using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Treasury.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Primero el índice: si hay operaciones repetidas falla acá, la migración se deshace entera y la API no
            // arranca. No se borran filas: cada una es dinero que se movió, y decidir qué hacer no es tarea de una
            // migración. En local se resuelve con "docker compose down -v".
            migrationBuilder.CreateIndex(
                name: "IX_ledger_transactions_operation_id",
                table: "ledger_transactions",
                column: "operation_id",
                unique: true);

            migrationBuilder.AddColumn<string>(
                name: "request_fingerprint",
                table: "ledger_transactions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            // Cada fila guarda todo lo que se pidió, así que las viejas reciben su huella real y no un valor de relleno.
            // Es la fórmula de CreateTransferCommand.Fingerprint. trim_scale quita los ceros finales.
            migrationBuilder.Sql(
                """
                UPDATE ledger_transactions
                SET request_fingerprint = encode(sha256(convert_to(concat_ws('|',
                    source_account_id,
                    target_account_id,
                    trim_scale(amount_debited)::text,
                    source_currency,
                    coalesce(trim_scale(fx_rate)::text, '')), 'UTF8')), 'hex');
                """);

            migrationBuilder.AlterColumn<string>(
                name: "request_fingerprint",
                table: "ledger_transactions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ledger_transactions_operation_id",
                table: "ledger_transactions");

            migrationBuilder.DropColumn(
                name: "request_fingerprint",
                table: "ledger_transactions");
        }
    }
}

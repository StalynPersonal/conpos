using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConduceNumeroPropio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "UltimoConduceServidor",
                table: "configuracion",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "CodigoCaja",
                table: "conduces",
                type: "TEXT",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Numero",
                table: "conduces",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            // Los conduces existentes toman el código de caja de su venta y un consecutivo en orden de fecha.
            migrationBuilder.Sql("""
                UPDATE conduces SET CodigoCaja = (SELECT v.CodigoCaja FROM ventas v WHERE v.Id = conduces.VentaId);
                UPDATE conduces SET Numero = (SELECT COUNT(*) FROM conduces c2
                    WHERE c2.Fecha < conduces.Fecha OR (c2.Fecha = conduces.Fecha AND c2.Id <= conduces.Id))
                WHERE CodigoCaja IS NOT NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_conduces_Numero",
                table: "conduces",
                column: "Numero");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_conduces_Numero",
                table: "conduces");

            migrationBuilder.DropColumn(
                name: "UltimoConduceServidor",
                table: "configuracion");

            migrationBuilder.DropColumn(
                name: "CodigoCaja",
                table: "conduces");

            migrationBuilder.DropColumn(
                name: "Numero",
                table: "conduces");
        }
    }
}

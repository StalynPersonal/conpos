using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConduceNumeroPropio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo_caja",
                table: "conduces",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "numero",
                table: "conduces",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            // Los conduces existentes toman el código de caja de su venta y un consecutivo por caja, en orden de fecha.
            migrationBuilder.Sql("""
                UPDATE conduces c SET codigo_caja = v.codigo_caja
                FROM ventas v WHERE v.id = c.venta_id;

                UPDATE conduces c SET numero = n.fila
                FROM (SELECT id, row_number() OVER (PARTITION BY codigo_caja ORDER BY fecha, id) AS fila FROM conduces) n
                WHERE n.id = c.id AND c.codigo_caja IS NOT NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_conduces_codigo_caja_numero",
                table: "conduces",
                columns: new[] { "codigo_caja", "numero" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_conduces_codigo_caja_numero",
                table: "conduces");

            migrationBuilder.DropColumn(
                name: "codigo_caja",
                table: "conduces");

            migrationBuilder.DropColumn(
                name: "numero",
                table: "conduces");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RetencionIsrSuplidor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "porcentaje_isr",
                table: "suplidores",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "tipo_retencion_isr",
                table: "suplidores",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "tipo_retencion_isr",
                table: "recepciones_compra",
                type: "integer",
                nullable: true);

            // Informales de antes: se les propone Honorarios por servicios al 15 % (se cambia en su ficha).
            migrationBuilder.Sql("UPDATE suplidores SET tipo_retencion_isr = 2, porcentaje_isr = 15 WHERE informal;");

            // Recepciones de antes con ISR: el 606 siempre las reportó con el tipo 3 (otras rentas).
            migrationBuilder.Sql("UPDATE recepciones_compra SET tipo_retencion_isr = 3 WHERE isr_retenido > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "porcentaje_isr",
                table: "suplidores");

            migrationBuilder.DropColumn(
                name: "tipo_retencion_isr",
                table: "suplidores");

            migrationBuilder.DropColumn(
                name: "tipo_retencion_isr",
                table: "recepciones_compra");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class NumeroDeTurno : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo_caja",
                table: "turnos",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "numero",
                table: "turnos",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "codigo_caja",
                table: "turnos");

            migrationBuilder.DropColumn(
                name: "numero",
                table: "turnos");
        }
    }
}

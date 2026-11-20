using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Sincronizacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Error",
                table: "operaciones_pendientes",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Rechazada",
                table: "operaciones_pendientes",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "cursores_sincronizacion",
                columns: table => new
                {
                    Entidad = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Version = table.Column<long>(type: "INTEGER", nullable: false),
                    ActualizadoEn = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cursores_sincronizacion", x => x.Entidad);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cursores_sincronizacion");

            migrationBuilder.DropColumn(
                name: "Error",
                table: "operaciones_pendientes");

            migrationBuilder.DropColumn(
                name: "Rechazada",
                table: "operaciones_pendientes");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ParametrosCajasServidor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "descuento_maximo_sin_autorizacion",
                table: "empresas",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 10m);

            migrationBuilder.AddColumn<bool>(
                name: "permitir_existencia_negativa",
                table: "empresas",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<decimal>(
                name: "tolerancia_cierre",
                table: "empresas",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 50m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "descuento_maximo_sin_autorizacion",
                table: "empresas");

            migrationBuilder.DropColumn(
                name: "permitir_existencia_negativa",
                table: "empresas");

            migrationBuilder.DropColumn(
                name: "tolerancia_cierre",
                table: "empresas");
        }
    }
}

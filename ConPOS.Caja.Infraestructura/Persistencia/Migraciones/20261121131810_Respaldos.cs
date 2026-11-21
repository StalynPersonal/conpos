using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Respaldos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "RestauradaEn",
                table: "configuracion",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "UltimaCotizacionServidor",
                table: "configuracion",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UltimaDevolucionServidor",
                table: "configuracion",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UltimaVentaServidor",
                table: "configuracion",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "UltimoAbonoServidor",
                table: "configuracion",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RestauradaEn",
                table: "configuracion");

            migrationBuilder.DropColumn(
                name: "UltimaCotizacionServidor",
                table: "configuracion");

            migrationBuilder.DropColumn(
                name: "UltimaDevolucionServidor",
                table: "configuracion");

            migrationBuilder.DropColumn(
                name: "UltimaVentaServidor",
                table: "configuracion");

            migrationBuilder.DropColumn(
                name: "UltimoAbonoServidor",
                table: "configuracion");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PuntosFidelidad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PorcentajePuntos",
                table: "ventas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 10000L);

            migrationBuilder.AddColumn<int>(
                name: "PuntosGanados",
                table: "ventas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "AcumulaPuntos",
                table: "productos",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PuntosActivo",
                table: "parametros",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PuntosMesesVencimiento",
                table: "parametros",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PuntosMinimoCanje",
                table: "parametros",
                type: "INTEGER",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<long>(
                name: "PuntosMontoPorPunto",
                table: "parametros",
                type: "INTEGER",
                nullable: false,
                defaultValue: 10000000L);

            migrationBuilder.AddColumn<int>(
                name: "PuntosPorMonto",
                table: "parametros",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<long>(
                name: "PuntosValorPunto",
                table: "parametros",
                type: "INTEGER",
                nullable: false,
                defaultValue: 100000L);

            migrationBuilder.AddColumn<long>(
                name: "PorcentajePuntos",
                table: "cuentas_cobrar",
                type: "INTEGER",
                nullable: false,
                defaultValue: 10000L);

            migrationBuilder.AddColumn<int>(
                name: "Puntos",
                table: "clientes",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "AcumulaPuntos",
                table: "categorias",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "PuntosGanados",
                table: "abonos",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PorcentajePuntos",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "PuntosGanados",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "AcumulaPuntos",
                table: "productos");

            migrationBuilder.DropColumn(
                name: "PuntosActivo",
                table: "parametros");

            migrationBuilder.DropColumn(
                name: "PuntosMesesVencimiento",
                table: "parametros");

            migrationBuilder.DropColumn(
                name: "PuntosMinimoCanje",
                table: "parametros");

            migrationBuilder.DropColumn(
                name: "PuntosMontoPorPunto",
                table: "parametros");

            migrationBuilder.DropColumn(
                name: "PuntosPorMonto",
                table: "parametros");

            migrationBuilder.DropColumn(
                name: "PuntosValorPunto",
                table: "parametros");

            migrationBuilder.DropColumn(
                name: "PorcentajePuntos",
                table: "cuentas_cobrar");

            migrationBuilder.DropColumn(
                name: "Puntos",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "AcumulaPuntos",
                table: "categorias");

            migrationBuilder.DropColumn(
                name: "PuntosGanados",
                table: "abonos");
        }
    }
}

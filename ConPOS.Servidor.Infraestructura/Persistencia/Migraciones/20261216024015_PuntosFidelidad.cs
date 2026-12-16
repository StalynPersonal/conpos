using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PuntosFidelidad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "porcentaje_puntos",
                table: "ventas",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<int>(
                name: "puntos_ganados",
                table: "ventas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "acumula_puntos",
                table: "productos",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "puntos_activo",
                table: "empresas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "puntos_meses_vencimiento",
                table: "empresas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "puntos_minimo_canje",
                table: "empresas",
                type: "integer",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<decimal>(
                name: "puntos_monto_por_punto",
                table: "empresas",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 1000m);

            migrationBuilder.AddColumn<int>(
                name: "puntos_por_monto",
                table: "empresas",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "puntos_valor_punto",
                table: "empresas",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 10m);

            migrationBuilder.AddColumn<decimal>(
                name: "porcentaje_puntos",
                table: "cuentas_cobrar",
                type: "numeric(9,6)",
                precision: 9,
                scale: 6,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<int>(
                name: "puntos",
                table: "clientes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "acumula_puntos",
                table: "categorias",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "puntos_ganados",
                table: "abonos",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "porcentaje_puntos",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "puntos_ganados",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "acumula_puntos",
                table: "productos");

            migrationBuilder.DropColumn(
                name: "puntos_activo",
                table: "empresas");

            migrationBuilder.DropColumn(
                name: "puntos_meses_vencimiento",
                table: "empresas");

            migrationBuilder.DropColumn(
                name: "puntos_minimo_canje",
                table: "empresas");

            migrationBuilder.DropColumn(
                name: "puntos_monto_por_punto",
                table: "empresas");

            migrationBuilder.DropColumn(
                name: "puntos_por_monto",
                table: "empresas");

            migrationBuilder.DropColumn(
                name: "puntos_valor_punto",
                table: "empresas");

            migrationBuilder.DropColumn(
                name: "porcentaje_puntos",
                table: "cuentas_cobrar");

            migrationBuilder.DropColumn(
                name: "puntos",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "acumula_puntos",
                table: "categorias");

            migrationBuilder.DropColumn(
                name: "puntos_ganados",
                table: "abonos");
        }
    }
}

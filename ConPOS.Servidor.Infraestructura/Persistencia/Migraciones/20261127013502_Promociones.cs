using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Promociones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "promocion_factura_id",
                table: "ventas",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "promocion_factura_nombre",
                table: "ventas",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_factura",
                table: "venta_lineas",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_manual",
                table: "venta_lineas",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_promocion",
                table: "venta_lineas",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "promocion_id",
                table: "venta_lineas",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "promocion_nombre",
                table: "venta_lineas",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_promocion",
                table: "cotizacion_lineas",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "promocion_nombre",
                table: "cotizacion_lineas",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            // Antes de la fase 15 todo el descuento de una línea era manual.
            migrationBuilder.Sql("UPDATE venta_lineas SET descuento_manual = descuento;");

            migrationBuilder.CreateTable(
                name: "promociones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: false),
                    hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    dias_semana = table.Column<int>(type: "integer", nullable: false),
                    hora_desde = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    hora_hasta = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    listas_precio = table.Column<string>(type: "jsonb", nullable: false),
                    sucursales = table.Column<string>(type: "jsonb", nullable: false),
                    prioridad = table.Column<int>(type: "integer", nullable: false),
                    tope_por_venta = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    porcentaje = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: true),
                    lleve_n = table.Column<int>(type: "integer", nullable: true),
                    pague_m = table.Column<int>(type: "integer", nullable: true),
                    precio_paquete = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    monto_minimo = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    descuento_monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    reglas = table.Column<string>(type: "jsonb", nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    change_version = table.Column<long>(type: "bigint", nullable: false),
                    eliminado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promociones", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_venta_lineas_promocion_id",
                table: "venta_lineas",
                column: "promocion_id");

            migrationBuilder.CreateIndex(
                name: "ix_promociones_activa",
                table: "promociones",
                column: "activa");

            migrationBuilder.CreateIndex(
                name: "ix_promociones_change_version",
                table: "promociones",
                column: "change_version");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "promociones");

            migrationBuilder.DropIndex(
                name: "ix_venta_lineas_promocion_id",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "promocion_factura_id",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "promocion_factura_nombre",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "descuento_factura",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "descuento_manual",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "descuento_promocion",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "promocion_id",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "promocion_nombre",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "descuento_promocion",
                table: "cotizacion_lineas");

            migrationBuilder.DropColumn(
                name: "promocion_nombre",
                table: "cotizacion_lineas");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Promociones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PromocionFacturaId",
                table: "ventas",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PromocionFacturaNombre",
                table: "ventas",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DescuentoFactura",
                table: "venta_lineas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "DescuentoManual",
                table: "venta_lineas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "DescuentoPromocion",
                table: "venta_lineas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<Guid>(
                name: "PromocionId",
                table: "venta_lineas",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PromocionNombre",
                table: "venta_lineas",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DescuentoPromocion",
                table: "cotizacion_lineas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "PromocionNombre",
                table: "cotizacion_lineas",
                type: "TEXT",
                nullable: true);

            // Las ventas anteriores a la fase 15 solo tenían descuento manual.
            migrationBuilder.Sql("UPDATE venta_lineas SET DescuentoManual = Descuento;");

            migrationBuilder.CreateTable(
                name: "promociones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    Tipo = table.Column<int>(type: "INTEGER", nullable: false),
                    Desde = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Hasta = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    DiasSemana = table.Column<int>(type: "INTEGER", nullable: false),
                    HoraDesde = table.Column<TimeOnly>(type: "TEXT", nullable: true),
                    HoraHasta = table.Column<TimeOnly>(type: "TEXT", nullable: true),
                    ListasPrecio = table.Column<string>(type: "TEXT", nullable: false),
                    Sucursales = table.Column<string>(type: "TEXT", nullable: false),
                    Prioridad = table.Column<int>(type: "INTEGER", nullable: false),
                    TopePorVenta = table.Column<long>(type: "INTEGER", nullable: true),
                    Porcentaje = table.Column<long>(type: "INTEGER", nullable: true),
                    LleveN = table.Column<int>(type: "INTEGER", nullable: true),
                    PagueM = table.Column<int>(type: "INTEGER", nullable: true),
                    PrecioPaquete = table.Column<long>(type: "INTEGER", nullable: true),
                    MontoMinimo = table.Column<long>(type: "INTEGER", nullable: true),
                    DescuentoMonto = table.Column<long>(type: "INTEGER", nullable: true),
                    Reglas = table.Column<string>(type: "TEXT", nullable: false),
                    Activa = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_promociones", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_promociones_Activa",
                table: "promociones",
                column: "Activa");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "promociones");

            migrationBuilder.DropColumn(
                name: "PromocionFacturaId",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "PromocionFacturaNombre",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "DescuentoFactura",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "DescuentoManual",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "DescuentoPromocion",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "PromocionId",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "PromocionNombre",
                table: "venta_lineas");

            migrationBuilder.DropColumn(
                name: "DescuentoPromocion",
                table: "cotizacion_lineas");

            migrationBuilder.DropColumn(
                name: "PromocionNombre",
                table: "cotizacion_lineas");
        }
    }
}

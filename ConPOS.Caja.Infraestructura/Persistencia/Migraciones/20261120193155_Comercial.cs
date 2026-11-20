using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Comercial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_comprobantes_fiscales_ventas_VentaId",
                table: "comprobantes_fiscales");

            migrationBuilder.AddColumn<Guid>(
                name: "ClienteId",
                table: "ventas",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CotizacionId",
                table: "ventas",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "FechaLimitePago",
                table: "ventas",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "MontoCredito",
                table: "ventas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "TopeCreditoSinConexion",
                table: "parametros",
                type: "INTEGER",
                nullable: false,
                defaultValue: 200000000L);

            migrationBuilder.AddColumn<int>(
                name: "VigenciaCotizacionDias",
                table: "parametros",
                type: "INTEGER",
                nullable: false,
                defaultValue: 15);

            migrationBuilder.AddColumn<DateOnly>(
                name: "FechaEmision",
                table: "comprobantes_fiscales",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "MontoTotal",
                table: "comprobantes_fiscales",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "RncComprador",
                table: "comprobantes_fiscales",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "abonos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TerminalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NumeroCaja = table.Column<int>(type: "INTEGER", nullable: false),
                    TurnoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Numero = table.Column<long>(type: "INTEGER", nullable: false),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    ClienteId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ClienteNombre = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Monto = table.Column<long>(type: "INTEGER", nullable: false),
                    Metodo = table.Column<int>(type: "INTEGER", nullable: false),
                    Referencia = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    Usuario = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    SinAplicar = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_abonos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "clientes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Documento = table.Column<string>(type: "TEXT", maxLength: 11, nullable: true),
                    Telefono = table.Column<string>(type: "TEXT", nullable: true),
                    Correo = table.Column<string>(type: "TEXT", nullable: true),
                    Direccion = table.Column<string>(type: "TEXT", nullable: true),
                    TipoComprobante = table.Column<int>(type: "INTEGER", nullable: false),
                    ListaPrecioId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Activo = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreditoHabilitado = table.Column<bool>(type: "INTEGER", nullable: false),
                    LimiteCredito = table.Column<long>(type: "INTEGER", nullable: false),
                    DiasCredito = table.Column<int>(type: "INTEGER", nullable: false),
                    Saldo = table.Column<long>(type: "INTEGER", nullable: false),
                    SaldoAFavor = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_clientes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "conduces",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TerminalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    VentaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NumeroVenta = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    ClienteNombre = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Destino = table.Column<int>(type: "INTEGER", nullable: false),
                    Direccion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Contacto = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Telefono = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    Estado = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conduces", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cotizaciones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TerminalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NumeroCaja = table.Column<int>(type: "INTEGER", nullable: false),
                    Numero = table.Column<long>(type: "INTEGER", nullable: false),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    VenceEn = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Usuario = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    ClienteId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ClienteNombre = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    ClienteDocumento = table.Column<string>(type: "TEXT", maxLength: 11, nullable: true),
                    TipoComprobante = table.Column<int>(type: "INTEGER", nullable: false),
                    Subtotal = table.Column<long>(type: "INTEGER", nullable: false),
                    Descuento = table.Column<long>(type: "INTEGER", nullable: false),
                    Itbis = table.Column<long>(type: "INTEGER", nullable: false),
                    Total = table.Column<long>(type: "INTEGER", nullable: false),
                    Estado = table.Column<int>(type: "INTEGER", nullable: false),
                    VentaId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cotizaciones", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cuentas_cobrar",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ClienteId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TerminalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NumeroVenta = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ENcf = table.Column<string>(type: "TEXT", maxLength: 13, nullable: true),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    Vencimiento = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Monto = table.Column<long>(type: "INTEGER", nullable: false),
                    Saldo = table.Column<long>(type: "INTEGER", nullable: false),
                    Estado = table.Column<int>(type: "INTEGER", nullable: false),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cuentas_cobrar", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "devoluciones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TerminalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NumeroCaja = table.Column<int>(type: "INTEGER", nullable: false),
                    TurnoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Numero = table.Column<long>(type: "INTEGER", nullable: false),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    Usuario = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    AutorizadoPor = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    Motivo = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    VentaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NumeroVenta = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ENcfOriginal = table.Column<string>(type: "TEXT", maxLength: 13, nullable: false),
                    FechaVenta = table.Column<long>(type: "INTEGER", nullable: false),
                    ClienteId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ClienteNombre = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    ClienteDocumento = table.Column<string>(type: "TEXT", maxLength: 11, nullable: true),
                    FormaReembolso = table.Column<int>(type: "INTEGER", nullable: false),
                    ENcf = table.Column<string>(type: "TEXT", maxLength: 13, nullable: true),
                    CodigoModificacion = table.Column<int>(type: "INTEGER", nullable: false),
                    Subtotal = table.Column<long>(type: "INTEGER", nullable: false),
                    Itbis = table.Column<long>(type: "INTEGER", nullable: false),
                    Total = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_devoluciones", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "abono_aplicaciones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    AbonoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CuentaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Monto = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_abono_aplicaciones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_abono_aplicaciones_abonos_AbonoId",
                        column: x => x.AbonoId,
                        principalTable: "abonos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "conduce_entregas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ConduceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    RecibidoPor = table.Column<string>(type: "TEXT", nullable: false),
                    Usuario = table.Column<string>(type: "TEXT", nullable: false),
                    Detalle = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conduce_entregas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_conduce_entregas_conduces_ConduceId",
                        column: x => x.ConduceId,
                        principalTable: "conduces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "conduce_lineas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ConduceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LineaVentaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Codigo = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Descripcion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Unidad = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    Cantidad = table.Column<long>(type: "INTEGER", nullable: false),
                    Entregada = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conduce_lineas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_conduce_lineas_conduces_ConduceId",
                        column: x => x.ConduceId,
                        principalTable: "conduces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cotizacion_lineas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CotizacionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Orden = table.Column<int>(type: "INTEGER", nullable: false),
                    ProductoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Codigo = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Descripcion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    UnidadId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Unidad = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    Cantidad = table.Column<long>(type: "INTEGER", nullable: false),
                    CantidadBase = table.Column<long>(type: "INTEGER", nullable: false),
                    PrecioUnitario = table.Column<long>(type: "INTEGER", nullable: false),
                    Importe = table.Column<long>(type: "INTEGER", nullable: false),
                    DescuentoPorcentaje = table.Column<long>(type: "INTEGER", nullable: false),
                    Descuento = table.Column<long>(type: "INTEGER", nullable: false),
                    Total = table.Column<long>(type: "INTEGER", nullable: false),
                    TasaItbis = table.Column<int>(type: "INTEGER", nullable: false),
                    Etiqueta = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cotizacion_lineas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_cotizacion_lineas_cotizaciones_CotizacionId",
                        column: x => x.CotizacionId,
                        principalTable: "cotizaciones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "devolucion_lineas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    DevolucionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Orden = table.Column<int>(type: "INTEGER", nullable: false),
                    LineaVentaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Codigo = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Descripcion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    UnidadId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Unidad = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    Cantidad = table.Column<long>(type: "INTEGER", nullable: false),
                    CantidadBase = table.Column<long>(type: "INTEGER", nullable: false),
                    PrecioUnitario = table.Column<long>(type: "INTEGER", nullable: false),
                    Importe = table.Column<long>(type: "INTEGER", nullable: false),
                    Descuento = table.Column<long>(type: "INTEGER", nullable: false),
                    Total = table.Column<long>(type: "INTEGER", nullable: false),
                    TasaItbis = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_devolucion_lineas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_devolucion_lineas_devoluciones_DevolucionId",
                        column: x => x.DevolucionId,
                        principalTable: "devoluciones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ventas_ClienteId",
                table: "ventas",
                column: "ClienteId");

            migrationBuilder.CreateIndex(
                name: "IX_abono_aplicaciones_AbonoId",
                table: "abono_aplicaciones",
                column: "AbonoId");

            migrationBuilder.CreateIndex(
                name: "IX_abono_aplicaciones_CuentaId",
                table: "abono_aplicaciones",
                column: "CuentaId");

            migrationBuilder.CreateIndex(
                name: "IX_abonos_ClienteId",
                table: "abonos",
                column: "ClienteId");

            migrationBuilder.CreateIndex(
                name: "IX_abonos_Numero",
                table: "abonos",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_abonos_TurnoId",
                table: "abonos",
                column: "TurnoId");

            migrationBuilder.CreateIndex(
                name: "IX_clientes_Documento",
                table: "clientes",
                column: "Documento");

            migrationBuilder.CreateIndex(
                name: "IX_clientes_Nombre",
                table: "clientes",
                column: "Nombre");

            migrationBuilder.CreateIndex(
                name: "IX_conduce_entregas_ConduceId",
                table: "conduce_entregas",
                column: "ConduceId");

            migrationBuilder.CreateIndex(
                name: "IX_conduce_lineas_ConduceId",
                table: "conduce_lineas",
                column: "ConduceId");

            migrationBuilder.CreateIndex(
                name: "IX_conduces_VentaId",
                table: "conduces",
                column: "VentaId");

            migrationBuilder.CreateIndex(
                name: "IX_cotizacion_lineas_CotizacionId",
                table: "cotizacion_lineas",
                column: "CotizacionId");

            migrationBuilder.CreateIndex(
                name: "IX_cotizaciones_Numero",
                table: "cotizaciones",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cuentas_cobrar_ClienteId_Estado",
                table: "cuentas_cobrar",
                columns: new[] { "ClienteId", "Estado" });

            migrationBuilder.CreateIndex(
                name: "IX_devolucion_lineas_DevolucionId",
                table: "devolucion_lineas",
                column: "DevolucionId");

            migrationBuilder.CreateIndex(
                name: "IX_devolucion_lineas_LineaVentaId",
                table: "devolucion_lineas",
                column: "LineaVentaId");

            migrationBuilder.CreateIndex(
                name: "IX_devoluciones_ENcf",
                table: "devoluciones",
                column: "ENcf",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_devoluciones_Numero",
                table: "devoluciones",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_devoluciones_TurnoId",
                table: "devoluciones",
                column: "TurnoId");

            migrationBuilder.CreateIndex(
                name: "IX_devoluciones_VentaId",
                table: "devoluciones",
                column: "VentaId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "abono_aplicaciones");

            migrationBuilder.DropTable(
                name: "clientes");

            migrationBuilder.DropTable(
                name: "conduce_entregas");

            migrationBuilder.DropTable(
                name: "conduce_lineas");

            migrationBuilder.DropTable(
                name: "cotizacion_lineas");

            migrationBuilder.DropTable(
                name: "cuentas_cobrar");

            migrationBuilder.DropTable(
                name: "devolucion_lineas");

            migrationBuilder.DropTable(
                name: "abonos");

            migrationBuilder.DropTable(
                name: "conduces");

            migrationBuilder.DropTable(
                name: "cotizaciones");

            migrationBuilder.DropTable(
                name: "devoluciones");

            migrationBuilder.DropIndex(
                name: "IX_ventas_ClienteId",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "ClienteId",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "CotizacionId",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "FechaLimitePago",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "MontoCredito",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "TopeCreditoSinConexion",
                table: "parametros");

            migrationBuilder.DropColumn(
                name: "VigenciaCotizacionDias",
                table: "parametros");

            migrationBuilder.DropColumn(
                name: "FechaEmision",
                table: "comprobantes_fiscales");

            migrationBuilder.DropColumn(
                name: "MontoTotal",
                table: "comprobantes_fiscales");

            migrationBuilder.DropColumn(
                name: "RncComprador",
                table: "comprobantes_fiscales");

            migrationBuilder.AddForeignKey(
                name: "FK_comprobantes_fiscales_ventas_VentaId",
                table: "comprobantes_fiscales",
                column: "VentaId",
                principalTable: "ventas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}

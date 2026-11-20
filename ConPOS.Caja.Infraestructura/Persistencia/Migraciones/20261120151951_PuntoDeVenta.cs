using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PuntoDeVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EmpresaDireccion",
                table: "configuracion",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmpresaTelefono",
                table: "configuracion",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SucursalDireccion",
                table: "configuracion",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "operaciones_pendientes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Secuencia = table.Column<long>(type: "INTEGER", nullable: false),
                    Tipo = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    EntidadId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    Enviada = table.Column<bool>(type: "INTEGER", nullable: false),
                    EnviadaEn = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_operaciones_pendientes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "parametros",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    FormatoPredeterminado = table.Column<int>(type: "INTEGER", nullable: false),
                    ImpresoraTermica = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ImpresoraCarta = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ColumnasTicket = table.Column<int>(type: "INTEGER", nullable: false),
                    AbrirGaveta = table.Column<bool>(type: "INTEGER", nullable: false),
                    CarpetaPdf = table.Column<string>(type: "TEXT", maxLength: 400, nullable: true),
                    DescuentoMaximoSinAutorizacion = table.Column<long>(type: "INTEGER", nullable: false),
                    ToleranciaCierre = table.Column<long>(type: "INTEGER", nullable: false),
                    FondoSugerido = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_parametros", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "turnos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TerminalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Usuario = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    NombreUsuario = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    FondoInicial = table.Column<long>(type: "INTEGER", nullable: false),
                    AbiertoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    Estado = table.Column<int>(type: "INTEGER", nullable: false),
                    CerradoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    CerradoPor = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    EfectivoEsperado = table.Column<long>(type: "INTEGER", nullable: true),
                    EfectivoContado = table.Column<long>(type: "INTEGER", nullable: true),
                    Diferencia = table.Column<long>(type: "INTEGER", nullable: true),
                    MotivoDiferencia = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    AutorizadoPor = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    TotalVendido = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_turnos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "movimientos_caja",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TurnoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TerminalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Tipo = table.Column<int>(type: "INTEGER", nullable: false),
                    Monto = table.Column<long>(type: "INTEGER", nullable: false),
                    Motivo = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Usuario = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    AutorizadoPor = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_movimientos_caja", x => x.Id);
                    table.ForeignKey(
                        name: "FK_movimientos_caja_turnos_TurnoId",
                        column: x => x.TurnoId,
                        principalTable: "turnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "turno_denominaciones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Valor = table.Column<long>(type: "INTEGER", nullable: false),
                    Cantidad = table.Column<int>(type: "INTEGER", nullable: false),
                    TurnoId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_turno_denominaciones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_turno_denominaciones_turnos_TurnoId",
                        column: x => x.TurnoId,
                        principalTable: "turnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ventas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TerminalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NumeroCaja = table.Column<int>(type: "INTEGER", nullable: false),
                    TurnoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Numero = table.Column<long>(type: "INTEGER", nullable: false),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Usuario = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    ClienteNombre = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    ClienteDocumento = table.Column<string>(type: "TEXT", maxLength: 11, nullable: true),
                    TipoComprobante = table.Column<int>(type: "INTEGER", nullable: false),
                    ENcf = table.Column<string>(type: "TEXT", maxLength: 13, nullable: true),
                    Subtotal = table.Column<long>(type: "INTEGER", nullable: false),
                    Descuento = table.Column<long>(type: "INTEGER", nullable: false),
                    Itbis = table.Column<long>(type: "INTEGER", nullable: false),
                    Total = table.Column<long>(type: "INTEGER", nullable: false),
                    Cambio = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ventas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ventas_turnos_TurnoId",
                        column: x => x.TurnoId,
                        principalTable: "turnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "venta_lineas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    VentaId = table.Column<Guid>(type: "TEXT", nullable: false),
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
                    BaseImponible = table.Column<long>(type: "INTEGER", nullable: false),
                    Itbis = table.Column<long>(type: "INTEGER", nullable: false),
                    TasaItbis = table.Column<int>(type: "INTEGER", nullable: false),
                    Etiqueta = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    AutorizadoPor = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_venta_lineas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_venta_lineas_ventas_VentaId",
                        column: x => x.VentaId,
                        principalTable: "ventas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "venta_pagos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    VentaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Metodo = table.Column<int>(type: "INTEGER", nullable: false),
                    Monto = table.Column<long>(type: "INTEGER", nullable: false),
                    Referencia = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_venta_pagos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_venta_pagos_ventas_VentaId",
                        column: x => x.VentaId,
                        principalTable: "ventas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_movimientos_caja_TurnoId",
                table: "movimientos_caja",
                column: "TurnoId");

            migrationBuilder.CreateIndex(
                name: "IX_operaciones_pendientes_Enviada",
                table: "operaciones_pendientes",
                column: "Enviada");

            migrationBuilder.CreateIndex(
                name: "IX_operaciones_pendientes_Secuencia",
                table: "operaciones_pendientes",
                column: "Secuencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_turno_denominaciones_TurnoId",
                table: "turno_denominaciones",
                column: "TurnoId");

            migrationBuilder.CreateIndex(
                name: "IX_turnos_abierto",
                table: "turnos",
                column: "TerminalId",
                unique: true,
                filter: "\"Estado\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_turnos_AbiertoEn",
                table: "turnos",
                column: "AbiertoEn");

            migrationBuilder.CreateIndex(
                name: "IX_venta_lineas_VentaId",
                table: "venta_lineas",
                column: "VentaId");

            migrationBuilder.CreateIndex(
                name: "IX_venta_pagos_VentaId",
                table: "venta_pagos",
                column: "VentaId");

            migrationBuilder.CreateIndex(
                name: "IX_ventas_Fecha",
                table: "ventas",
                column: "Fecha");

            migrationBuilder.CreateIndex(
                name: "IX_ventas_TerminalId_Numero",
                table: "ventas",
                columns: new[] { "TerminalId", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ventas_TurnoId",
                table: "ventas",
                column: "TurnoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "movimientos_caja");

            migrationBuilder.DropTable(
                name: "operaciones_pendientes");

            migrationBuilder.DropTable(
                name: "parametros");

            migrationBuilder.DropTable(
                name: "turno_denominaciones");

            migrationBuilder.DropTable(
                name: "venta_lineas");

            migrationBuilder.DropTable(
                name: "venta_pagos");

            migrationBuilder.DropTable(
                name: "ventas");

            migrationBuilder.DropTable(
                name: "turnos");

            migrationBuilder.DropColumn(
                name: "EmpresaDireccion",
                table: "configuracion");

            migrationBuilder.DropColumn(
                name: "EmpresaTelefono",
                table: "configuracion");

            migrationBuilder.DropColumn(
                name: "SucursalDireccion",
                table: "configuracion");
        }
    }
}

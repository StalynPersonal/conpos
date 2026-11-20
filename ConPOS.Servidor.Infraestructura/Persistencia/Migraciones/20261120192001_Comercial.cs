using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Comercial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "cliente_id",
                table: "ventas",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cotizacion_id",
                table: "ventas",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_limite_pago",
                table: "ventas",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "monto_credito",
                table: "ventas",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "clientes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    documento = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    correo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    tipo_comprobante = table.Column<int>(type: "integer", nullable: false),
                    lista_precio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    credito_habilitado = table.Column<bool>(type: "boolean", nullable: false),
                    limite_credito = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    dias_credito = table.Column<int>(type: "integer", nullable: false),
                    saldo = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    saldo_a_favor = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    change_version = table.Column<long>(type: "bigint", nullable: false),
                    eliminado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clientes", x => x.id);
                    table.ForeignKey(
                        name: "fk_clientes_listas_precio_lista_precio_id",
                        column: x => x.lista_precio_id,
                        principalTable: "listas_precio",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "conduces",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_venta = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cliente_nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    destino = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    contacto = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conduces", x => x.id);
                    table.ForeignKey(
                        name: "fk_conduces_ventas_venta_id",
                        column: x => x.venta_id,
                        principalTable: "ventas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cotizaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_caja = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    vence_en = table.Column<DateOnly>(type: "date", nullable: false),
                    usuario = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cliente_nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    cliente_documento = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    tipo_comprobante = table.Column<int>(type: "integer", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    itbis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    venta_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cotizaciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_cotizaciones_terminales_terminal_id",
                        column: x => x.terminal_id,
                        principalTable: "terminales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "devoluciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_caja = table.Column<int>(type: "integer", nullable: false),
                    turno_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usuario = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    autorizado_por = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_venta = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    e_ncf_original = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    fecha_venta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cliente_nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    cliente_documento = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    forma_reembolso = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    e_ncf = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    codigo_modificacion = table.Column<int>(type: "integer", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    itbis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_devoluciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_devoluciones_ventas_venta_id",
                        column: x => x.venta_id,
                        principalTable: "ventas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "abonos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_caja = table.Column<int>(type: "integer", nullable: false),
                    turno_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    metodo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    usuario = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    sin_aplicar = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_abonos", x => x.id);
                    table.ForeignKey(
                        name: "fk_abonos_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_abonos_terminales_terminal_id",
                        column: x => x.terminal_id,
                        principalTable: "terminales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cuentas_cobrar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_venta = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    e_ncf = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    saldo = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    change_version = table.Column<long>(type: "bigint", nullable: false),
                    eliminado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cuentas_cobrar", x => x.id);
                    table.ForeignKey(
                        name: "fk_cuentas_cobrar_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cuentas_cobrar_ventas_id",
                        column: x => x.id,
                        principalTable: "ventas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "conduce_entregas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conduce_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recibido_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    detalle = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conduce_entregas", x => x.id);
                    table.ForeignKey(
                        name: "fk_conduce_entregas_conduces_conduce_id",
                        column: x => x.conduce_id,
                        principalTable: "conduces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "conduce_lineas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conduce_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea_venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unidad = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    entregada = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conduce_lineas", x => x.id);
                    table.ForeignKey(
                        name: "fk_conduce_lineas_conduces_conduce_id",
                        column: x => x.conduce_id,
                        principalTable: "conduces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cotizacion_lineas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cotizacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unidad_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unidad = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    cantidad_base = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    precio_unitario = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    importe = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    descuento_porcentaje = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tasa_itbis = table.Column<int>(type: "integer", nullable: false),
                    etiqueta = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cotizacion_lineas", x => x.id);
                    table.ForeignKey(
                        name: "fk_cotizacion_lineas_cotizaciones_cotizacion_id",
                        column: x => x.cotizacion_id,
                        principalTable: "cotizaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "devolucion_lineas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    devolucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    linea_venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unidad_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unidad = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    cantidad_base = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    precio_unitario = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    importe = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tasa_itbis = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_devolucion_lineas", x => x.id);
                    table.ForeignKey(
                        name: "fk_devolucion_lineas_devoluciones_devolucion_id",
                        column: x => x.devolucion_id,
                        principalTable: "devoluciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "abono_aplicaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    abono_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cuenta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_abono_aplicaciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_abono_aplicaciones_abonos_abono_id",
                        column: x => x.abono_id,
                        principalTable: "abonos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ventas_cliente_id",
                table: "ventas",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "ix_abono_aplicaciones_abono_id",
                table: "abono_aplicaciones",
                column: "abono_id");

            migrationBuilder.CreateIndex(
                name: "ix_abono_aplicaciones_cuenta_id",
                table: "abono_aplicaciones",
                column: "cuenta_id");

            migrationBuilder.CreateIndex(
                name: "ix_abonos_cliente_id",
                table: "abonos",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "ix_abonos_terminal_id_numero",
                table: "abonos",
                columns: new[] { "terminal_id", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_clientes_change_version",
                table: "clientes",
                column: "change_version");

            migrationBuilder.CreateIndex(
                name: "ix_clientes_documento",
                table: "clientes",
                column: "documento",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_clientes_lista_precio_id",
                table: "clientes",
                column: "lista_precio_id");

            migrationBuilder.CreateIndex(
                name: "ix_clientes_nombre",
                table: "clientes",
                column: "nombre");

            migrationBuilder.CreateIndex(
                name: "ix_conduce_entregas_conduce_id",
                table: "conduce_entregas",
                column: "conduce_id");

            migrationBuilder.CreateIndex(
                name: "ix_conduce_lineas_conduce_id",
                table: "conduce_lineas",
                column: "conduce_id");

            migrationBuilder.CreateIndex(
                name: "ix_conduces_estado",
                table: "conduces",
                column: "estado");

            migrationBuilder.CreateIndex(
                name: "ix_conduces_venta_id",
                table: "conduces",
                column: "venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_cotizacion_lineas_cotizacion_id",
                table: "cotizacion_lineas",
                column: "cotizacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_cotizaciones_numero_caja_numero",
                table: "cotizaciones",
                columns: new[] { "numero_caja", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cotizaciones_terminal_id",
                table: "cotizaciones",
                column: "terminal_id");

            migrationBuilder.CreateIndex(
                name: "ix_cuentas_cobrar_change_version",
                table: "cuentas_cobrar",
                column: "change_version");

            migrationBuilder.CreateIndex(
                name: "ix_cuentas_cobrar_cliente_id_estado",
                table: "cuentas_cobrar",
                columns: new[] { "cliente_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ix_devolucion_lineas_devolucion_id",
                table: "devolucion_lineas",
                column: "devolucion_id");

            migrationBuilder.CreateIndex(
                name: "ix_devolucion_lineas_linea_venta_id",
                table: "devolucion_lineas",
                column: "linea_venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_devoluciones_e_ncf",
                table: "devoluciones",
                column: "e_ncf",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_devoluciones_terminal_id_numero",
                table: "devoluciones",
                columns: new[] { "terminal_id", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_devoluciones_venta_id",
                table: "devoluciones",
                column: "venta_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "abono_aplicaciones");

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

            migrationBuilder.DropTable(
                name: "clientes");

            migrationBuilder.DropIndex(
                name: "ix_ventas_cliente_id",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "cliente_id",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "cotizacion_id",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "fecha_limite_pago",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "monto_credito",
                table: "ventas");
        }
    }
}

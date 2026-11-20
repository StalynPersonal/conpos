using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Compras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "terminal_id",
                table: "comprobantes_fiscales",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateTable(
                name: "categorias_gasto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    tipo_bien_servicio = table.Column<int>(type: "integer", nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_categorias_gasto", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "suplidores",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    documento = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    correo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    dias_credito = table.Column<int>(type: "integer", nullable: false),
                    informal = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suplidores", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cuentas_pagar",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    suplidor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origen = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    origen_id = table.Column<Guid>(type: "uuid", nullable: false),
                    documento = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    saldo = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cuentas_pagar", x => x.id);
                    table.ForeignKey(
                        name: "fk_cuentas_pagar_suplidores_suplidor_id",
                        column: x => x.suplidor_id,
                        principalTable: "suplidores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gastos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    categoria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tipo_bien_servicio = table.Column<int>(type: "integer", nullable: false),
                    descripcion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    proveedor_nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    proveedor_documento = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    comprobante = table.Column<int>(type: "integer", nullable: false),
                    ncf = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    itbis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    metodo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    suplidor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vencimiento = table.Column<DateOnly>(type: "date", nullable: true),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    movimiento_caja_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usuario = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    por_clasificar = table.Column<bool>(type: "boolean", nullable: false),
                    e_ncf = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gastos", x => x.id);
                    table.ForeignKey(
                        name: "fk_gastos_categorias_gasto_categoria_id",
                        column: x => x.categoria_id,
                        principalTable: "categorias_gasto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gastos_suplidores_suplidor_id",
                        column: x => x.suplidor_id,
                        principalTable: "suplidores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gastos_terminales_terminal_id",
                        column: x => x.terminal_id,
                        principalTable: "terminales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ordenes_compra",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    suplidor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    notas = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ordenes_compra", x => x.id);
                    table.ForeignKey(
                        name: "fk_ordenes_compra_almacenes_almacen_id",
                        column: x => x.almacen_id,
                        principalTable: "almacenes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ordenes_compra_suplidores_suplidor_id",
                        column: x => x.suplidor_id,
                        principalTable: "suplidores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pagos_suplidor",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    suplidor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    metodo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    usuario = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pagos_suplidor", x => x.id);
                    table.ForeignKey(
                        name: "fk_pagos_suplidor_suplidores_suplidor_id",
                        column: x => x.suplidor_id,
                        principalTable: "suplidores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "orden_compra_lineas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden_compra_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    costo_esperado = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    recibida = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_orden_compra_lineas", x => x.id);
                    table.ForeignKey(
                        name: "fk_orden_compra_lineas_ordenes_compra_orden_compra_id",
                        column: x => x.orden_compra_id,
                        principalTable: "ordenes_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_orden_compra_lineas_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "recepciones_compra",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    suplidor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden_compra_id = table.Column<Guid>(type: "uuid", nullable: true),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    comprobante = table.Column<int>(type: "integer", nullable: false),
                    ncf_suplidor = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    fecha_comprobante = table.Column<DateOnly>(type: "date", nullable: false),
                    condicion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    vencimiento = table.Column<DateOnly>(type: "date", nullable: true),
                    tipo_bien_servicio = table.Column<int>(type: "integer", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    itbis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    porcentaje_isr_retenido = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    itbis_retenido = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    isr_retenido = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    diferencia_autorizada_por = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    motivo_diferencia = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    e_ncf = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recepciones_compra", x => x.id);
                    table.ForeignKey(
                        name: "fk_recepciones_compra_almacenes_almacen_id",
                        column: x => x.almacen_id,
                        principalTable: "almacenes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recepciones_compra_ordenes_compra_orden_compra_id",
                        column: x => x.orden_compra_id,
                        principalTable: "ordenes_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recepciones_compra_suplidores_suplidor_id",
                        column: x => x.suplidor_id,
                        principalTable: "suplidores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pago_suplidor_aplicaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pago_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cuenta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pago_suplidor_aplicaciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_pago_suplidor_aplicaciones_cuentas_pagar_cuenta_id",
                        column: x => x.cuenta_id,
                        principalTable: "cuentas_pagar",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_pago_suplidor_aplicaciones_pagos_suplidor_pago_id",
                        column: x => x.pago_id,
                        principalTable: "pagos_suplidor",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "recepcion_compra_lineas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    recepcion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    costo_unitario = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    tasa_itbis = table.Column<int>(type: "integer", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    itbis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recepcion_compra_lineas", x => x.id);
                    table.ForeignKey(
                        name: "fk_recepcion_compra_lineas_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_recepcion_compra_lineas_recepciones_compra_recepcion_id",
                        column: x => x.recepcion_id,
                        principalTable: "recepciones_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_categorias_gasto_nombre",
                table: "categorias_gasto",
                column: "nombre",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cuentas_pagar_origen_origen_id",
                table: "cuentas_pagar",
                columns: new[] { "origen", "origen_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cuentas_pagar_suplidor_id_estado",
                table: "cuentas_pagar",
                columns: new[] { "suplidor_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ix_gastos_categoria_id",
                table: "gastos",
                column: "categoria_id");

            migrationBuilder.CreateIndex(
                name: "ix_gastos_e_ncf",
                table: "gastos",
                column: "e_ncf",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gastos_fecha",
                table: "gastos",
                column: "fecha");

            migrationBuilder.CreateIndex(
                name: "ix_gastos_movimiento_caja_id",
                table: "gastos",
                column: "movimiento_caja_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gastos_numero",
                table: "gastos",
                column: "numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gastos_por_clasificar",
                table: "gastos",
                column: "por_clasificar");

            migrationBuilder.CreateIndex(
                name: "ix_gastos_suplidor_id",
                table: "gastos",
                column: "suplidor_id");

            migrationBuilder.CreateIndex(
                name: "ix_gastos_terminal_id",
                table: "gastos",
                column: "terminal_id");

            migrationBuilder.CreateIndex(
                name: "ix_orden_compra_lineas_orden_compra_id",
                table: "orden_compra_lineas",
                column: "orden_compra_id");

            migrationBuilder.CreateIndex(
                name: "ix_orden_compra_lineas_producto_id",
                table: "orden_compra_lineas",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_ordenes_compra_almacen_id",
                table: "ordenes_compra",
                column: "almacen_id");

            migrationBuilder.CreateIndex(
                name: "ix_ordenes_compra_estado",
                table: "ordenes_compra",
                column: "estado");

            migrationBuilder.CreateIndex(
                name: "ix_ordenes_compra_numero",
                table: "ordenes_compra",
                column: "numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ordenes_compra_suplidor_id",
                table: "ordenes_compra",
                column: "suplidor_id");

            migrationBuilder.CreateIndex(
                name: "ix_pago_suplidor_aplicaciones_cuenta_id",
                table: "pago_suplidor_aplicaciones",
                column: "cuenta_id");

            migrationBuilder.CreateIndex(
                name: "ix_pago_suplidor_aplicaciones_pago_id",
                table: "pago_suplidor_aplicaciones",
                column: "pago_id");

            migrationBuilder.CreateIndex(
                name: "ix_pagos_suplidor_numero",
                table: "pagos_suplidor",
                column: "numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pagos_suplidor_suplidor_id",
                table: "pagos_suplidor",
                column: "suplidor_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepcion_compra_lineas_producto_id",
                table: "recepcion_compra_lineas",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepcion_compra_lineas_recepcion_id",
                table: "recepcion_compra_lineas",
                column: "recepcion_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_compra_almacen_id",
                table: "recepciones_compra",
                column: "almacen_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_compra_e_ncf",
                table: "recepciones_compra",
                column: "e_ncf",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_compra_numero",
                table: "recepciones_compra",
                column: "numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_compra_orden_compra_id",
                table: "recepciones_compra",
                column: "orden_compra_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_compra_suplidor_id_ncf_suplidor",
                table: "recepciones_compra",
                columns: new[] { "suplidor_id", "ncf_suplidor" });

            migrationBuilder.CreateIndex(
                name: "ix_suplidores_documento",
                table: "suplidores",
                column: "documento",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_suplidores_nombre",
                table: "suplidores",
                column: "nombre");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gastos");

            migrationBuilder.DropTable(
                name: "orden_compra_lineas");

            migrationBuilder.DropTable(
                name: "pago_suplidor_aplicaciones");

            migrationBuilder.DropTable(
                name: "recepcion_compra_lineas");

            migrationBuilder.DropTable(
                name: "categorias_gasto");

            migrationBuilder.DropTable(
                name: "cuentas_pagar");

            migrationBuilder.DropTable(
                name: "pagos_suplidor");

            migrationBuilder.DropTable(
                name: "recepciones_compra");

            migrationBuilder.DropTable(
                name: "ordenes_compra");

            migrationBuilder.DropTable(
                name: "suplidores");

            migrationBuilder.AlterColumn<Guid>(
                name: "terminal_id",
                table: "comprobantes_fiscales",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}

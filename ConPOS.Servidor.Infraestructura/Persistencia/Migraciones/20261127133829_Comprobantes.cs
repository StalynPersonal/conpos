using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Comprobantes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_cuentas_cobrar_ventas_id",
                table: "cuentas_cobrar");

            migrationBuilder.CreateTable(
                name: "configuracion_correo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    servidor = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    puerto = table.Column<int>(type: "integer", nullable: false),
                    usar_ssl = table.Column<bool>(type: "boolean", nullable: false),
                    usuario = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    contrasena_protegida = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    remitente = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    nombre_remitente = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_configuracion_correo", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "notas_debito",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_venta = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    e_ncf_original = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    fecha_venta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    cliente_documento = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    concepto = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    motivo = table.Column<string>(type: "character varying(90)", maxLength: 90, nullable: false),
                    tasa_itbis = table.Column<int>(type: "integer", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    itbis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    e_ncf = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    e_ncf_vence = table.Column<DateOnly>(type: "date", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notas_debito", x => x.id);
                    table.ForeignKey(
                        name: "fk_notas_debito_ventas_venta_id",
                        column: x => x.venta_id,
                        principalTable: "ventas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notas_suplidor",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<long>(type: "bigint", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    suplidor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    fecha_comprobante = table.Column<DateOnly>(type: "date", nullable: false),
                    ncf = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    ncf_modificado = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    tipo_bien_servicio = table.Column<int>(type: "integer", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    itbis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notas_suplidor", x => x.id);
                    table.ForeignKey(
                        name: "fk_notas_suplidor_suplidores_suplidor_id",
                        column: x => x.suplidor_id,
                        principalTable: "suplidores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "nota_suplidor_aplicaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nota_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cuenta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nota_suplidor_aplicaciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_nota_suplidor_aplicaciones_cuentas_pagar_cuenta_id",
                        column: x => x.cuenta_id,
                        principalTable: "cuentas_pagar",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_nota_suplidor_aplicaciones_notas_suplidor_nota_id",
                        column: x => x.nota_id,
                        principalTable: "notas_suplidor",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "nota_suplidor_lineas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nota_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    costo_unitario = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nota_suplidor_lineas", x => x.id);
                    table.ForeignKey(
                        name: "fk_nota_suplidor_lineas_notas_suplidor_nota_id",
                        column: x => x.nota_id,
                        principalTable: "notas_suplidor",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_nota_suplidor_lineas_productos_producto_id",
                        column: x => x.producto_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_nota_suplidor_aplicaciones_cuenta_id",
                table: "nota_suplidor_aplicaciones",
                column: "cuenta_id");

            migrationBuilder.CreateIndex(
                name: "ix_nota_suplidor_aplicaciones_nota_id",
                table: "nota_suplidor_aplicaciones",
                column: "nota_id");

            migrationBuilder.CreateIndex(
                name: "ix_nota_suplidor_lineas_nota_id",
                table: "nota_suplidor_lineas",
                column: "nota_id");

            migrationBuilder.CreateIndex(
                name: "ix_nota_suplidor_lineas_producto_id",
                table: "nota_suplidor_lineas",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_notas_debito_e_ncf",
                table: "notas_debito",
                column: "e_ncf",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notas_debito_numero",
                table: "notas_debito",
                column: "numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notas_debito_venta_id",
                table: "notas_debito",
                column: "venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_notas_suplidor_numero",
                table: "notas_suplidor",
                column: "numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notas_suplidor_suplidor_id_ncf",
                table: "notas_suplidor",
                columns: new[] { "suplidor_id", "ncf" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "configuracion_correo");

            migrationBuilder.DropTable(
                name: "nota_suplidor_aplicaciones");

            migrationBuilder.DropTable(
                name: "nota_suplidor_lineas");

            migrationBuilder.DropTable(
                name: "notas_debito");

            migrationBuilder.DropTable(
                name: "notas_suplidor");

            migrationBuilder.AddForeignKey(
                name: "fk_cuentas_cobrar_ventas_id",
                table: "cuentas_cobrar",
                column: "id",
                principalTable: "ventas",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturacionElectronica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "anulacion_id",
                table: "asignaciones_secuencia",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "anulaciones_secuencia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    desde = table.Column<long>(type: "bigint", nullable: false),
                    hasta = table.Column<long>(type: "bigint", nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    asignacion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rango_id = table.Column<Guid>(type: "uuid", nullable: true),
                    solicitada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    xml = table.Column<string>(type: "text", nullable: true),
                    mensajes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    proximo_intento = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resuelta_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_anulaciones_secuencia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "comprobantes_fiscales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    e_ncf = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    es_resumen = table.Column<bool>(type: "boolean", nullable: false),
                    xml = table.Column<string>(type: "text", nullable: false),
                    xml_resumen = table.Column<string>(type: "text", nullable: true),
                    codigo_seguridad = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    fecha_firma = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    monto_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    rnc_comprador = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    recibido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    track_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    mensajes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    proximo_intento = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    enviado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resuelto_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_comprobantes_fiscales", x => x.id);
                    table.ForeignKey(
                        name: "fk_comprobantes_fiscales_terminales_terminal_id",
                        column: x => x.terminal_id,
                        principalTable: "terminales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "configuracion_fiscal",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ambiente = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    huella_certificado = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    envio_activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_configuracion_fiscal", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_anulaciones_secuencia_estado_proximo_intento",
                table: "anulaciones_secuencia",
                columns: new[] { "estado", "proximo_intento" });

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_fiscales_e_ncf",
                table: "comprobantes_fiscales",
                column: "e_ncf",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_fiscales_estado_proximo_intento",
                table: "comprobantes_fiscales",
                columns: new[] { "estado", "proximo_intento" });

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_fiscales_terminal_id",
                table: "comprobantes_fiscales",
                column: "terminal_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "anulaciones_secuencia");

            migrationBuilder.DropTable(
                name: "comprobantes_fiscales");

            migrationBuilder.DropTable(
                name: "configuracion_fiscal");

            migrationBuilder.DropColumn(
                name: "anulacion_id",
                table: "asignaciones_secuencia");
        }
    }
}

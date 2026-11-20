using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SecuenciasNcf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "e_ncf_vence",
                table: "ventas",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "parametros_secuencia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    habilitado = table.Column<bool>(type: "boolean", nullable: false),
                    cantidad = table.Column<int>(type: "integer", nullable: false),
                    umbral = table.Column<int>(type: "integer", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_parametros_secuencia", x => x.id);
                    table.ForeignKey(
                        name: "fk_parametros_secuencia_terminales_terminal_id",
                        column: x => x.terminal_id,
                        principalTable: "terminales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rangos_secuencia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    desde = table.Column<long>(type: "bigint", nullable: false),
                    hasta = table.Column<long>(type: "bigint", nullable: false),
                    vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    siguiente_libre = table.Column<long>(type: "bigint", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rangos_secuencia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "asignaciones_secuencia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    solicitud_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rango_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    desde = table.Column<long>(type: "bigint", nullable: false),
                    hasta = table.Column<long>(type: "bigint", nullable: false),
                    vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    asignada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    usadas = table.Column<long>(type: "bigint", nullable: false),
                    ultima_usada = table.Column<long>(type: "bigint", nullable: true),
                    ultima_reportada = table.Column<long>(type: "bigint", nullable: true),
                    inciertas = table.Column<long>(type: "bigint", nullable: true),
                    anular_desde = table.Column<long>(type: "bigint", nullable: true),
                    anular_hasta = table.Column<long>(type: "bigint", nullable: true),
                    conciliada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    conciliada_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asignaciones_secuencia", x => x.id);
                    table.ForeignKey(
                        name: "fk_asignaciones_secuencia_rangos_secuencia_rango_id",
                        column: x => x.rango_id,
                        principalTable: "rangos_secuencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asignaciones_secuencia_terminales_terminal_id",
                        column: x => x.terminal_id,
                        principalTable: "terminales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ventas_e_ncf",
                table: "ventas",
                column: "e_ncf",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asignaciones_secuencia_estado",
                table: "asignaciones_secuencia",
                column: "estado");

            migrationBuilder.CreateIndex(
                name: "ix_asignaciones_secuencia_rango_id",
                table: "asignaciones_secuencia",
                column: "rango_id");

            migrationBuilder.CreateIndex(
                name: "ix_asignaciones_secuencia_solicitud_id",
                table: "asignaciones_secuencia",
                column: "solicitud_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asignaciones_secuencia_terminal_id_tipo_desde",
                table: "asignaciones_secuencia",
                columns: new[] { "terminal_id", "tipo", "desde" });

            migrationBuilder.CreateIndex(
                name: "ix_parametros_secuencia_terminal_id",
                table: "parametros_secuencia",
                column: "terminal_id");

            migrationBuilder.CreateIndex(
                name: "ix_parametros_secuencia_tipo_terminal_id",
                table: "parametros_secuencia",
                columns: new[] { "tipo", "terminal_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_rangos_secuencia_tipo_desde",
                table: "rangos_secuencia",
                columns: new[] { "tipo", "desde" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asignaciones_secuencia");

            migrationBuilder.DropTable(
                name: "parametros_secuencia");

            migrationBuilder.DropTable(
                name: "rangos_secuencia");

            migrationBuilder.DropIndex(
                name: "ix_ventas_e_ncf",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "e_ncf_vence",
                table: "ventas");
        }
    }
}

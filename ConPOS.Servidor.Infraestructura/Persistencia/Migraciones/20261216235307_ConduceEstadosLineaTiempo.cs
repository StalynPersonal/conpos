using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConduceEstadosLineaTiempo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "conduce_movimientos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conduce_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    usuario = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    detalle = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    secuencia_entrega = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conduce_movimientos", x => x.id);
                    table.ForeignKey(
                        name: "fk_conduce_movimientos_conduces_conduce_id",
                        column: x => x.conduce_id,
                        principalTable: "conduces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_conduce_movimientos_conduce_id_fecha",
                table: "conduce_movimientos",
                columns: new[] { "conduce_id", "fecha" });

            // Estados nuevos: Abierto y Parcial pasan a Pendiente (Cerrado se queda). La línea de tiempo de los conduces
            // existentes se arma con su creación (cajero de la venta) y sus entregas ya registradas.
            migrationBuilder.Sql("""
                UPDATE conduces SET estado = 'Pendiente' WHERE estado IN ('Abierto', 'Parcial');

                INSERT INTO conduce_movimientos (id, conduce_id, fecha, tipo, estado, usuario, detalle, secuencia_entrega)
                SELECT gen_random_uuid(), c.id, c.fecha, 'Creado', 'Pendiente', COALESCE(NULLIF(v.usuario, ''), 'caja'), NULL, NULL
                FROM conduces c LEFT JOIN ventas v ON v.id = c.venta_id;

                INSERT INTO conduce_movimientos (id, conduce_id, fecha, tipo, estado, usuario, detalle, secuencia_entrega)
                SELECT gen_random_uuid(), e.conduce_id, e.fecha, 'Entrega',
                       CASE WHEN c.estado = 'Cerrado' AND e.secuencia = (SELECT max(x.secuencia) FROM conduce_entregas x WHERE x.conduce_id = e.conduce_id)
                            THEN 'Cerrado' ELSE 'Pendiente' END,
                       e.usuario,
                       left('Entregó ' || e.detalle || ' · Recibió: ' || e.recibido_por || COALESCE(' · Céd. ' || e.cedula, ''), 1000),
                       e.secuencia
                FROM conduce_entregas e JOIN conduces c ON c.id = e.conduce_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "conduce_movimientos");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FuncionesCaja : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "change_version",
                table: "suplidores",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<bool>(
                name: "eliminado",
                table: "suplidores",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "suplidor_id",
                table: "movimientos_caja",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "anulada_en",
                table: "cotizaciones",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "anulada_por",
                table: "cotizaciones",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_anulacion",
                table: "cotizaciones",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cliente_equivalencias",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cliente_equivalencias", x => x.id);
                    table.ForeignKey(
                        name: "fk_cliente_equivalencias_clientes_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Los suplidores que ya existían reciben su versión: así llegan a las cajas en la primera sincronización.
            migrationBuilder.Sql("UPDATE suplidores SET change_version = nextval('sync_version');");

            migrationBuilder.CreateIndex(
                name: "ix_suplidores_change_version",
                table: "suplidores",
                column: "change_version");

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_caja_suplidor_id",
                table: "movimientos_caja",
                column: "suplidor_id");

            migrationBuilder.CreateIndex(
                name: "ix_cliente_equivalencias_cliente_id",
                table: "cliente_equivalencias",
                column: "cliente_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cliente_equivalencias");

            migrationBuilder.DropIndex(
                name: "ix_suplidores_change_version",
                table: "suplidores");

            migrationBuilder.DropIndex(
                name: "ix_movimientos_caja_suplidor_id",
                table: "movimientos_caja");

            migrationBuilder.DropColumn(
                name: "change_version",
                table: "suplidores");

            migrationBuilder.DropColumn(
                name: "eliminado",
                table: "suplidores");

            migrationBuilder.DropColumn(
                name: "suplidor_id",
                table: "movimientos_caja");

            migrationBuilder.DropColumn(
                name: "anulada_en",
                table: "cotizaciones");

            migrationBuilder.DropColumn(
                name: "anulada_por",
                table: "cotizaciones");

            migrationBuilder.DropColumn(
                name: "motivo_anulacion",
                table: "cotizaciones");
        }
    }
}

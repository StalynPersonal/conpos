using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Kits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "es_kit",
                table: "productos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "origen_linea_id",
                table: "movimientos_inventario",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "producto_componentes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    componente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    change_version = table.Column<long>(type: "bigint", nullable: false),
                    eliminado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_producto_componentes", x => x.id);
                    table.ForeignKey(
                        name: "fk_producto_componentes_productos_componente_id",
                        column: x => x.componente_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_producto_componentes_productos_kit_id",
                        column: x => x.kit_id,
                        principalTable: "productos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_inventario_origen_linea_id",
                table: "movimientos_inventario",
                column: "origen_linea_id");

            migrationBuilder.CreateIndex(
                name: "ix_producto_componentes_change_version",
                table: "producto_componentes",
                column: "change_version");

            migrationBuilder.CreateIndex(
                name: "ix_producto_componentes_componente_id",
                table: "producto_componentes",
                column: "componente_id");

            migrationBuilder.CreateIndex(
                name: "ix_producto_componentes_kit_id_componente_id",
                table: "producto_componentes",
                columns: new[] { "kit_id", "componente_id" },
                unique: true,
                filter: "eliminado = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "producto_componentes");

            migrationBuilder.DropIndex(
                name: "ix_movimientos_inventario_origen_linea_id",
                table: "movimientos_inventario");

            migrationBuilder.DropColumn(
                name: "es_kit",
                table: "productos");

            migrationBuilder.DropColumn(
                name: "origen_linea_id",
                table: "movimientos_inventario");
        }
    }
}

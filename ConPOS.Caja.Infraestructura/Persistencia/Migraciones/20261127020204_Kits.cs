using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Kits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EsKit",
                table: "productos",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "OrigenLineaId",
                table: "movimientos_inventario",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "producto_componentes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    KitId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ComponenteId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Cantidad = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_producto_componentes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_producto_componentes_productos_KitId",
                        column: x => x.KitId,
                        principalTable: "productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_movimientos_inventario_OrigenLineaId",
                table: "movimientos_inventario",
                column: "OrigenLineaId");

            migrationBuilder.CreateIndex(
                name: "IX_producto_componentes_KitId",
                table: "producto_componentes",
                column: "KitId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "producto_componentes");

            migrationBuilder.DropIndex(
                name: "IX_movimientos_inventario_OrigenLineaId",
                table: "movimientos_inventario");

            migrationBuilder.DropColumn(
                name: "EsKit",
                table: "productos");

            migrationBuilder.DropColumn(
                name: "OrigenLineaId",
                table: "movimientos_inventario");
        }
    }
}

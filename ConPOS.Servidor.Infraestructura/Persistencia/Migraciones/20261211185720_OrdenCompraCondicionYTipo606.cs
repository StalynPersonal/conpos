using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class OrdenCompraCondicionYTipo606 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Órdenes existentes: contado y "costo de venta" (606 = 9), valores válidos por defecto.
            migrationBuilder.AddColumn<string>(
                name: "condicion",
                table: "ordenes_compra",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Contado");

            migrationBuilder.AddColumn<int>(
                name: "tipo_bien_servicio",
                table: "ordenes_compra",
                type: "integer",
                nullable: false,
                defaultValue: 9);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "condicion",
                table: "ordenes_compra");

            migrationBuilder.DropColumn(
                name: "tipo_bien_servicio",
                table: "ordenes_compra");
        }
    }
}

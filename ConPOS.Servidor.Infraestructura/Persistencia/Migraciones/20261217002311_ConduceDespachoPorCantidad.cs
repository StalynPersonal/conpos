using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConduceDespachoPorCantidad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "en_camino",
                table: "conduce_lineas",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            // Los conduces que ya estaban despachados se despacharon completos (antes no se indicaba cantidad).
            migrationBuilder.Sql("""
                UPDATE conduce_lineas l SET en_camino = l.cantidad - l.entregada
                FROM conduces c WHERE c.id = l.conduce_id AND c.estado = 'Despachado';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "en_camino",
                table: "conduce_lineas");
        }
    }
}

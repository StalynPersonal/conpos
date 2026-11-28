using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class IndicesTrigramas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(
                name: "ix_productos_codigo1",
                table: "productos",
                newName: "ix_productos_codigo_trgm");

            migrationBuilder.CreateIndex(
                name: "ix_productos_nombre_trgm",
                table: "productos",
                column: "nombre")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_productos_nombre_trgm",
                table: "productos");

            migrationBuilder.RenameIndex(
                name: "ix_productos_codigo_trgm",
                table: "productos",
                newName: "ix_productos_codigo1");
        }
    }
}

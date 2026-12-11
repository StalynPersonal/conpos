using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ModoPosTerminal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "modo_pos",
                table: "terminales",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Clasico");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "modo_pos",
                table: "terminales");
        }
    }
}

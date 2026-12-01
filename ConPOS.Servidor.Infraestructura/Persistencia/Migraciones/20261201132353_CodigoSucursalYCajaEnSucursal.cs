using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CodigoSucursalYCajaEnSucursal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "numero_en_sucursal",
                table: "terminales",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "codigo",
                table: "sucursales",
                type: "character varying(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "01");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "numero_en_sucursal",
                table: "terminales");

            migrationBuilder.DropColumn(
                name: "codigo",
                table: "sucursales");
        }
    }
}

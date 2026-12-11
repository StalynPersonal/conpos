using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TelefonoCorreoSucursal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EmpresaCorreo",
                table: "configuracion",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SucursalCorreo",
                table: "configuracion",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SucursalTelefono",
                table: "configuracion",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmpresaCorreo",
                table: "configuracion");

            migrationBuilder.DropColumn(
                name: "SucursalCorreo",
                table: "configuracion");

            migrationBuilder.DropColumn(
                name: "SucursalTelefono",
                table: "configuracion");
        }
    }
}

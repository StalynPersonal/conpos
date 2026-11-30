using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class QuitaDescuentoMaximoEmpresa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DescuentoMaximoSinAutorizacion",
                table: "parametros");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DescuentoMaximoSinAutorizacion",
                table: "parametros",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);
        }
    }
}

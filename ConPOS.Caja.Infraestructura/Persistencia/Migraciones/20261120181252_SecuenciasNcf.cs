using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SecuenciasNcf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ENcfVence",
                table: "ventas",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "secuencias_ncf",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Tipo = table.Column<int>(type: "INTEGER", nullable: false),
                    Desde = table.Column<long>(type: "INTEGER", nullable: false),
                    Hasta = table.Column<long>(type: "INTEGER", nullable: false),
                    Siguiente = table.Column<long>(type: "INTEGER", nullable: false),
                    Vencimiento = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    RecibidaEn = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_secuencias_ncf", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ventas_ENcf",
                table: "ventas",
                column: "ENcf",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_secuencias_ncf_Tipo_Vencimiento",
                table: "secuencias_ncf",
                columns: new[] { "Tipo", "Vencimiento" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "secuencias_ncf");

            migrationBuilder.DropIndex(
                name: "IX_ventas_ENcf",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "ENcfVence",
                table: "ventas");
        }
    }
}

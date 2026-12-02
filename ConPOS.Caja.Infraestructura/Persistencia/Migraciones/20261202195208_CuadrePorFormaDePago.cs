using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CuadrePorFormaDePago : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CuadradoEn",
                table: "turnos",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CuadradoPor",
                table: "turnos",
                type: "TEXT",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "turno_cuadre_metodos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TurnoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Metodo = table.Column<int>(type: "INTEGER", nullable: false),
                    Esperado = table.Column<long>(type: "INTEGER", nullable: false),
                    Declarado = table.Column<long>(type: "INTEGER", nullable: false),
                    Contado = table.Column<long>(type: "INTEGER", nullable: true),
                    Diferencia = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_turno_cuadre_metodos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_turno_cuadre_metodos_turnos_TurnoId",
                        column: x => x.TurnoId,
                        principalTable: "turnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_turno_cuadre_metodos_TurnoId",
                table: "turno_cuadre_metodos",
                column: "TurnoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "turno_cuadre_metodos");

            migrationBuilder.DropColumn(
                name: "CuadradoEn",
                table: "turnos");

            migrationBuilder.DropColumn(
                name: "CuadradoPor",
                table: "turnos");
        }
    }
}

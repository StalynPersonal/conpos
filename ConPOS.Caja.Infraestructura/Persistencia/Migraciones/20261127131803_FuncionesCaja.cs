using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FuncionesCaja : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SuplidorId",
                table: "movimientos_caja",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "AnuladaEn",
                table: "cotizaciones",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnuladaPor",
                table: "cotizaciones",
                type: "TEXT",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoAnulacion",
                table: "cotizaciones",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "suplidores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Documento = table.Column<string>(type: "TEXT", maxLength: 11, nullable: true),
                    Telefono = table.Column<string>(type: "TEXT", nullable: true),
                    Correo = table.Column<string>(type: "TEXT", nullable: true),
                    Direccion = table.Column<string>(type: "TEXT", nullable: true),
                    DiasCredito = table.Column<int>(type: "INTEGER", nullable: false),
                    Informal = table.Column<bool>(type: "INTEGER", nullable: false),
                    Activo = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suplidores", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ventas_suspendidas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    Usuario = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    Cliente = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Total = table.Column<long>(type: "INTEGER", nullable: false),
                    Articulos = table.Column<int>(type: "INTEGER", nullable: false),
                    Nota = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Datos = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ventas_suspendidas", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_movimientos_caja_SuplidorId",
                table: "movimientos_caja",
                column: "SuplidorId");

            migrationBuilder.CreateIndex(
                name: "IX_suplidores_Nombre",
                table: "suplidores",
                column: "Nombre");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "suplidores");

            migrationBuilder.DropTable(
                name: "ventas_suspendidas");

            migrationBuilder.DropIndex(
                name: "IX_movimientos_caja_SuplidorId",
                table: "movimientos_caja");

            migrationBuilder.DropColumn(
                name: "SuplidorId",
                table: "movimientos_caja");

            migrationBuilder.DropColumn(
                name: "AnuladaEn",
                table: "cotizaciones");

            migrationBuilder.DropColumn(
                name: "AnuladaPor",
                table: "cotizaciones");

            migrationBuilder.DropColumn(
                name: "MotivoAnulacion",
                table: "cotizaciones");
        }
    }
}

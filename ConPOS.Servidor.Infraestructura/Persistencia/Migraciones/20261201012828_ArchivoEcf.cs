using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ArchivoEcf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "exportado_en",
                table: "comprobantes_fiscales",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_comprobantes_fiscales_estado_exportado_en",
                table: "comprobantes_fiscales",
                columns: new[] { "estado", "exportado_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_comprobantes_fiscales_estado_exportado_en",
                table: "comprobantes_fiscales");

            migrationBuilder.DropColumn(
                name: "exportado_en",
                table: "comprobantes_fiscales");
        }
    }
}

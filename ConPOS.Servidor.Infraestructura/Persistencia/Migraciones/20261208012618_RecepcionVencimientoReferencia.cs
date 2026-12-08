using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RecepcionVencimientoReferencia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "referencia",
                table: "recepciones_compra",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_vencimiento",
                table: "recepcion_compra_lineas",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_recepcion_compra_lineas_fecha_vencimiento",
                table: "recepcion_compra_lineas",
                column: "fecha_vencimiento");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_recepcion_compra_lineas_fecha_vencimiento",
                table: "recepcion_compra_lineas");

            migrationBuilder.DropColumn(
                name: "referencia",
                table: "recepciones_compra");

            migrationBuilder.DropColumn(
                name: "fecha_vencimiento",
                table: "recepcion_compra_lineas");
        }
    }
}

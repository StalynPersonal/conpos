using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturacionElectronica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CertificadoHuella",
                table: "parametros",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AmbienteDgii",
                table: "configuracion",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "comprobantes_fiscales",
                columns: table => new
                {
                    VentaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ENcf = table.Column<string>(type: "TEXT", maxLength: 13, nullable: false),
                    Tipo = table.Column<int>(type: "INTEGER", nullable: false),
                    Estado = table.Column<int>(type: "INTEGER", nullable: false),
                    EsResumen = table.Column<bool>(type: "INTEGER", nullable: false),
                    Xml = table.Column<string>(type: "TEXT", nullable: true),
                    XmlResumen = table.Column<string>(type: "TEXT", nullable: true),
                    CodigoSeguridad = table.Column<string>(type: "TEXT", maxLength: 6, nullable: true),
                    FechaFirma = table.Column<long>(type: "INTEGER", nullable: true),
                    Mensajes = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    IntentosFirma = table.Column<int>(type: "INTEGER", nullable: false),
                    ActualizadoEn = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_comprobantes_fiscales", x => x.VentaId);
                    table.ForeignKey(
                        name: "FK_comprobantes_fiscales_ventas_VentaId",
                        column: x => x.VentaId,
                        principalTable: "ventas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_comprobantes_fiscales_ENcf",
                table: "comprobantes_fiscales",
                column: "ENcf",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_comprobantes_fiscales_Estado",
                table: "comprobantes_fiscales",
                column: "Estado");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "comprobantes_fiscales");

            migrationBuilder.DropColumn(
                name: "CertificadoHuella",
                table: "parametros");

            migrationBuilder.DropColumn(
                name: "AmbienteDgii",
                table: "configuracion");
        }
    }
}

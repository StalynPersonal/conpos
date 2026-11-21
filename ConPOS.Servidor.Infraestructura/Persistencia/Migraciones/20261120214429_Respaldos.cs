using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Respaldos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "configuracion_respaldo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    hora = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    carpeta_principal = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                    carpeta_secundaria = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                    dias_retencion = table.Column<int>(type: "integer", nullable: false),
                    ultimo_intento = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ultimo_exitoso = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ultimo_archivo = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                    ultimo_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_configuracion_respaldo", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "configuracion_respaldo");
        }
    }
}

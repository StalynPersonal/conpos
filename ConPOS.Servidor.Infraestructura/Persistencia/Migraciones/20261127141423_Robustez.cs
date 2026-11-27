using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Robustez : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AddColumn<string>(
                name: "datos",
                table: "operaciones_recibidas",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "error_tecnico",
                table: "operaciones_recibidas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reprocesada_en",
                table: "operaciones_recibidas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reprocesada_por",
                table: "operaciones_recibidas",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_productos_codigo1",
                table: "productos",
                column: "codigo")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_productos_codigo1",
                table: "productos");

            migrationBuilder.DropColumn(
                name: "datos",
                table: "operaciones_recibidas");

            migrationBuilder.DropColumn(
                name: "error_tecnico",
                table: "operaciones_recibidas");

            migrationBuilder.DropColumn(
                name: "reprocesada_en",
                table: "operaciones_recibidas");

            migrationBuilder.DropColumn(
                name: "reprocesada_por",
                table: "operaciones_recibidas");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FormasPago : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                table: "venta_pagos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forma_pago_nombre",
                table: "venta_pagos",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                table: "turno_cuadre_metodos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nombre",
                table: "turno_cuadre_metodos",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                table: "abonos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forma_pago_nombre",
                table: "abonos",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "formas_pago",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modificado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    change_version = table.Column<long>(type: "bigint", nullable: false),
                    eliminado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_formas_pago", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_formas_pago_change_version",
                table: "formas_pago",
                column: "change_version");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "formas_pago");

            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                table: "venta_pagos");

            migrationBuilder.DropColumn(
                name: "forma_pago_nombre",
                table: "venta_pagos");

            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                table: "turno_cuadre_metodos");

            migrationBuilder.DropColumn(
                name: "nombre",
                table: "turno_cuadre_metodos");

            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                table: "abonos");

            migrationBuilder.DropColumn(
                name: "forma_pago_nombre",
                table: "abonos");
        }
    }
}

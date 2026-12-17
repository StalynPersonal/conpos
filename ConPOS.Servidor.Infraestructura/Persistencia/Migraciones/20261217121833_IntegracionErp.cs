using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Servidor.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class IntegracionErp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "enviado_erp",
                table: "ventas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "error_erp",
                table: "ventas",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_envio_erp",
                table: "ventas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia_erp",
                table: "ventas",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "enviado_erp",
                table: "recepciones_compra",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "error_erp",
                table: "recepciones_compra",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_envio_erp",
                table: "recepciones_compra",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia_erp",
                table: "recepciones_compra",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "enviado_erp",
                table: "pagos_suplidor",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "error_erp",
                table: "pagos_suplidor",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_envio_erp",
                table: "pagos_suplidor",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia_erp",
                table: "pagos_suplidor",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "enviado_erp",
                table: "gastos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "error_erp",
                table: "gastos",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_envio_erp",
                table: "gastos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia_erp",
                table: "gastos",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "enviado_erp",
                table: "devoluciones",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "error_erp",
                table: "devoluciones",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_envio_erp",
                table: "devoluciones",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia_erp",
                table: "devoluciones",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "enviado_erp",
                table: "abonos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "error_erp",
                table: "abonos",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_envio_erp",
                table: "abonos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia_erp",
                table: "abonos",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_ventas_enviado_erp",
                table: "ventas",
                column: "enviado_erp");

            migrationBuilder.CreateIndex(
                name: "ix_recepciones_compra_enviado_erp",
                table: "recepciones_compra",
                column: "enviado_erp");

            migrationBuilder.CreateIndex(
                name: "ix_pagos_suplidor_enviado_erp",
                table: "pagos_suplidor",
                column: "enviado_erp");

            migrationBuilder.CreateIndex(
                name: "ix_gastos_enviado_erp",
                table: "gastos",
                column: "enviado_erp");

            migrationBuilder.CreateIndex(
                name: "ix_devoluciones_enviado_erp",
                table: "devoluciones",
                column: "enviado_erp");

            migrationBuilder.CreateIndex(
                name: "ix_abonos_enviado_erp",
                table: "abonos",
                column: "enviado_erp");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_ventas_enviado_erp",
                table: "ventas");

            migrationBuilder.DropIndex(
                name: "ix_recepciones_compra_enviado_erp",
                table: "recepciones_compra");

            migrationBuilder.DropIndex(
                name: "ix_pagos_suplidor_enviado_erp",
                table: "pagos_suplidor");

            migrationBuilder.DropIndex(
                name: "ix_gastos_enviado_erp",
                table: "gastos");

            migrationBuilder.DropIndex(
                name: "ix_devoluciones_enviado_erp",
                table: "devoluciones");

            migrationBuilder.DropIndex(
                name: "ix_abonos_enviado_erp",
                table: "abonos");

            migrationBuilder.DropColumn(
                name: "enviado_erp",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "error_erp",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "fecha_envio_erp",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "referencia_erp",
                table: "ventas");

            migrationBuilder.DropColumn(
                name: "enviado_erp",
                table: "recepciones_compra");

            migrationBuilder.DropColumn(
                name: "error_erp",
                table: "recepciones_compra");

            migrationBuilder.DropColumn(
                name: "fecha_envio_erp",
                table: "recepciones_compra");

            migrationBuilder.DropColumn(
                name: "referencia_erp",
                table: "recepciones_compra");

            migrationBuilder.DropColumn(
                name: "enviado_erp",
                table: "pagos_suplidor");

            migrationBuilder.DropColumn(
                name: "error_erp",
                table: "pagos_suplidor");

            migrationBuilder.DropColumn(
                name: "fecha_envio_erp",
                table: "pagos_suplidor");

            migrationBuilder.DropColumn(
                name: "referencia_erp",
                table: "pagos_suplidor");

            migrationBuilder.DropColumn(
                name: "enviado_erp",
                table: "gastos");

            migrationBuilder.DropColumn(
                name: "error_erp",
                table: "gastos");

            migrationBuilder.DropColumn(
                name: "fecha_envio_erp",
                table: "gastos");

            migrationBuilder.DropColumn(
                name: "referencia_erp",
                table: "gastos");

            migrationBuilder.DropColumn(
                name: "enviado_erp",
                table: "devoluciones");

            migrationBuilder.DropColumn(
                name: "error_erp",
                table: "devoluciones");

            migrationBuilder.DropColumn(
                name: "fecha_envio_erp",
                table: "devoluciones");

            migrationBuilder.DropColumn(
                name: "referencia_erp",
                table: "devoluciones");

            migrationBuilder.DropColumn(
                name: "enviado_erp",
                table: "abonos");

            migrationBuilder.DropColumn(
                name: "error_erp",
                table: "abonos");

            migrationBuilder.DropColumn(
                name: "fecha_envio_erp",
                table: "abonos");

            migrationBuilder.DropColumn(
                name: "referencia_erp",
                table: "abonos");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConPOS.Caja.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "categorias",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", nullable: false),
                    Activa = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_categorias", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "configuracion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    TerminalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    NumeroCaja = table.Column<int>(type: "INTEGER", nullable: false),
                    EmpresaNombre = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    EmpresaRnc = table.Column<string>(type: "TEXT", maxLength: 11, nullable: false),
                    SucursalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SucursalNombre = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    AlmacenId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UrlServidor = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    SecretoProtegido = table.Column<byte[]>(type: "BLOB", nullable: false),
                    RegistradaEn = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_configuracion", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "existencias_conocidas",
                columns: table => new
                {
                    ProductoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AlmacenId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CantidadServidor = table.Column<long>(type: "INTEGER", nullable: false),
                    VersionServidor = table.Column<long>(type: "INTEGER", nullable: false),
                    ActualizadaEn = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_existencias_conocidas", x => new { x.ProductoId, x.AlmacenId });
                });

            migrationBuilder.CreateTable(
                name: "listas_precio",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", nullable: false),
                    EsPredeterminada = table.Column<bool>(type: "INTEGER", nullable: false),
                    Activa = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listas_precio", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "marcas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", nullable: false),
                    Activa = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_marcas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "movimientos_inventario",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AlmacenId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Tipo = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Cantidad = table.Column<long>(type: "INTEGER", nullable: false),
                    Referencia = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Usuario = table.Column<string>(type: "TEXT", nullable: true),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    Sincronizado = table.Column<bool>(type: "INTEGER", nullable: false),
                    SincronizadoEn = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_movimientos_inventario", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "productos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Codigo = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    CodigoBarras = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Descripcion = table.Column<string>(type: "TEXT", nullable: true),
                    CategoriaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MarcaId = table.Column<Guid>(type: "TEXT", nullable: true),
                    UnidadBaseId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TasaItbis = table.Column<int>(type: "INTEGER", nullable: false),
                    StockMinimo = table.Column<long>(type: "INTEGER", nullable: false),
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
                    table.PrimaryKey("PK_productos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "registros_auditoria",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Fecha = table.Column<long>(type: "INTEGER", nullable: false),
                    Usuario = table.Column<string>(type: "TEXT", nullable: true),
                    TerminalId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Operacion = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Entidad = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    EntidadId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ValoresAnteriores = table.Column<string>(type: "TEXT", nullable: true),
                    ValoresNuevos = table.Column<string>(type: "TEXT", nullable: true),
                    Motivo = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_registros_auditoria", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "roles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Descripcion = table.Column<string>(type: "TEXT", nullable: true),
                    EsSistema = table.Column<bool>(type: "INTEGER", nullable: false),
                    permisos = table.Column<string>(type: "TEXT", nullable: false),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "unidades",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Codigo = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    PermiteDecimales = table.Column<bool>(type: "INTEGER", nullable: false),
                    Activa = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_unidades", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "usuarios",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    NombreUsuario = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    NombreCompleto = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    HashContrasena = table.Column<string>(type: "TEXT", nullable: false),
                    HashPin = table.Column<string>(type: "TEXT", nullable: true),
                    RolId = table.Column<Guid>(type: "TEXT", nullable: false),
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
                    table.PrimaryKey("PK_usuarios", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "producto_conversiones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UnidadId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Factor = table.Column<long>(type: "INTEGER", nullable: false),
                    CodigoBarras = table.Column<string>(type: "TEXT", nullable: true),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_producto_conversiones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_producto_conversiones_productos_ProductoId",
                        column: x => x.ProductoId,
                        principalTable: "productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "producto_precios",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductoId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ListaPrecioId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CantidadMinima = table.Column<long>(type: "INTEGER", nullable: false),
                    Precio = table.Column<long>(type: "INTEGER", nullable: false),
                    Etiqueta = table.Column<string>(type: "TEXT", nullable: true),
                    CreadoEn = table.Column<long>(type: "INTEGER", nullable: false),
                    CreadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ModificadoEn = table.Column<long>(type: "INTEGER", nullable: true),
                    ModificadoPor = table.Column<string>(type: "TEXT", nullable: true),
                    ChangeVersion = table.Column<long>(type: "INTEGER", nullable: false),
                    Eliminado = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_producto_precios", x => x.Id);
                    table.ForeignKey(
                        name: "FK_producto_precios_productos_ProductoId",
                        column: x => x.ProductoId,
                        principalTable: "productos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_movimientos_inventario_ProductoId_AlmacenId_Sincronizado",
                table: "movimientos_inventario",
                columns: new[] { "ProductoId", "AlmacenId", "Sincronizado" });

            migrationBuilder.CreateIndex(
                name: "IX_producto_conversiones_CodigoBarras",
                table: "producto_conversiones",
                column: "CodigoBarras");

            migrationBuilder.CreateIndex(
                name: "IX_producto_conversiones_ProductoId",
                table: "producto_conversiones",
                column: "ProductoId");

            migrationBuilder.CreateIndex(
                name: "IX_producto_precios_ProductoId",
                table: "producto_precios",
                column: "ProductoId");

            migrationBuilder.CreateIndex(
                name: "IX_productos_Codigo",
                table: "productos",
                column: "Codigo");

            migrationBuilder.CreateIndex(
                name: "IX_productos_CodigoBarras",
                table: "productos",
                column: "CodigoBarras");

            migrationBuilder.CreateIndex(
                name: "IX_productos_Nombre",
                table: "productos",
                column: "Nombre");

            migrationBuilder.CreateIndex(
                name: "IX_registros_auditoria_Fecha",
                table: "registros_auditoria",
                column: "Fecha");

            migrationBuilder.CreateIndex(
                name: "IX_usuarios_NombreUsuario",
                table: "usuarios",
                column: "NombreUsuario");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "categorias");

            migrationBuilder.DropTable(
                name: "configuracion");

            migrationBuilder.DropTable(
                name: "existencias_conocidas");

            migrationBuilder.DropTable(
                name: "listas_precio");

            migrationBuilder.DropTable(
                name: "marcas");

            migrationBuilder.DropTable(
                name: "movimientos_inventario");

            migrationBuilder.DropTable(
                name: "producto_conversiones");

            migrationBuilder.DropTable(
                name: "producto_precios");

            migrationBuilder.DropTable(
                name: "registros_auditoria");

            migrationBuilder.DropTable(
                name: "roles");

            migrationBuilder.DropTable(
                name: "unidades");

            migrationBuilder.DropTable(
                name: "usuarios");

            migrationBuilder.DropTable(
                name: "productos");
        }
    }
}

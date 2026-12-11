# Fuentes de los manuales

Aquí viven las fuentes **Markdown** de los manuales de ConPOS y el conversor a Word (`.docx`).
Edite el `.md`, regenere el `.docx` y la carpeta `documentacion\` queda actualizada.

## Qué genera cada fuente

| Fuente (`.md`) | Word (`documentacion\*.docx`) | Para quién |
|---|---|---|
| `instalacion.md` | `MANUAL_INSTALACION.docx` | Cliente / técnico que instala |
| `caja.md` | `MANUAL_CAJA.docx` | Cajero (uso de la caja) |
| `servidor.md` | `MANUAL_SERVIDOR.docx` | Administrador (uso del panel) |
| `proveedor.md` | `GUIA_PROVEEDOR.docx` | Proveedor / desarrollador (no se entrega al cliente) |
| `basedatos.md` | `MANUAL_BASEDATOS.docx` | Proveedor / desarrollador — diccionario de datos (no se entrega al cliente) |

El `MANUAL_PRUEBAS.txt` es un documento aparte (pruebas) y no se genera desde aquí.

## Regenerar los Word

Requiere Node.js. La primera vez, instale la dependencia:

```
cd documentacion\fuentes
npm install
```

Luego, desde esta carpeta:

```
node md2docx.js instalacion.md ..\MANUAL_INSTALACION.docx
node md2docx.js caja.md        ..\MANUAL_CAJA.docx
node md2docx.js servidor.md    ..\MANUAL_SERVIDOR.docx
node md2docx.js proveedor.md   ..\GUIA_PROVEEDOR.docx
node md2docx.js basedatos.md   ..\MANUAL_BASEDATOS.docx
```

## Qué va en el paquete del cliente

`instaladores\empaquetar.ps1` copia al paquete **solo** los tres manuales de usuario
(`MANUAL_INSTALACION`, `MANUAL_CAJA`, `MANUAL_SERVIDOR`). La `GUIA_PROVEEDOR.docx`,
el `MANUAL_BASEDATOS.docx` y el `MANUAL_PRUEBAS.txt` se quedan en el repositorio.

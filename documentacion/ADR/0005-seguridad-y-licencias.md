# ADR 0005 — Seguridad, auditoría y licencia por caja

**Estado:** aceptada (fase 3)

## Usuarios y contraseñas
- Las contraseñas y los PIN se guardan con PBKDF2-SHA256 (100.000 iteraciones y sal aleatoria),
  mediante `HasherContrasena` en `ConPOS.Comun.Dominio`. El servidor y la caja usan el mismo algoritmo.
- La caja recibe los **hashes** (nunca las contraseñas) para poder iniciar sesión sin conexión.
  Un usuario desactivado en el servidor se bloquea en la caja en la siguiente sincronización.
- Permisos: catálogo fijo de códigos (`Permisos`); cada rol guarda su lista. Hay 4 roles iniciales
  (Administrador, Supervisor, Cajero y Almacén). En el panel, cada permiso es una política de autorización.

## Autenticación
- Panel `/admin`: cookie (`ConPOS.Admin`, HttpOnly, SameSite=Strict, 10 h con renovación).
  El endpoint de login solo redirige a rutas locales, para evitar redirecciones abiertas.
- Cajas: cada caja tiene un **secreto** de 256 bits que se entrega una sola vez al registrarla.
  - El servidor guarda solo su hash SHA-256.
  - La caja lo guarda cifrado con DPAPI (alcance LocalMachine), así que no sirve si se copia la base a otra PC.
  - Con ese secreto la caja obtiene un JWT (HS256, 8 h). La clave de firma se genera sola y se guarda
    en `C:\ProgramData\ConPOS\Servidor\clave-jwt.key`.
- El registro de una caja exige un código de un solo uso, que vence en 24 horas y lo genera el administrador.

## Auditoría y sincronización
- `InterceptorAuditoria`, un interceptor de EF Core, actúa en cada guardado:
  - Completa quién y cuándo creó o modificó cada registro.
  - Escribe `registros_auditoria` con los valores anteriores y nuevos (jsonb). Los campos con Hash o
    Secreto se guardan como `***`.
  - Asigna `ChangeVersion` desde la secuencia global `sync_version` a las entidades sincronizables.
    Las cajas usarán ese valor para descargar solo lo que cambió (fase 7).
  - Convierte los borrados de entidades sincronizables en borrado lógico (`Eliminado`).

## Licencia por caja
- El proveedor firma un archivo `.conpos` con ECDSA P-256. El archivo indica cliente, RNC, cantidad de
  cajas y vencimiento opcional.
- El servidor solo tiene la clave pública, así que valida la licencia sin internet pero no puede crear licencias.
- Cada caja activa ocupa un puesto. Dar de baja una caja libera su puesto (sus secuencias e-NCF se concilian en la fase 8).
- **RNC (27/11/2026):** la licencia solo vale para la empresa de su RNC (se comparan los dígitos). Así una licencia no
  se usa en otro negocio:
  - no se carga si el RNC no coincide (la anterior queda igual);
  - con una de otro RNC puesta a mano en el archivo, no se registran cajas;
  - el RNC de la empresa no se cambia en el panel a uno distinto del de la licencia.
- **Vencimiento:** solo impide registrar cajas nuevas. La venta, la sincronización y el envío a la DGII siguen. Falta
  decidir el modelo comercial (perpetua, suscripción, o "actualizaciones hasta").

## Pendiente (fase 15)
- Dos registros de caja simultáneos podrían superar el límite de la licencia por un puesto.
  El número de caja es único en la base, así que no se duplica, pero conviene serializar el registro.
- El servicio corre como LocalSystem; la clave JWT no tiene ACL propia.

# ADR 0011 — Facturación electrónica DGII (e-CF)

**Estado:** aceptada (fase 9)

## Contexto
- Integración directa con la DGII, sin proveedor.
- La firma se hace en cada caja, con su certificado. El servidor envía a la DGII.
- La venta nunca depende del servidor ni de internet.
- Material oficial usado: los XSD v1.0 y los XML de ejemplo de `documentacion/` y el "Formato Comprobante Fiscal Electrónico (e-CF) V1.0".

## Decisión

### Armado del e-CF (`ConPOS.Comun.Fiscal`)
- Los XSD oficiales van embebidos y cada documento se valida antes de usarse. Se emiten E31, E32 y E45 desde la caja.
- Los elementos siguen el orden exacto del XSD.
- **Montos con ITBIS incluido** (`IndicadorMontoGravado` = 1), como en ConPOS:
  - `MontoItem` = precio × cantidad − descuento.
  - La base de cada tasa = suma de los ítems ÷ (1 + tasa); el ITBIS es la diferencia.
  - La venta calcula su ITBIS igual (`Venta.DesgloseItbis`), así el ticket y el XML coinciden centavo a centavo.
- **Datos del comprobante:**
  - `FechaVencimientoSecuencia` solo en los tipos que la tienen: no va en E32 ni en E34.
  - Formas de pago con el efectivo neto del cambio.
  - Descuento por línea en `DescuentoMonto` / `TablaSubDescuento` ("$").
- **Fechas:** en hora de la República Dominicana (UTC−4); `FechaHoraFirma` con formato `dd-MM-AAAA HH:mm:ss`.
- **Cantidades con más de 2 decimales:** el XSD admite 2. Se informan redondeadas, con el precio que da el mismo importe.
- **E32 menor de RD$250,000:** además del e-CF completo, que la caja conserva, se arma y firma el **RFCE** (resumen), que es lo que va a la DGII.
  - El RFCE lleva el código de seguridad del e-CF y no lleva `ITBIS1` ni `ITBIS2` (su XSD no los tiene).

### Firma (XMLDSig)
- Firma envolvente con canonicalización C14N, RSA-SHA256 y digest SHA-256.
- `Reference URI=""` y el certificado en `KeyInfo`, igual que los ejemplos firmados de la DGII.
- El documento firmado se guarda y se envía **sin reformatear**: cualquier cambio rompe la firma, y hay una prueba que lo demuestra.
- El certificado está en el **almacén de Windows**, del equipo o del usuario, instalado como no exportable. ConPOS guarda solo su huella.
- **Código de seguridad:** los primeros 6 caracteres del `SignatureValue`.

### En la caja
- **Al cobrar:** se guarda la venta, se firma el e-CF y se imprime. El ticket lleva:
  - El código de seguridad y la fecha de firma.
  - El **QR nativo ESC/POS** (`GS ( k`) con el enlace de consulta del timbre. La factura carta lo dibuja con QRCoder.
- **Sin certificado, o si la firma falla:**
  - La venta queda guardada igual; el comprobante queda "pendiente de firma" y se avisa al cajero.
  - La sincronización vuelve a intentar firmarlo y la reimpresión ya sale con el código.
- **Sincronización** (después de las secuencias):
  1. Firma lo pendiente.
  2. Sube los e-CF firmados, en lotes de 20.
  3. Consulta el estado de los que siguen sin respuesta definitiva.
  - La respuesta trae también el ambiente de la DGII, que define el enlace del QR.

### En el servidor
- **Al recibir de la caja**, el servidor verifica:
  - La firma.
  - El XSD.
  - Que el e-NCF sea de un bloque de esa caja.
  - Que el e-NCF del XML sea el declarado.
  - Que el RNC del emisor sea el de la empresa.
  - Que el RFCE corresponda al e-CF.

  Recibir lo mismo otra vez no hace nada. El comprobante se envía a la DGII aunque la venta haya sido rechazada, porque el cliente ya tiene su comprobante.
- **Servicio en segundo plano** (cada 30 s): solo actúa con el envío activo en Configuración fiscal.
  - Envía lo pendiente: el e-CF completo devuelve un TrackId y queda "en proceso"; el RFCE da el resultado en el acto.
  - Consulta los TrackId en proceso.
  - Envía las anulaciones.
- **Errores de red, 5xx, 401 o falta de certificado:** "error de comunicación". Se reintenta con espera de 1, 2, 4… minutos, hasta 1 hora.
- **Un 4xx o un rechazo es definitivo:** el e-NCF no se reutiliza y se corrige con nota de crédito en la fase 10. Si un comprobante pasa 24 h sin respuesta, aparece una alerta.
- **Autenticación:** se pide la semilla, se firma con el **certificado del servidor**, se valida y se obtiene un token. El token se guarda en memoria y se renueva si vence o si la DGII responde 401.
- **ANECF:** se firma con el certificado del servidor. Se anulan:
  - Los números libres de una secuencia conciliada (caja dada de baja).
  - Lo no asignado de un rango vencido, que antes se retira del pool.

### Ambientes
- **Pruebas** (`testecf`), **Certificación** (`certecf`) y **Producción** (`ecf`).
- Se configuran en el panel. Fuera de producción aparece la alerta "sin validez fiscal".

## Puntos a verificar con la documentación vigente de la DGII antes de producción
- Rutas de recepción, consulta, RFCE (`fc.dgii.gov.do`) y anulación, y su formato de respuesta.
  - Ya comprobado contra la DGII real: la ruta de la semilla de `testecf` y su formato.
- Si el token del RFCE se obtiene en `ecf.dgii.gov.do` (así está hoy) o en `fc.dgii.gov.do`.
- Formato exacto del enlace del QR (`consultatimbre` y `consultatimbrefc`) y del código de seguridad.
- Plazo máximo de envío a la DGII. Hoy se alerta a las 24 h.
- ~~Respuesta de la anulación (ANECF)~~ Revisado el 16/12/2026: la DGII responde `{rnc, codigo, nombre, mensajes[]}` sin
  tabla de códigos; se clasifica por el texto (`RespuestaAnulacion`): aceptada, **parcial** ("con excepción de las
  secuencias del detalle" o texto desconocido, a revisar) o rechazada.
- Rutas, token, QR y código de seguridad: confirmados el 16/12/2026 contra la Descripción Técnica Servicios DGII
  (02-01-2026). Plazo: 72 h tras volver la conexión (Decreto 587-24, art. 40); el sistema alerta a las 24 h. Falta
  probar la ruta de anulación en `certecf`, que la DGII no publica.

## Certificación (la hace la empresa en el portal de la DGII)
1. Solicitar la autorización como emisor electrónico.
2. Obtener el certificado digital del representante o de la empresa.
3. Instalar el certificado:
   - En el servidor: para la semilla y el ANECF.
   - En cada caja: para firmar.
4. Cambiar a **Certificación** y completar el set de pruebas que indique la DGII.
5. Solo con la aprobación de la DGII, registrar los rangos de producción y cambiar a **Producción**.

## Pendiente
- E34 (devoluciones) y la venta a crédito (fase 10); E41 y E43 desde el servidor (fase 11).
- Bloquear la emisión si el reloj de la caja está muy desfasado (hoy solo se alerta).
- Enviar el PDF por correo al cliente; purga en la caja de los XML ya aceptados.
- El módulo receptor (ACECF y ARECF) queda fuera de alcance por decisión del plan.

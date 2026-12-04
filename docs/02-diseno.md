# 02. Diseño técnico: sunat-billing-api

API REST multi-tenant de facturación electrónica SUNAT (SEE - Del Contribuyente), ambiente Beta. Las reglas de `CLAUDE.md` mandan sobre este documento; la normativa (catálogos, estructura UBL, algoritmos de firma, plazos, códigos de respuesta) está en `01-especificacion-sunat.md` y manda en lo normativo.

Alcance: comprobantes 01, 03, 07 y 08, anulación (Comunicación de Baja y Resumen Diario), consulta, XML/CDR/PDF y webhooks. Incluye operaciones gravadas, exoneradas, inafectas y gratuitas, con descuento por línea. Fuera de alcance: producción, guías de remisión, retenciones, percepciones, detracciones, ICBPER, exportación, descuentos globales, anticipos, impresión directa ESC/POS y endpoints de administración de series.

## 0. Cambios sobre el diseño inicial (mandan sobre el resto del documento)

| Tema | Regla vigente |
|---|---|
| Gratuitas | `lines[].taxType = free`; `lines[].affectationCode` 11-16, 21 o 31-36 (defecto 15); `unitPrice` es el valor referencial sin IGV; no admite descuento. Se informan en `totals.freeAmount` y en la columna `FreeAmount`; no suman al total. Las reglas discutibles (convención de Greenter) viven solo en `FreeOperationConvention` |
| Firma | Por defecto RSA-SHA256, digest SHA-256, canonicalización exclusiva (`xml-exc-c14n#`, también como transform de la referencia) y `enveloped-signature`. Configurable con `Signature__SignatureAlgorithm` (`RsaSha256`, `RsaSha1`), `Signature__DigestAlgorithm` (`Sha256`, `Sha1`) y `Signature__Canonicalization` (`Exclusive`, `Inclusive`). Beta aceptó el valor por defecto |
| Código de producto | `lines[].sunatProductCode` opcional (UNSPSC, 8 dígitos) |
| Notas con descuento | SUNAT no admite descuento por línea en notas de crédito o débito (observación 4288): la nota informa el valor unitario neto y no lleva `AllowanceCharge` |
| Resumen Diario | El subtotal de IGV lleva `cbc:Percent`; sin él Beta rechaza con 2992 |
| Rechazo | El número rechazado queda consumido. Mismo `externalId` y misma petición devuelve el rechazado (200); mismo `externalId` con petición corregida crea un comprobante nuevo con otro número. El índice único de `externalId` es filtrado (`WHERE Status <> 'Rejected'`), así que nunca hay dos comprobantes válidos. Pedir el mismo número responde 409 `Document.Number.Duplicated` |
| Reenvíos | El XML firmado y el ZIP (`DocumentFiles.Kind = Zip`) se guardan antes de enviar y los reintentos envían los mismos bytes. `HasUnknownOutcome` se persiste antes de cada envío. Si vence el plazo o llega un fallo de credenciales o contenido en un lote con resultado desconocido, queda en `NeedsReview`. Polly no reintenta `sendBill` ni `sendSummary` |
| Comprobante en `Error` | Con categoría `Content` o `Credentials`: la misma petición reencola los mismos bytes; una petición distinta regenera con el mismo número solo si no hay resultado desconocido |
| Códigos SUNAT | 0 y 4001 o más: aceptado. 100, 109, 200 y 130-138: reintentar. 101-113 y 154: credenciales. 1032, 1033, 2223, 2324 y 4000: ya registrado. Resto de 100-1999: contenido. 2000-3999: rechazo. Un código desconocido deja el comprobante en `NeedsReview` |
| Plazos | `Submission__DeadlineRules__N__` con `EffectiveFrom`, `InvoiceSubmissionDays`, `ReceiptSubmissionDays`, `VoidDays` y `VoidCountsFromIssueDate` (sustituye a `Submission__DeadlineDays`). Por defecto 3, 7 y 7 días; desde 2027-01-01 la anulación cuenta desde la fecha de emisión |
| PDF | Usa fuentes del sistema (Arial o DejaVu), configurables con `Pdf__RegularFontPath` y `Pdf__BoldFontPath`; se comprueban al arrancar y, si fallan, la API no arranca; el QR se incrusta como BMP |
| Anulación | `VoidBatches` guarda `IsActive` y `TicketReceivedAt`; su índice por `externalId` no es único. Máximo 500 líneas por lote; el nombre usa la fecha de generación. Los fallos de `getStatus` conservan el ticket hasta 72 h y luego `NeedsReview` |
| Columnas nuevas | `Documents.FreeAmount`, `AcceptedAt`, `HasUnknownOutcome`; `VoidBatches.HasUnknownOutcome` |
| Interfaces | `IDocumentStore` usa `FileOwner`; `WebhookPublisher` reemplaza a `IWebhookOutbox`; no existe `TryClaimAsync`; se agrega `ErrorType.Unprocessable` (422). Las firmas exactas están en `Application/Abstractions` |
| Errores de `error.code` | Además: `Sunat.Submission.OutcomeUnknown` y `Sunat.Response.Unresolved` (reemplazan a `Sunat.AlreadyRegistered.CdrUnavailable` y `Sunat.Response.Unknown`) |
| Motivos de notas | Crédito (catálogo 09): 01-03, 05-10 y 13. Débito (catálogo 10): 01-03 |
| Identificador | Una sola forma: `SERIE-NUMERO` sin ceros a la izquierda (`F001-1`) en `cbc:ID`, referencias de notas y resúmenes, nombres `RUC-TIPO-SERIE-NUMERO`, QR, PDF y `fullNumber`. Vive en `DocumentNumbers.Format`. Beta rechaza con 1036 un nombre que no coincide con `cbc:ID` |
| Forma de pago en notas | Solo la nota de crédito con motivo 13 (RS 193-2020: la forma de pago no aplica a notas de débito). Lleva `paymentTerms` de tipo `credit`, sin `lines` ni `pricesIncludeIgv`; la API genera una línea en cero con el motivo como descripción y la afectación de la factura. Exige factura al crédito, cuotas posteriores a la emisión de la factura y suma no mayor que su total. Cualquier otra nota con `paymentTerms` responde 400 `Document.PaymentTerms.NotAllowed` |
| Textos de una línea | Nombre y dirección del cliente, descripción y código de línea, motivos de nota y de baja, usuario y clave SOL y datos del emisor rechazan (400) saltos de línea, tabuladores y demás controles. Mínimos, medidos sin espacios en los extremos (comprobados en Beta): 3 en nombre del cliente, razón social, nombre comercial (si se envía), dirección del emisor y motivo de baja. Máximos del emisor: 30 en departamento, provincia y distrito, 25 en urbanización |
| Codificación | UTF-8 estricto sin BOM en XML, ZIP y SOAP. Se rechazan (400) U+FFFD y los controles C1, que solo salen de una decodificación rota. Una respuesta SOAP cuyos bytes no son UTF-8 se lee como Latin-1 |
| Caracteres en el PDF | El texto se normaliza (NFC) y lo que la fuente no puede dibujar (emoji, ideogramas) se imprime como `?`; el XML conserva el original |
| Certificado | Al registrar, actualizar y antes de cada firma se comprueban vigencia, clave RSA de 2048 bits o más que firme de verdad y, si hay `KeyUsage`, que permita `digitalSignature` o `nonRepudiation`. `GET /tenants/me/certificate` informa el vencimiento |
| Correlativo | Sin `SERIALIZABLE` (interbloqueaba series nuevas emitidas a la vez): bloqueo de fila y `sp_getapplock` solo al crear la serie. Reemplaza el SQL de §2 |
| Notas de crédito | Una nota en `Error` por contenido o credenciales sigue reservando su monto; regenerarla vuelve a validar el comprobante afectado |
| Reenvío de notas | Una nota en `Error` solo vuelve a la cola si el comprobante afectado sigue `Accepted`; si está anulado o en anulación responde 409 `Document.Affected.NotAccepted` |
| EF Core | Las relaciones sin navegación se declaran en `AppDbContext` para que EF inserte primero la entidad principal |
| Concurrencia | `sp_getapplock` de transacción por tenant y recurso (`ITransactionLock`): anulación y emisión por `externalId`, alta de webhooks (límite de 5) y cambio de certificado |
| RUC del certificado | Registro y cambio de certificado exigen el RUC del tenant en `OU`, `serialNumber` u `organizationIdentifier` (prefijos `RUC`, `PNRUC`, `VATPE-`, `NTRPE-`); 400 `Tenant.Certificate.RucMismatch`. Desactivable con `Certificate__RequireRucMatch=false` |
| externalId | De 1 a 64 caracteres ASCII imprimibles (comprobantes, notas y anulaciones); es anónimo todo número de documento formado solo por `0` y `-` |
| Boleta anónima en moneda extranjera | Exige identificar al comprador salvo `exchangeRate` opcional (mayor que 0, solo con moneda distinta de PEN, si no 400 `Document.ExchangeRate.Invalid`) y `total × exchangeRate <= 700`. No se guarda en el XML |
| Excepciones en logs | Solo tipo, código SQL y restricción (`IDatabaseErrorInspector.Describe`); los eventos de EF Core con la excepción completa están ignorados |
| Proxy | Fuera de `Development` el arranque falla sin `ForwardedHeaders__KnownNetworks__N`, salvo `ForwardedHeaders__NoProxy=true` |
| OpenAPI | Seguridad declarada por operación, ejemplos de petición, respuesta y error, y enum de `format` |
| Formatos de impresión | `GET /documents/{id}/pdf?format=a4\|ticket80\|ticket58` (por defecto `a4`, sin distinguir mayúsculas); otro valor responde 400 `Document.Pdf.Format.Invalid`. El nombre del archivo no cambia con el formato |
| Maquetación | Propia sobre PDFsharp (MIT), sin MigraDoc: mide y parte cada texto, también las palabras sin espacios. A4: emisor y recuadro en la cabecera de cada página, cabecera de tabla repetida y totales, QR y leyendas en un bloque que no se corta. Ticket: página continua (80/72 mm y 58/48 mm), solo negro, QR de 5 o 4 puntos por módulo a 203 dpi; pasa de página solo al superar 14400 puntos |
| Datos impresos | `branch` opcional (`name`, `address`, `establishmentCode`) en facturas, boletas y notas; se guarda en `PayloadJson` y se omite del hash lo que no se envía, así que las repeticiones anteriores siguen respondiendo 200. `name` y `address` solo se imprimen. Las notas heredan la del afectado. La hora es `issueTime` |
| Establecimiento | `0000` es el domicilio fiscal; los anexos usan el código que declaraste a SUNAT (`0001`, `0002`...). Va en `cbc:AddressTypeCode` de factura, boleta y notas, y en el PDF. Factura y boleta: `branch.establishmentCode`, si falta `establishmentCode`, si falta el del tenant; si envías ambos y difieren, 400 `Document.Branch.EstablishmentCode.Mismatch`. Notas: `branch.establishmentCode`, si falta el del comprobante afectado. La comunicación de baja y el resumen diario no llevan este código |
| Dirección en el XML | En un anexo, `cac:RegistrationAddress` sigue llevando el domicilio fiscal del tenant (ubigeo y dirección) y solo cambia `cbc:AddressTypeCode`; la dirección del anexo se imprime en el PDF. `01-especificacion-sunat.md` no precisa qué dirección corresponde a un anexo (**SIN VERIFICAR** con tu asesor tributario) |
| `0000` con otra dirección | `branch.establishmentCode = "0000"`, o `establishmentCode = "0000"` en factura y boleta, con una `branch.address` distinta de la fiscal responde 400 `Document.Branch.EstablishmentCode.NotFiscalAddress` (solo se salta si es la repetición exacta del comprobante vigente de ese `externalId`; la misma regla vale para `Document.Branch.EstablishmentCode.Required`). Se acepta la línea fiscal, sola o seguida de urbanización, distrito, provincia o departamento, sin distinguir mayúsculas, tildes ni puntuación. Sin código declarado se acepta, para no romper integraciones anteriores, y sale con el código por defecto |
| Aviso de establecimiento | Si el comprobante queda en `0000` con una `branch.address` distinta de la fiscal, la respuesta de emisión (201, 202 y 200 de repetición) lleva `warnings: [{ "code": "Document.Branch.EstablishmentCode.Missing", "message": "..." }]`. Es un aviso de la API, aparte de las observaciones de SUNAT (`sunat.notes`); no aparece en `GET /documents/{id}` ni en webhooks, y sin avisos el campo se omite. El log solo lleva los identificadores |
| Nota con otra dirección | Una nota con `branch.address`, sin código, sobre un comprobante de un anexo (distinto de `0000`) debe repetir la dirección de la sucursal afectada; si es otra, o el afectado no tenía dirección, responde 400 `Document.Branch.EstablishmentCode.Required`. Con solo `name`, o con la misma dirección, hereda el código |
| Reintentos y código | El código forma parte del contenido: reintenta con el mismo cuerpo. Mismo `externalId` con otro código responde 409 `Document.ExternalId.Conflict` (salvo en `Rejected` o `Error`, con las reglas de siempre) |
| Consulta impresa | Cada tenant guarda su `consultationUrl` (opcional en el registro; `GET`, `PUT` y `DELETE /tenants/me/consultation-url`). Tiene prioridad sobre `Pdf__Tenants__<RUC>__ConsultationUrl` y `Pdf__ConsultationUrl`; sin ninguna se indica que se pida el XML al emisor. El PDF se genera al vuelo, así que un cambio también afecta a los comprobantes ya emitidos. Nunca se imprime una URL de SUNAT |
| Actualización | Una `Pdf__ConsultationUrl` (global o por RUC) con `http`, caracteres no ASCII, espacios, usuario o más de 200 caracteres detiene el arranque; `http` solo se admite en `Development`. Corrígela antes de desplegar |
| Reglas de la URL | Absoluta, `https` (`http` solo si el ambiente es `Development`; `QA` y `Production` exigen `https`), hasta 200 caracteres ASCII imprimibles, sin espacios, saltos de línea, controles, barra invertida ni usuario o contraseña; codifica lo demás con `%XX` o punycode. 400 `Tenant.ConsultationUrl.Invalid`. La misma regla se aplica al arrancar a las URL de configuración |
| Avisos impresos | Todo estado distinto de `Accepted` se anuncia en el PDF (en ticket, recuadro arriba y abajo). Si `Sunat__BillServiceUrl` no es el host `e-factura.sunat.gob.pe`, se avisa que no tiene valor tributario |
| Descuentos impresos | El total "Descuentos (inc. IGV)" suma los descuentos de línea en la misma base que la columna y es informativo. Las notas imprimen el precio neto sin descuento, como su XML |
| Precio y avisos impresos | Precio unitario con hasta 10 decimales. Solo `Rejected`, `Voided` y `Error` con `ErrorCategory = Expired` (definitivo) dicen "sin validez tributaria"; `Voiding` dice que sigue vigente mientras SUNAT no acepte la anulación |

---

## 1. Capas, responsabilidades e interfaces

```
WebApi ──► Application ──► Domain
   │            ▲
   └──► Infrastructure          DbUp (independiente)
```

| Proyecto | Contiene | No contiene |
|---|---|---|
| `SunatBilling.Domain` | Entidades, máquina de estados, `Result`/`Error`, enums, `TaxCalculator` (totales y redondeo) | EF, HTTP, XML |
| `SunatBilling.Application` | Commands, queries, validators, handlers (MediatR), interfaces de puertos, DTOs | SQL, SOAP, criptografía concreta |
| `SunatBilling.Infrastructure` | EF Core, Dapper, UBL, firma, ZIP, SOAP, CDR, PDF+QR, cifrado, almacenamiento, workers, webhooks | Reglas de negocio |
| `SunatBilling.WebApi` | Controllers, autenticación, rate limiting, ProblemDetails, health, composición | Lógica de negocio |
| `SunatBilling.DbUp` | Scripts SQL idempotentes | - |

`SunatBilling.ArchitectureTests` verifica que `Domain` no dependa de nada y que `Application` no dependa de `Infrastructure` ni de `WebApi`.

`Result` y `Error` siguen el estilo de SOFIA (`Error(Code, Message, ErrorType)` con `ErrorType` = `Failure, Validation, NotFound, Conflict, Unauthorized, Forbidden`). El código HTTP se deriva de `ErrorType` en un único `ResultExtensions`; las excepciones las traduce un `GlobalExceptionHandler`.

### 1.1 Interfaces (en `Application`, implementadas en `Infrastructure`)

```csharp
public interface IUblGenerator
{
    XmlDocument Generate(FiscalDocument document, Issuer issuer);        // Invoice, CreditNote, DebitNote
    XmlDocument GenerateVoid(VoidBatch batch, Issuer issuer);            // VoidedDocuments or SummaryDocuments
}

public interface IXmlSigner
{
    SignedXmlResult Sign(XmlDocument xml, X509Certificate2 certificate); // byte[] Content, string DigestValue
}

public interface IZipPackager
{
    byte[] Pack(string xmlFileName, byte[] xmlContent);
    byte[] UnpackSingleXml(byte[] zipContent);                           // Enforces entry count and size limits
}

public interface ISunatSoapClient
{
    Task<SunatReply> SendBillAsync(SolCredentials credentials, string zipName, byte[] zip, CancellationToken ct);
    Task<SunatReply> SendSummaryAsync(SolCredentials credentials, string zipName, byte[] zip, CancellationToken ct);
    Task<SunatReply> GetStatusAsync(SolCredentials credentials, string ticket, CancellationToken ct);
    Task<SunatReply> GetStatusCdrAsync(SolCredentials credentials, DocumentKey key, CancellationToken ct); // Only if configured
}

public interface ICdrParser
{
    CdrResult Parse(byte[] cdrZip);                                      // ResponseCode, Description, Notes[]
}

public interface IPdfRenderer
{
    byte[] Render(PrintableDocument document, PdfFormat format);        // A4, Ticket80, Ticket58
}

public interface ISecretProtector
{
    ProtectedSecret Protect(ReadOnlySpan<byte> plaintext, Guid tenantId, SecretPurpose purpose);
    byte[] Unprotect(ProtectedSecret secret, Guid tenantId, SecretPurpose purpose);
}

public interface IDocumentStore
{
    Task SaveAsync(FileOwner owner, FileKind kind, string fileName, byte[] content, CancellationToken ct);
    Task<StoredFile?> GetAsync(FileOwner owner, FileKind kind, CancellationToken ct);
}

public interface ISubmissionQueue
{
    Task<WorkItem?> ClaimNextAsync(CancellationToken ct);                // Cross-tenant, returns TenantId + id + LockId
}

public interface IWebhookOutbox
{
    void Enqueue(WebhookEvent webhookEvent);                             // Same DbContext transaction as the state change
}

public interface ITenantContext { Guid TenantId { get; } }
```

`SunatReply` es una unión: `Cdr(bytes)`, `Ticket(string)`, `Processing`, `Fault(code, message)`, `Unreachable(reason)`. El cliente SOAP nunca lanza excepciones por respuestas de SUNAT.

### 1.2 Implementaciones y librerías

| Pieza | Implementación |
|---|---|
| UBL | `XmlWriter`/`XDocument` propio, UTF-8; sin librerías de terceros |
| Firma | `System.Security.Cryptography.Xml.SignedXml`, firma enveloped en `ext:ExtensionContent`; algoritmos configurables (§0). `XmlDocument.PreserveWhitespace = true` |
| Certificado | `X509CertificateLoader.LoadPkcs12` con `EphemeralKeySet`; nunca se escribe a disco |
| ZIP | `System.IO.Compression` |
| SOAP | `HttpClient` con envelope armado a mano y WS-Security `UsernameToken` (usuario = RUC + usuario SOL) |
| XML entrante (CDR) | `DtdProcessing.Prohibit`, `XmlResolver = null` |
| PDF | PDFsharp 6.x (MIT), A4 y ticket de 80 y 58 mm, con `IFontResolver` sobre fuentes del sistema |
| QR | QRCoder (`BitmapByteQRCode`, sin `System.Drawing`) |
| Workers | `BackgroundService`: `SubmissionWorker`, `WebhookDispatcherWorker`, `SecretReencryptionService` |

### 1.3 Flujo de emisión

1. Autenticar y fijar `ITenantContext`.
2. Validar el DTO (FluentValidation) y calcular `RequestHash` = SHA-256 del command normalizado.
3. Buscar `(TenantId, ExternalId)`. Si existe, aplicar las reglas de idempotencia (§3.4).
4. En **una sola transacción**: asignar correlativo, calcular totales, generar XML, firmar, insertar `Documents` (estado `Sending`, con `LockId`, `LockedUntil` y `NextAttemptAt` = ahora, es decir, ya reclamado por esta petición) y guardar el XML firmado. Si algo falla, no se consume el número.
5. Fuera de la transacción: empaquetar y enviar con `sendBill` (timeout `Sunat__TimeoutSeconds`).
6. Persistir el resultado, el `SubmissionLog` y el evento de webhook en otra transacción.

Los pasos 5 y 6 usan un `CancellationToken` propio, no el de la petición: si el cliente se desconecta, el envío termina igual.

Facturas, boletas y notas (también las ligadas a boletas) se envían individualmente con `sendBill`. El Resumen Diario se usa solo para anular boletas y sus notas.

### 1.4 Cálculo de montos (`TaxCalculator`)

Todo en `decimal`, `MidpointRounding.AwayFromZero`, 2 decimales en importes y hasta 10 en valor y precio unitario. Tasa IGV: `Sunat__IgvRate` (0.18).

Por línea, con `gross = quantity * unitPrice - discount`:

| Caso | Base de la línea | IGV | Total línea |
|---|---|---|---|
| `taxed`, `pricesIncludeIgv = true` | `round(total / 1.18)` | `total - base` | `total = round(gross)` |
| `taxed`, `pricesIncludeIgv = false` | `base = round(gross)` | `round(base * 0.18)` | `base + igv` |
| `exempt`, `unaffected` | `round(gross)` | 0 | `base` |
| `free` | `round(gross)` (referencial) | solo informativo en 11-16 | 0 |

Los totales del comprobante son la suma de las líneas ya redondeadas. Con precios que incluyen IGV, el total del comprobante coincide exactamente con lo cobrado en caja. `discount` es un importe de línea en la misma base de precio que `unitPrice`. El importe en letras y todos los códigos de catálogo los pone la API.

---

## 2. Esquema SQL Server

Convenciones: PK `uniqueidentifier` generada en la aplicación (`Guid.CreateVersion7()`), fechas de auditoría `datetime2(3)` en UTC, `IssueDate` en hora de Lima, estados como `varchar` con `CHECK`. Toda tabla de tenant tiene `TenantId` y las FK entre ellas son compuestas `(TenantId, Id)`, de modo que la base impide referencias cruzadas.

### Tenants

| Columna | Tipo | Notas |
|---|---|---|
| Id | uniqueidentifier | PK |
| Ruc | char(11) | UNIQUE, `CHECK` 11 dígitos |
| LegalName | nvarchar(200) | not null |
| TradeName | nvarchar(200) | null |
| Ubigeo | char(6) | not null |
| Department, Province, District | nvarchar(60) | not null |
| Urbanization | nvarchar(60) | null |
| AddressLine | nvarchar(200) | not null |
| EstablishmentCode | char(4) | default `'0000'` |
| ConsultationUrl | nvarchar(200) | null |
| IsActive | bit | default 1 |
| CreatedAt, UpdatedAt | datetime2(3) | |

### TenantCredentials (una fila por tenant)

| Columna | Tipo | Notas |
|---|---|---|
| TenantId | uniqueidentifier | PK, FK Tenants |
| SolUser | nvarchar(20) | sin el RUC |
| SolPasswordCipher | varbinary(512) | |
| Nonce | binary(12) | |
| Tag | binary(16) | |
| KeyId | varchar(20) | clave maestra usada |
| UpdatedAt | datetime2(3) | |

### TenantCertificates

| Columna | Tipo | Notas |
|---|---|---|
| Id | uniqueidentifier | PK |
| TenantId | uniqueidentifier | FK |
| PfxCipher | varbinary(max) | |
| PfxNonce / PfxTag | binary(12) / binary(16) | |
| PasswordCipher | varbinary(512) | |
| PasswordNonce / PasswordTag | binary(12) / binary(16) | |
| KeyId | varchar(20) | |
| Thumbprint | char(40) | |
| Subject | nvarchar(300) | |
| NotBefore, NotAfter | datetime2(3) | |
| IsActive | bit | |
| CreatedAt | datetime2(3) | |

Índice: `UNIQUE (TenantId) WHERE IsActive = 1`.

### ApiKeys

| Columna | Tipo | Notas |
|---|---|---|
| Id | uniqueidentifier | PK |
| TenantId | uniqueidentifier | FK |
| Prefix | char(8) | UNIQUE, sirve para localizar la fila |
| KeyHash | binary(32) | SHA-256 de la clave completa |
| CreatedAt | datetime2(3) | |
| ExpiresAt | datetime2(3) | null; se usa al rotar |
| RevokedAt | datetime2(3) | null |

### Series

| Columna | Tipo | Notas |
|---|---|---|
| TenantId | uniqueidentifier | PK compuesta, FK |
| DocumentType | char(2) | PK. `01,03,07,08,RA,RC` |
| Series | varchar(8) | PK. `F001`; para `RA`/`RC` es la fecha `yyyyMMdd` |
| LastNumber | int | `CHECK >= 0` |
| UpdatedAt | datetime2(3) | |

La serie se crea sola en el primer uso. Concurrencia: el número se obtiene dentro de la transacción de emisión y el bloqueo de fila serializa las emisiones de esa serie.

```sql
-- Atomic number assignment, @Requested is null unless the client sends its own number
UPDATE dbo.Series WITH (UPDLOCK, SERIALIZABLE)
SET LastNumber = CASE WHEN @Requested IS NULL THEN LastNumber + 1
                      WHEN @Requested > LastNumber THEN @Requested
                      ELSE LastNumber END,
    UpdatedAt = SYSUTCDATETIME()
OUTPUT inserted.LastNumber
WHERE TenantId = @TenantId AND DocumentType = @DocumentType AND Series = @Series;
-- If no row was updated, insert it with LastNumber = COALESCE(@Requested, 1)
```

El número usado es `@Requested` si viene, o el devuelto por `OUTPUT`. Los duplicados los impide el índice único de `Documents`. No mezcles en una misma serie numeración del cliente y de la API: es válido, pero puede dejar huecos o chocar.

### Documents (también es la cola de envío)

| Columna | Tipo | Notas |
|---|---|---|
| Id | uniqueidentifier | PK |
| TenantId | uniqueidentifier | FK |
| ExternalId | nvarchar(64) | |
| RequestHash | binary(32) | |
| DocumentType | char(2) | `CHECK IN ('01','03','07','08')` |
| Series | char(4) | |
| Number | int | `CHECK BETWEEN 1 AND 99999999` |
| IssueDate | date | |
| IssueTime | time(0) | |
| Currency | char(3) | `PEN`, `USD` |
| CustomerDocType | char(1) | catálogo 06 |
| CustomerDocNumber | nvarchar(15) | |
| CustomerName | nvarchar(200) | |
| TaxableAmount, ExemptAmount, UnaffectedAmount, FreeAmount, IgvAmount, TotalAmount | decimal(18,2) | |
| HasUnknownOutcome, AcceptedAt | bit, datetime2(3) | ver §0 |
| AffectedDocumentId | uniqueidentifier | null; FK compuesta a Documents; solo 07/08 |
| NoteReasonCode | char(2) | null |
| PayloadJson | nvarchar(max) | comprobante normalizado (líneas, cliente, pago); fuente del PDF |
| DigestValue | varchar(100) | |
| Status | varchar(20) | §3.1 |
| SunatCode | varchar(10) | null |
| SunatDescription | nvarchar(500) | null |
| SunatNotesJson | nvarchar(max) | null |
| ErrorCategory | varchar(20) | null: `Credentials, Content, Expired, Internal` |
| AttemptCount | int | default 0 |
| NextAttemptAt | datetime2(3) | null cuando no hay nada que enviar |
| LockId | uniqueidentifier | null |
| LockedUntil | datetime2(3) | null |
| CreatedAt, UpdatedAt | datetime2(3) | |
| RowVersion | rowversion | |

Índices y restricciones:

- `UNIQUE (TenantId, ExternalId) WHERE Status <> 'Rejected'`
- `UNIQUE (TenantId, DocumentType, Series, Number)`
- `UNIQUE (TenantId, Id)` (destino de FK compuestas)
- `INDEX IX_Documents_Queue (NextAttemptAt) INCLUDE (TenantId, LockedUntil) WHERE Status IN ('Pending','Sending')`

No hay tabla `DocumentLines`: ninguna operación consulta por línea y `PayloadJson` cubre PDF y auditoría.

### VoidBatches

| Columna | Tipo | Notas |
|---|---|---|
| Id | uniqueidentifier | PK |
| TenantId | uniqueidentifier | FK |
| ExternalId | nvarchar(64) | |
| RequestHash | binary(32) | |
| Kind | char(2) | `RA` (baja) o `RC` (resumen) |
| Identifier | varchar(20) | `RA-20261203-1` |
| IssueDate | date | fecha de generación |
| ReferenceDate | date | fecha de emisión de los comprobantes anulados |
| Ticket | varchar(50) | null |
| Status | varchar(20) | §3.2 |
| SunatCode, SunatDescription, ErrorCategory, AttemptCount, NextAttemptAt, LockId, LockedUntil, CreatedAt, UpdatedAt, RowVersion | igual que Documents | |

Restricciones: índice (no único) por `(TenantId, ExternalId)`, `UNIQUE (TenantId, Identifier)`, `UNIQUE (TenantId, Id)`, índice de cola filtrado por `Status IN ('Pending','Sending','AwaitingTicket')`.

### VoidBatchItems

| Columna | Tipo | Notas |
|---|---|---|
| TenantId | uniqueidentifier | |
| VoidBatchId | uniqueidentifier | PK compuesta, FK |
| DocumentId | uniqueidentifier | PK compuesta, FK |
| LineNumber | int | |
| Reason | nvarchar(100) | |
| IsActive | bit | 0 si el lote fue rechazado o falló |

Índice: `UNIQUE (DocumentId) WHERE IsActive = 1` (un comprobante no puede estar en dos anulaciones vivas).

### DocumentFiles (implementación de `IDocumentStore`)

| Columna | Tipo | Notas |
|---|---|---|
| Id | uniqueidentifier | PK |
| TenantId | uniqueidentifier | |
| DocumentId | uniqueidentifier | null |
| VoidBatchId | uniqueidentifier | null; `CHECK` exactamente uno de los dos |
| Kind | varchar(10) | `Xml`, `Zip`, `Cdr` |
| FileName | varchar(100) | |
| Content | varbinary(max) | XML firmado tal cual; CDR como ZIP original |
| Sha256 | binary(32) | |
| CreatedAt | datetime2(3) | |

Índices únicos filtrados: `(DocumentId, Kind)` y `(VoidBatchId, Kind)`. El PDF no se guarda: se genera al pedirlo.

### SubmissionLogs

| Columna | Tipo | Notas |
|---|---|---|
| Id | bigint identity | PK |
| TenantId | uniqueidentifier | |
| DocumentId / VoidBatchId | uniqueidentifier | `CHECK` exactamente uno |
| Operation | varchar(20) | `sendBill, sendSummary, getStatus, getStatusCdr` |
| AttemptNumber | int | |
| StartedAt | datetime2(3) | |
| DurationMs | int | |
| HttpStatus | int | null |
| Outcome | varchar(20) | `Cdr, Ticket, Processing, Fault, Unreachable` |
| SunatCode | varchar(10) | null |
| Message | nvarchar(1000) | sin envelopes ni credenciales |

Índice: `(TenantId, DocumentId)`, `(TenantId, VoidBatchId)`.

### WebhookEndpoints

| Columna | Tipo | Notas |
|---|---|---|
| Id | uniqueidentifier | PK |
| TenantId | uniqueidentifier | FK |
| Url | nvarchar(500) | |
| SecretCipher / Nonce / Tag / KeyId | varbinary(256) / binary(12) / binary(16) / varchar(20) | |
| EventsCsv | varchar(300) | |
| IsActive | bit | borrado lógico |
| CreatedAt | datetime2(3) | |

Índice: `UNIQUE (TenantId, Url) WHERE IsActive = 1`. Máximo 5 activos por tenant.

### WebhookDeliveries (outbox)

| Columna | Tipo | Notas |
|---|---|---|
| Id | uniqueidentifier | PK; es el `eventId` enviado |
| TenantId | uniqueidentifier | |
| EndpointId | uniqueidentifier | FK compuesta |
| EventType | varchar(40) | |
| Payload | nvarchar(max) | |
| Status | varchar(12) | `Pending, Delivered, Failed` |
| AttemptCount | int | |
| NextAttemptAt, LockedUntil | datetime2(3) | |
| LastHttpStatus | int | null |
| LastError | nvarchar(500) | null |
| CreatedAt, DeliveredAt | datetime2(3) | |

Índice: `(NextAttemptAt) WHERE Status = 'Pending'`.

Scripts DbUp numerados (`0001_Tenants.sql`, ...), idempotentes y con `BEGIN TRY / BEGIN TRANSACTION / BEGIN CATCH`.

---

## 3. Estados, reintentos y no duplicidad

### 3.1 Comprobante

```
            ┌───────────── lease expirado / fallo transitorio ──┐
            ▼                                                   │
  (POST) Pending ──claim──► Sending ──► Accepted ──► Voiding ──► Voided
            ▲                  │            ▲            │
            │                  ├──► Rejected└── anulación rechazada
            │                  ├──► NeedsReview
            └── re-POST o ─────┴──► Error
               credenciales nuevas
```

| Estado | Significado | ¿SUNAT lo registró? | Final |
|---|---|---|---|
| `Pending` | Firmado, pendiente de envío o reintento | Desconocido o no | No |
| `Sending` | Reclamado por un proceso | Desconocido | No |
| `Accepted` | CDR con código 0, con o sin observaciones (4000+) | Sí | No (anulable) |
| `Rejected` | Código de rechazo 2000-3999 | Sí, como rechazado | Sí; el número no se reutiliza |
| `Error` | SUNAT no lo recibió y reintentar solo no sirve | No | No (corregible) |
| `NeedsReview` | SUNAT indica que ya existe y no se pudo recuperar el CDR | Sí | Requiere revisión manual |
| `Voiding` | Incluido en una anulación en curso | Sí | No |
| `Voided` | Anulación aceptada | Sí | Sí |

Las transiciones viven en la entidad (`Document.MarkAccepted(...)`, etc.) y devuelven `Result`. Una transición no listada es un error.

### 3.2 Lote de anulación

`Pending → Sending → AwaitingTicket → Accepted | Rejected`, más `Error` y `NeedsReview` con el mismo criterio.

- `Accepted`: sus comprobantes pasan a `Voided`.
- `Rejected` o `Error`: los comprobantes vuelven a `Accepted` y sus items quedan `IsActive = 0`.
- `NeedsReview`: los comprobantes siguen en `Voiding`.

`getStatus`: `0` procesado correctamente (leer CDR), `98` en proceso (volver a consultar), `99` procesado con errores (leer CDR si viene; `Rejected`).

### 3.3 Clasificación de respuestas (`SunatFaultClassifier`, única fuente)

Los rangos y la lista exacta se contrastan con el documento 01.

| Respuesta | Acción |
|---|---|
| Timeout, error de red, HTTP 5xx sin fault, respuesta ilegible | Reintentar |
| Fault de servicio no disponible (familia 0100, 0109, 013x) | Reintentar |
| Fault de autenticación o perfil SOL (0101-0113, 0154) | `Error` / `Credentials`; no reintentar |
| `1032`, `1033`, `2223`, `2324`, `4000` (ya registrado) | Ver abajo |
| Otros faults 0100-1999 (archivo, ZIP, XML) | `Error` / `Content`; no reintentar |
| Código 2000-3999 (fault o CDR) | `Rejected`; no reintentar |
| CDR 0 o 4001+ | `Accepted`; observaciones en `SunatNotesJson` |
| Código desconocido | `NeedsReview`; no reintentar |

**Código 1033** (el comprobante ya está registrado):

1. Si `Sunat__CdrQueryUrl` está configurado, llama a `getStatusCdr`. Si el CDR recuperado corresponde al comprobante (RUC, tipo, serie, número) aplica su resultado.
2. Si no hay servicio de consulta (caso de Beta) o no devuelve CDR: `NeedsReview` y webhook `document.needs_review`.
3. Nunca se asigna otro número ni se regenera el XML automáticamente. Nunca se da por aceptado sin CDR, porque el registro previo puede tener otros datos.

### 3.4 Sin doble emisión

- **Idempotencia**: mismo `externalId` y mismo `RequestHash` devuelve el comprobante existente (200), sin enviar nada.
- Mismo `externalId` con contenido distinto: 409 `Document.ExternalId.Conflict`.
- Excepción: si el existente está en `Error`, un nuevo POST con el mismo `externalId`, tipo y serie lo regenera **conservando el número**, lo firma y lo vuelve a poner en `Pending`. Con `ErrorCategory = Expired` no se permite.
- Si está en `Rejected`, ver §0: la misma petición se repite como está y una corregida crea otro comprobante con número nuevo.
- Dos POST concurrentes con el mismo `externalId`: el índice único hace fallar al segundo, que relee y responde como repetición. La transacción revierte también el correlativo.
- Los reintentos envían **los mismos bytes** del XML firmado guardado.
- Un solo emisor a la vez: reclamo atómico con lease de 2 minutos (mayor que el timeout SOAP). El resultado se guarda con `WHERE LockId = @LockId`.

```sql
-- Claim one due item; safe with several instances
UPDATE TOP (1) d
SET Status = 'Sending', LockId = @LockId, LockedUntil = DATEADD(SECOND, 120, SYSUTCDATETIME()), AttemptCount += 1
OUTPUT inserted.TenantId, inserted.Id
FROM dbo.Documents d WITH (UPDLOCK, READPAST, ROWLOCK)
WHERE d.Status IN ('Pending','Sending')
  AND d.NextAttemptAt <= SYSUTCDATETIME()
  AND (d.LockedUntil IS NULL OR d.LockedUntil < SYSUTCDATETIME());
```

Los lotes de anulación se reclaman igual; en `AwaitingTicket` el reclamo solo toma el lock, sin cambiar el estado.

**SUNAT responde tarde**: si se agota el timeout, el comprobante queda `Pending` y la API responde 202. Una respuesta que ya no se escucha se pierde; el reintento reenvía el mismo XML y SUNAT devuelve el CDR o el código 1033, tratado como arriba. Lo mismo ocurre si el proceso cae entre la respuesta y el guardado. Para `sendSummary` sin ticket, se reenvía el mismo archivo; si SUNAT responde que ya fue presentado, el lote pasa a `NeedsReview`.

### 3.5 Política de reintentos

| Elemento | Esperas (con ±20 % de variación) | Límite |
|---|---|---|
| Envío de comprobante o lote | 30 s, 2 min, 5 min, 15 min, 30 min, 1 h, luego cada 2 h | Plazo de envío SUNAT (`Submission__DeadlineRules`); después `Error` / `Expired`, o `NeedsReview` si el resultado es desconocido |
| `getStatus` con 98 | 5 s, 15 s, 30 s, 1 min, 5 min, luego cada 15 min | 72 h; después `NeedsReview` |
| Webhook | 1 min, 5 min, 30 min, 2 h, 12 h, 24 h | 7 intentos; después `Failed` |

Los reintentos de envío los gobierna **solo la cola**. El `HttpClient` de SUNAT usa `Microsoft.Extensions.Http.Resilience` con timeout y circuit breaker, **sin** reintentos automáticos en `sendBill` ni `sendSummary`. Con el circuito abierto, la emisión sigue aceptando comprobantes en `Pending` (202).

Al actualizar certificado o credenciales, los elementos en `Error` / `Credentials` vuelven a `Pending`.

---

## 4. Contratos HTTP

Base `/api/v1`. JSON `camelCase`, fechas `yyyy-MM-dd`, instantes ISO 8601 UTC, importes como número. Propiedades desconocidas se rechazan (400).

| Método y ruta | Autenticación |
|---|---|
| `POST /tenants` | `X-Platform-Key` |
| `GET /tenants/me/certificate`, `PUT /tenants/me/certificate` | tenant |
| `PUT /tenants/me/credentials` | tenant |
| `GET`, `PUT`, `DELETE /tenants/me/consultation-url` | tenant |
| `POST /tenants/me/api-keys/rotate` | `X-Api-Key` (no JWT) |
| `POST /auth/token` | `X-Api-Key` |
| `POST /documents/invoices` | tenant |
| `POST /documents/credit-notes` | tenant |
| `POST /documents/debit-notes` | tenant |
| `POST /documents/voided` | tenant |
| `GET /documents/voided/{id}` (consulta de ticket) | tenant |
| `GET /documents/{id}`, `/{id}/xml`, `/{id}/cdr`, `/{id}/pdf` | tenant |
| `POST /webhooks`, `GET /webhooks`, `DELETE /webhooks/{id}` | tenant |
| `GET /health/live`, `GET /health/ready` (sin `/api/v1`) | anónimo |

"tenant" = `X-Api-Key: <clave>` o `Authorization: Bearer <jwt>`.

### 4.1 Registro de tenant: `POST /api/v1/tenants`

```json
{
  "ruc": "20601234567",
  "legalName": "BOTICA EJEMPLO S.A.C.",
  "tradeName": "Botica Ejemplo",
  "address": {
    "ubigeo": "150101",
    "department": "LIMA",
    "province": "LIMA",
    "district": "LIMA",
    "urbanization": null,
    "addressLine": "AV. EJEMPLO 123",
    "establishmentCode": "0000"
  },
  "sol": { "user": "MODDATOS", "password": "<clave-sol>" },
  "certificate": { "pfxBase64": "MIIKcQIBAzCC...", "password": "<clave-pfx>" },
  "consultationUrl": "https://botica.ejemplo.com/consulta"
}
```

`201 Created`. La `apiKey` se muestra una sola vez.

```json
{
  "tenantId": "0193c9a1-7b2e-7c11-9f0a-2b1d4e5f6a70",
  "ruc": "20601234567",
  "apiKey": "<api-key>",
  "certificate": {
    "thumbprint": "A1B2C3D4E5F60718293A4B5C6D7E8F9012345678",
    "subject": "CN=BOTICA EJEMPLO S.A.C.",
    "notAfter": "2028-12-01T23:59:59Z"
  },
  "createdAt": "2026-12-03T15:00:00Z"
}
```

Validaciones: RUC válido y no registrado; PFX decodificable (máx. 64 KB), abre con su contraseña, tiene clave privada RSA de 2048 bits o más que pueda firmar y está vigente. Las credenciales SOL no se prueban contra SUNAT en el registro.

Errores: 400, 401 `Auth.PlatformKey.Invalid`, 409 `Tenant.Ruc.Duplicated`, 413, 429.

### 4.2 Certificado, credenciales y claves

`PUT /api/v1/tenants/me/certificate`

```json
{ "pfxBase64": "MIIKcQIBAzCC...", "password": "<clave-pfx>" }
```

`200 OK`: objeto `certificate` como en el registro. El anterior queda inactivo.

`GET /api/v1/tenants/me/certificate`: certificado activo del tenant que llama. `daysRemaining` es negativo si ya venció. Sin certificado activo, 404 `Tenant.Certificate.NotFound`.

```json
{ "thumbprint": "A1B2...", "subject": "CN=BOTICA EJEMPLO S.A.C.", "notBefore": "2026-01-01T00:00:00Z", "notAfter": "2028-12-01T23:59:59Z", "daysRemaining": 729, "isValid": true }
```

`PUT /api/v1/tenants/me/credentials`

```json
{ "user": "MODDATOS", "password": "<clave-sol>" }
```

`204 No Content`.

`POST /api/v1/tenants/me/api-keys/rotate`: sin cuerpo. `200 OK`; la clave usada para llamar vence en 24 h. Una clave que ya está en ese solape no puede rotar otra vez (409 `Auth.ApiKey.AlreadyRotated`).

```json
{ "apiKey": "<nueva-api-key>", "previousKeyExpiresAt": "2026-12-04T15:00:00Z" }
```

`GET /api/v1/tenants/me/consultation-url`: `200 OK` con la URL guardada por el tenant que llama, o `null` si usa la configuración o el texto por defecto.

```json
{ "consultationUrl": "https://botica.ejemplo.com/consulta" }
```

`PUT /api/v1/tenants/me/consultation-url` recibe y devuelve ese mismo objeto (`200 OK`); 400 `Tenant.ConsultationUrl.Invalid`. `DELETE` la quita (`204 No Content`, también si no había). Reglas en §0.

### 4.3 Token: `POST /api/v1/auth/token`

Sin cuerpo, con `X-Api-Key`. `200 OK`:

```json
{ "accessToken": "eyJhbGciOiJIUzI1NiIs...", "tokenType": "Bearer", "expiresIn": 900 }
```

Errores: 401 `Auth.ApiKey.Invalid`, 429.

### 4.4 Factura y boleta: `POST /api/v1/documents/invoices`

| Campo | Obligatorio | Regla |
|---|---|---|
| `externalId` | sí | 1-64 ASCII imprimibles, único por tenant (en SOFIA, el id de la venta) |
| `documentType` | sí | `01` o `03` |
| `series` | sí | 4 alfanuméricos en mayúscula; `F...` para 01, `B...` para 03 |
| `number` | no | si se omite, lo asigna la API |
| `issueDate` | sí | no futura (hora de Lima) y dentro del plazo de envío |
| `issueTime` | no | `HH:mm:ss`; por defecto la hora actual de Lima |
| `currency` | no | `PEN` (defecto) o `USD` |
| `establishmentCode` | no | 4 dígitos; por defecto el del tenant. Equivale a `branch.establishmentCode` |
| `pricesIncludeIgv` | sí | booleano |
| `customer` | 01 sí | en 01, `documentType` = `6`. En 03 es opcional bajo el monto que exige identificación (doc 01); si falta, la API pone "CLIENTES VARIOS" |
| `customer.documentType` | | `-`, `0`, `1`, `4`, `6`, `7` (mismos códigos que SOFIA) |
| `paymentTerms` | no | por defecto contado; crédito solo en 01, con cuotas que suman el total o menos |
| `lines` | sí | 1-500 |
| `lines[].code` | no | máx. 30 |
| `lines[].description` | sí | máx. 500 |
| `lines[].unitCode` | no | `NIU` (defecto), `ZZ` para servicios, u otro del catálogo 03 |
| `lines[].quantity` | sí | > 0, hasta 10 decimales |
| `lines[].unitPrice` | sí | > 0, hasta 10 decimales |
| `lines[].discount` | no | >= 0 y menor que el bruto de la línea |
| `lines[].taxType` | no | `taxed` (defecto), `exempt`, `unaffected`, `free` |
| `lines[].affectationCode` | no | solo `free`: 11-16, 21, 31-36 (defecto 15) |
| `lines[].sunatProductCode` | no | 8 dígitos (UNSPSC) |
| `branch` | no | `{ "name", "address", "establishmentCode" }`; `name` obligatorio (máx. 100), `address` máx. 200, `establishmentCode` 4 dígitos (`0001`, `0002`... para anexos). El nombre y la dirección se imprimen; el código va además en el XML. También en notas |

```json
{
  "externalId": "5b1f2c9e-8a44-4d0b-9c3e-7f21a6d4e001",
  "documentType": "01",
  "series": "F001",
  "number": 125,
  "issueDate": "2026-12-03",
  "issueTime": "10:15:00",
  "currency": "PEN",
  "pricesIncludeIgv": true,
  "customer": {
    "documentType": "6",
    "documentNumber": "20123456789",
    "name": "CLIENTE EJEMPLO S.A.",
    "address": "JR. PRUEBA 456, LIMA"
  },
  "paymentTerms": { "type": "cash", "installments": [] },
  "lines": [
    { "code": "MED-001", "description": "PARACETAMOL 500 MG TABLETA", "unitCode": "NIU", "quantity": 10, "unitPrice": 0.50, "taxType": "taxed" },
    { "code": "MED-090", "description": "MEDICAMENTO EXONERADO", "unitCode": "NIU", "quantity": 1, "unitPrice": 20.00, "taxType": "exempt" }
  ]
}
```

Para crédito: `{ "type": "credit", "installments": [ { "amount": 25.00, "dueDate": "2027-01-02" } ] }`.

`201 Created` con `Location: /api/v1/documents/{id}`. Este es el **recurso `Document`**, común a emisión y consulta:

```json
{
  "id": "0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01",
  "externalId": "5b1f2c9e-8a44-4d0b-9c3e-7f21a6d4e001",
  "documentType": "01",
  "series": "F001",
  "number": 125,
  "fullNumber": "F001-125",
  "issueDate": "2026-12-03",
  "currency": "PEN",
  "status": "Accepted",
  "totals": {
    "taxableAmount": 4.24,
    "exemptAmount": 20.00,
    "unaffectedAmount": 0.00,
    "freeAmount": 0.00,
    "igvAmount": 0.76,
    "totalAmount": 25.00
  },
  "digestValue": "q3Zk8m1Yw0pTn5cVb2sXaE7rLdJ4hGf6uIoP9tKlMnQ=",
  "qrContent": "20601234567|01|F001|125|0.76|25.00|2026-12-03|6|20123456789|",
  "sunat": {
    "responseCode": "0",
    "description": "La Factura numero F001-125, ha sido aceptada",
    "notes": []
  },
  "error": null,
  "links": {
    "self": "/api/v1/documents/0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01",
    "xml": "/api/v1/documents/0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01/xml",
    "cdr": "/api/v1/documents/0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01/cdr",
    "pdf": "/api/v1/documents/0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01/pdf"
  },
  "createdAt": "2026-12-03T15:15:01Z",
  "updatedAt": "2026-12-03T15:15:03Z"
}
```

El contenido exacto de `qrContent` lo define el documento 01.

Las respuestas de emisión pueden añadir `warnings` (lista de `{ "code", "message" }`), descrito en §0.

| HTTP | Cuándo |
|---|---|
| 201 | Creado y con respuesta definitiva: `Accepted`, `Rejected`, `Error` o `NeedsReview` |
| 202 | Creado, sigue `Pending` o `Sending` (mismo cuerpo; `sunat` y `links.cdr` en `null`) |
| 200 | Repetición idempotente: devuelve el estado actual |
| 400 / 401 / 409 / 413 / 422 / 429 | Ver §4.10; no se creó nada ni se consumió número |

El cliente **siempre debe leer `status`**: un 201 no significa aceptado. Ejemplo de rechazo (201):

```json
{
  "status": "Rejected",
  "sunat": { "responseCode": "2335", "description": "El documento electronico ingresado ha sido alterado", "notes": [] },
  "error": null
}
```

Ejemplo de `Error` (201):

```json
{
  "status": "Error",
  "sunat": { "responseCode": "0102", "description": "Usuario o contraseña incorrectos", "notes": [] },
  "error": { "code": "Sunat.Credentials.Invalid", "message": "SUNAT rejected the SOL credentials." }
}
```

(Los dos ejemplos muestran solo los campos relevantes.)

Boleta sin cliente identificado:

```json
{
  "externalId": "9c2d7a10-0f4b-4a8e-b1d2-33c4e5f6a002",
  "documentType": "03",
  "series": "B001",
  "issueDate": "2026-12-03",
  "pricesIncludeIgv": true,
  "lines": [ { "description": "ALCOHOL 70 % 250 ML", "quantity": 1, "unitPrice": 4.50 } ]
}
```

### 4.5 Nota de crédito: `POST /api/v1/documents/credit-notes`

El comprobante afectado debe existir en el tenant y estar `Accepted`. Cliente y moneda se heredan de él. La serie empieza con la misma letra (`F` o `B`). `reasonCode`: catálogo 09. La suma de notas de crédito no puede superar el total del afectado.

```json
{
  "externalId": "dev-7710-nc",
  "series": "F001",
  "issueDate": "2026-12-03",
  "affectedDocument": { "documentType": "01", "series": "F001", "number": 125 },
  "reasonCode": "07",
  "reason": "Devolución de 2 unidades",
  "pricesIncludeIgv": true,
  "lines": [
    { "code": "MED-001", "description": "PARACETAMOL 500 MG TABLETA", "quantity": 2, "unitPrice": 0.50, "taxType": "taxed" }
  ]
}
```

Respuesta: recurso `Document` con `documentType: "07"`, más:

```json
{
  "fullNumber": "F001-1",
  "status": "Accepted",
  "totals": { "taxableAmount": 0.85, "exemptAmount": 0.00, "unaffectedAmount": 0.00, "igvAmount": 0.15, "totalAmount": 1.00 },
  "affectedDocument": { "id": "0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01", "documentType": "01", "series": "F001", "number": 125 }
}
```

`number` es opcional, como en facturas. Códigos HTTP iguales a §4.4, más 409 `Document.Affected.NotAccepted` y 422 `Document.Affected.NotFound`.

Motivo 13 (corrige el monto pendiente o las cuotas de una factura al crédito). El total de la nota es cero:

```json
{
  "externalId": "cuotas-0001",
  "series": "F001",
  "issueDate": "2026-12-03",
  "affectedDocument": { "documentType": "01", "series": "F001", "number": 126 },
  "reasonCode": "13",
  "reason": "Nuevo cronograma de cuotas",
  "paymentTerms": { "type": "credit", "installments": [ { "amount": 40.00, "dueDate": "2027-01-04" }, { "amount": 60.00, "dueDate": "2027-02-04" } ] }
}
```

Errores propios: 400 `Document.Affected.NotInvoice`, `Document.Lines.NotAllowed`, `Document.PricesIncludeIgv.NotAllowed`, `Document.PaymentTerms.Invalid`; 422 `Document.Affected.NotOnCredit`.

### 4.6 Nota de débito: `POST /api/v1/documents/debit-notes`

Mismo contrato que la nota de crédito, con `reasonCode` del catálogo 10 y sin tope de monto.

```json
{
  "externalId": "mora-0001",
  "series": "F001",
  "issueDate": "2026-12-03",
  "affectedDocument": { "documentType": "01", "series": "F001", "number": 125 },
  "reasonCode": "01",
  "reason": "Intereses por mora",
  "pricesIncludeIgv": true,
  "lines": [ { "description": "INTERES POR MORA", "unitCode": "ZZ", "quantity": 1, "unitPrice": 11.80 } ]
}
```

Respuesta: recurso `Document` con `documentType: "08"` y totales `taxableAmount: 10.00`, `igvAmount: 1.80`, `totalAmount: 11.80`.

### 4.7 Anulación: `POST /api/v1/documents/voided`

```json
{
  "externalId": "anul-2026-12-03-001",
  "documents": [
    { "documentId": "0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01", "reason": "ERROR EN EL RUC" },
    { "documentId": "0193c9c0-2222-7d33-8e44-5f6a7b8c9d02", "reason": "VENTA NO REALIZADA" }
  ]
}
```

Decisión interna:

- 01, y 07/08 que afectan a 01: Comunicación de Baja (`RA`).
- 03, y 07/08 que afectan a 03: Resumen Diario (`RC`) con estado de anulación.
- Se crea un lote por cada par (tipo de lote, fecha de emisión), respetando el máximo de líneas por lote del documento 01.

Precondiciones (si una falla, no se crea nada): cada comprobante existe, está `Accepted`, está dentro del plazo de anulación (doc 01), no tiene otra anulación viva y no tiene notas vigentes que no se anulen en la misma petición. Máximo 100 comprobantes.

`202 Accepted` (200 si es repetición idempotente):

```json
{
  "externalId": "anul-2026-12-03-001",
  "batches": [
    {
      "id": "0193c9d1-3333-7d33-8e44-5f6a7b8c9d03",
      "kind": "RA",
      "identifier": "RA-20261203-1",
      "referenceDate": "2026-12-03",
      "status": "AwaitingTicket",
      "ticket": "1764775012345",
      "documentIds": [ "0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01" ],
      "links": { "self": "/api/v1/documents/voided/0193c9d1-3333-7d33-8e44-5f6a7b8c9d03" }
    },
    {
      "id": "0193c9d1-4444-7d33-8e44-5f6a7b8c9d04",
      "kind": "RC",
      "identifier": "RC-20261203-1",
      "referenceDate": "2026-12-03",
      "status": "Pending",
      "ticket": null,
      "documentIds": [ "0193c9c0-2222-7d33-8e44-5f6a7b8c9d02" ],
      "links": { "self": "/api/v1/documents/voided/0193c9d1-4444-7d33-8e44-5f6a7b8c9d04" }
    }
  ]
}
```

La petición intenta `sendSummary` de cada lote; el ticket lo consulta el worker. Si el `externalId` corresponde a un lote en `Error`, repetir la petición lo reactiva.

Errores: 404 `Document.NotFound`, 409 `Void.Document.NotAccepted`, `Void.Document.AlreadyInBatch`, `Void.Document.HasActiveNotes`, `Void.ExternalId.Conflict`, 422 `Void.Document.DeadlineExceeded`.

### 4.8 Consulta de ticket y de comprobantes

`GET /api/v1/documents/voided/{id}` → `200 OK` (devuelve el estado guardado, no llama a SUNAT):

```json
{
  "id": "0193c9d1-3333-7d33-8e44-5f6a7b8c9d03",
  "kind": "RA",
  "identifier": "RA-20261203-1",
  "referenceDate": "2026-12-03",
  "status": "Accepted",
  "ticket": "1764775012345",
  "sunat": { "responseCode": "0", "description": "La Comunicacion de baja RA-20261203-1, ha sido aceptada", "notes": [] },
  "error": null,
  "documentIds": [ "0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01" ],
  "createdAt": "2026-12-03T16:00:00Z",
  "updatedAt": "2026-12-03T16:00:20Z"
}
```

`GET /api/v1/documents/{id}` → `200` con el recurso `Document`; 404 `Document.NotFound` (también si es de otro tenant).

| Ruta | 200 | 404 |
|---|---|---|
| `/{id}/xml` | `application/xml`, XML firmado, `{RUC}-{tipo}-{serie}-{numero}.xml` | `Document.NotFound` |
| `/{id}/cdr` | `application/zip`, `R-...zip` original | `Document.Cdr.NotAvailable` |
| `/{id}/pdf?format=a4\|ticket80\|ticket58` | `application/pdf`, generado al vuelo con QR; si no está `Accepted`, lleva el estado bien visible. 400 `Document.Pdf.Format.Invalid` con otro formato | `Document.NotFound` |

### 4.9 Webhooks

`POST /api/v1/webhooks`

```json
{
  "url": "https://erp.ejemplo.com/hooks/sunat",
  "events": [ "document.accepted", "document.rejected", "document.error", "document.needs_review", "document.voided", "void.rejected" ]
}
```

`201 Created`; el `secret` se muestra una sola vez:

```json
{
  "id": "0193c9e0-5555-7d33-8e44-5f6a7b8c9d05",
  "url": "https://erp.ejemplo.com/hooks/sunat",
  "events": [ "document.accepted", "document.rejected", "document.error", "document.needs_review", "document.voided", "void.rejected" ],
  "secret": "<secreto-del-webhook>",
  "createdAt": "2026-12-03T15:00:00Z"
}
```

`GET /api/v1/webhooks` → `200` `{ "items": [ { "id", "url", "events", "createdAt" } ] }`. `DELETE /api/v1/webhooks/{id}` → `204`.

Errores: 400 `Webhook.Url.NotAllowed`, 409 `Webhook.Url.Duplicated`, `Webhook.Limit.Exceeded`, 404 `Webhook.NotFound`.

Entrega: `POST` al destino; cualquier 2xx es éxito. Entrega al menos una vez y sin orden garantizado: deduplica por `eventId`.

```http
Content-Type: application/json
X-Webhook-Id: 0193c9e5-6666-7d33-8e44-5f6a7b8c9d06
X-Webhook-Signature: t=1764775012,v1=<hex HMAC-SHA256(secret, t + "." + body)>
```

```json
{
  "eventId": "0193c9e5-6666-7d33-8e44-5f6a7b8c9d06",
  "eventType": "document.accepted",
  "occurredAt": "2026-12-03T15:15:03Z",
  "data": {
    "documentId": "0193c9b4-1a2b-7d33-8e44-5f6a7b8c9d01",
    "externalId": "5b1f2c9e-8a44-4d0b-9c3e-7f21a6d4e001",
    "documentType": "01",
    "series": "F001",
    "number": 125,
    "status": "Accepted",
    "sunatCode": "0"
  }
}
```

En `void.rejected`, `data` lleva `voidBatchId`, `externalId`, `status` y `sunatCode`.

### 4.10 Errores: ProblemDetails y catálogo

`Content-Type: application/problem+json`. `code` es estable; `detail` está en inglés y no debe interpretarse.

```json
{
  "type": "about:blank",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more fields are invalid.",
  "code": "Request.Validation",
  "traceId": "0HN8A1B2C3D4E:00000001",
  "errors": {
    "lines[0].quantity": [ "Document.Line.Quantity.NotPositive" ],
    "customer.documentNumber": [ "Document.Customer.DocumentNumber.Invalid" ]
  }
}
```

| HTTP | `code` |
|---|---|
| 400 | `Request.Validation`, `Request.Invalid` (JSON ilegible), `Tenant.Ruc.Invalid`, `Tenant.Certificate.RucMismatch`, `Document.ExchangeRate.Invalid`, `Tenant.Certificate.Invalid`, `Tenant.Certificate.WrongPassword`, `Tenant.Certificate.Expired`, `Document.Series.Invalid`, `Document.IssueDate.Invalid`, `Document.Customer.Required`, `Document.Customer.DocumentType.Invalid`, `Document.Customer.DocumentNumber.Invalid`, `Document.Lines.Empty`, `Document.Lines.TooMany`, `Document.Line.Quantity.NotPositive`, `Document.Line.UnitPrice.NotPositive`, `Document.Line.Discount.Invalid`, `Document.Line.Amount.NotPositive`, `Document.Total.TooLarge`, `Document.PaymentTerms.Invalid`, `Document.PaymentTerms.NotAllowed`, `Document.Lines.NotAllowed`, `Document.PricesIncludeIgv.NotAllowed`, `Document.Affected.NotInvoice`, `Document.ReasonCode.Invalid`, `Document.Branch.Name.Invalid`, `Document.Branch.Address.Invalid`, `Document.Branch.EstablishmentCode.Invalid`, `Document.Branch.EstablishmentCode.Mismatch`, `Document.Branch.EstablishmentCode.NotFiscalAddress`, `Document.Branch.EstablishmentCode.Required`, `Tenant.ConsultationUrl.Invalid`, `Document.Pdf.Format.Invalid`, `Webhook.Url.NotAllowed` |
| 401 | `Auth.Required`, `Auth.ApiKey.Invalid`, `Auth.Token.Invalid`, `Auth.PlatformKey.Invalid` |
| 403 | `Tenant.Inactive` |
| 404 | `Tenant.Certificate.NotFound`, `Document.NotFound`, `Document.Cdr.NotAvailable`, `Void.NotFound`, `Webhook.NotFound` |
| 409 | `Tenant.Ruc.Duplicated`, `Document.ExternalId.Conflict`, `Document.Number.Duplicated`, `Document.Affected.NotAccepted`, `Auth.ApiKey.AlreadyRotated`, `Void.ExternalId.Conflict`, `Void.Document.NotAccepted`, `Void.Document.AlreadyInBatch`, `Void.Document.HasActiveNotes`, `Webhook.Url.Duplicated`, `Webhook.Limit.Exceeded`, `Concurrency.Conflict` |
| 413 | `Request.TooLarge` |
| 422 | `Document.Affected.NotFound`, `Document.Affected.AmountExceeded`, `Document.Affected.NotOnCredit`, `Document.Series.Exhausted`, `Tenant.Certificate.Unusable` (vencido o inservible al firmar), `Void.Document.DeadlineExceeded` |
| 429 | `Request.RateLimited` (con `Retry-After`) |
| 500 | `Server.Unexpected` |

Los fallos de SUNAT **no** son errores HTTP: se reflejan en `status`, `sunat` y `error` del recurso. Códigos de `error.code`: `Sunat.Credentials.Invalid`, `Sunat.Content.Invalid`, `Sunat.Submission.Expired`, `Sunat.Submission.OutcomeUnknown`, `Sunat.Response.Unresolved`.

### 4.11 Health

- `/health/live`: el proceso responde.
- `/health/ready`: la base de datos responde y la clave maestra está cargada. SUNAT no participa: su caída no debe sacar instancias.

Respuesta `200 { "status": "Healthy" }` o `503 { "status": "Unhealthy" }`, sin detalles internos.

### 4.12 Cómo alimentarlo desde SOFIA (sin acoplarse)

| SOFIA | API |
|---|---|
| `Venta.Id` | `externalId` |
| `TipoComprobante` (`01,03,07,08`) | `documentType` o endpoint; `Ticket` y `Proforma` no se envían |
| `SunatSerieFiscal.PrefijoSerie` / `NumeroCorrelativo` | `series` / `number` |
| `TipoDocIdentidadCliente`, `NumeroIdentidadCliente`, `RazonSocialCliente` | `customer.*` |
| `DetalleVenta.CantidadVendida` / `PrecioFijadoUnidad` | `quantity` / `unitPrice` con `pricesIncludeIgv: true` |
| `VentaServicio.Precio` | línea con `unitCode: "ZZ"`, cantidad 1 |
| `DevolucionCabecera.MotivoSunatCatalogo` / `SustentoDescriptivo` | `reasonCode` / `reason` (máx. 255) |
| `HashFirmaDigital` | `digestValue` |
| `EstadoAceptacion` | `status` (`Accepted`→`Aceptado`, `Rejected`→`Rechazado`, `Voided`→`Anulado`, resto `NoEnviado`) |

---

## 5. Seguridad

### 5.1 Autenticación

- **Plataforma**: `X-Platform-Key` contra `Auth__PlatformKey` (mínimo 32 caracteres), comparación en tiempo constante. Solo sirve para registrar tenants.
- **API key**: `sbk_<prefijo 8>_<32 bytes aleatorios en base64url>`. Se busca por prefijo y se compara el SHA-256 con `CryptographicOperations.FixedTimeEquals`.
- **JWT**: HS256 con `Auth__JwtSigningKey` (32 bytes o más), 15 min, claims `sub` = id de la API key y `tid` = tenant; valida emisor, audiencia y expiración. En cada petición se comprueba que el tenant esté activo y la clave no revocada.
- `FallbackPolicy` exige autenticación; lo anónimo se declara explícitamente.

### 5.2 Aislamiento multi-tenant

- `TenantId` sale solo de la credencial, nunca del cuerpo, la ruta o una cabecera del cliente.
- Global query filter de EF Core en todas las entidades de tenant; `SaveChanges` rechaza escrituras con `TenantId` distinto al del contexto.
- Toda consulta Dapper lleva `WHERE TenantId = @TenantId`.
- `IgnoreQueryFilters` y las consultas entre tenants se permiten solo en autenticación, reclamo de colas y re-cifrado. Tras reclamar un ítem, el worker abre un scope con su `TenantId`.
- Recursos ajenos responden 404.
- Pruebas obligatorias: integración (el tenant B no puede leer, anular ni descargar nada de A, en cada endpoint) y arquitectura (toda entidad de tenant tiene query filter).

### 5.3 Cifrado y rotación

- AES-256-GCM (`AesGcm`), nonce aleatorio de 12 bytes por cifrado, tag de 16, AAD = `tenantId|purpose` (impide copiar un secreto entre tenants o columnas).
- Claves maestras de 32 bytes en base64: `Encryption__Keys__<keyId>` y `Encryption__ActiveKeyId`. Cada fila guarda su `KeyId`.
- **Rotación de la clave maestra**: agrega la nueva, cámbiala como activa y reinicia; `SecretReencryptionService` re-cifra lo pendiente. Retira la antigua cuando ninguna fila la use.
- Los secretos se descifran justo antes de usarse, no se cachean y se limpian con `CryptographicOperations.ZeroMemory`. El certificado se desecha tras firmar.
- Si se pierde la clave maestra, cada tenant debe volver a cargar certificado y credenciales: protégela con soft delete y purge protection en Key Vault.
- Aviso por log cuando un certificado vence en menos de 30 días.

### 5.4 SSRF en webhooks

- Solo `https`, puerto 443, sin userinfo ni IP literal; máximo 500 caracteres.
- La IP se valida **al conectar** (`SocketsHttpHandler.ConnectCallback`: resolver, filtrar y conectar a la IP validada), para evitar DNS rebinding. Se repite la validación al registrar para dar un error temprano.
- Bloqueados: loopback, privadas (RFC 1918), link-local (incluye `169.254.169.254`), CGNAT `100.64/10`, multicast, reservadas, `0.0.0.0/8`, `::1`, `fc00::/7`, `fe80::/10` e IPv4 mapeadas en IPv6. También `168.63.129.16` (Azure).
- `AllowAutoRedirect = false`, `UseProxy = false`, timeout 10 s, no se lee el cuerpo de la respuesta.
- `Webhooks__AllowInsecureTargets` (para pruebas locales) solo tiene efecto en `Development`.
- La URL de SUNAT viene de configuración, nunca de una petición.

### 5.5 Límites y abuso

| Límite | Valor |
|---|---|
| Cuerpo por defecto | 512 KB |
| `POST /tenants` y certificado | 128 KB (PFX decodificado máx. 64 KB) |
| Líneas por comprobante | 500 |
| ZIP de CDR | 1 entrada XML, máx. 5 MB descomprimido |
| Rate limit por tenant | 300 por minuto |
| `/auth/token` por IP | 10 por minuto |
| `/tenants` por IP | 5 por minuto |
| Fallos de autenticación por IP | 20 por minuto |

Se usa el rate limiter de ASP.NET Core, en memoria por instancia. La IP real se toma de `X-Forwarded-For` solo desde los proxies configurados.

HTTPS obligatorio y HSTS fuera de Development; sin CORS (es una API entre servidores); cabecera `Server` desactivada.

### 5.6 Logs

Nunca se registran: cuerpos de petición o respuesta, cabeceras `Authorization`, `X-Api-Key`, `X-Platform-Key`, PFX, contraseñas, clave SOL, secretos de webhook, envelopes SOAP, XML, CDR, ni nombres o documentos de clientes. Sí: `traceId`, `tenantId`, `documentId`, operación, código SUNAT y duración. Los errores de SQL se registran por nombre de restricción, no con el mensaje (puede incluir valores). Los 500 devuelven solo el `traceId`.

---

## 6. Despliegue y configuración

### 6.1 Local

API en `http://localhost:5080`; SQL Server propio en `127.0.0.1,14340` (publicado solo en IPv4: con `localhost` la conexión puede fallar; contenedor aparte, no `sqlserver_db`). DbUp se ejecuta antes de la API.

### 6.2 Azure

**Azure Container Apps** con:

- Una Container App (imagen Linux .NET 10), ingress HTTPS, **mínimo 1 réplica** (los workers viven en el proceso; con escala a cero no habría reintentos). El reclamo con lease permite varias réplicas.
- Un Container Apps Job que ejecuta `SunatBilling.DbUp` antes de cada despliegue, con un login con permisos DDL.
- Azure SQL Database; la API usa Managed Identity con solo lectura y escritura de datos.
- Azure Key Vault con soft delete y purge protection, accedido con Managed Identity (`Key Vault Secrets User`). Se carga como proveedor de configuración (`AddAzureKeyVault`) cuando existe `KeyVault__Uri`; en los nombres de secreto, `--` equivale a `__`.
- Application Insights o Log Analytics para logs y para alertar sobre `Error`, `NeedsReview` y webhooks `Failed`.
- Probes: liveness `/health/live`, readiness `/health/ready`.

### 6.3 Variables de entorno

| Variable | Ejemplo o defecto | Secreto |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` | no |
| `ASPNETCORE_URLS` | `http://+:8080` (local `http://localhost:5080`) | no |
| `ConnectionStrings__Default` | cadena de conexión | sí |
| `KeyVault__Uri` | `https://<vault>.vault.azure.net/` | no |
| `Auth__PlatformKey` | | sí |
| `Auth__JwtSigningKey` | | sí |
| `Auth__JwtIssuer`, `Auth__JwtAudience` | `sunat-billing-api` | no |
| `Auth__JwtLifetimeMinutes` | `15` | no |
| `Encryption__ActiveKeyId` | `k1` | no |
| `Encryption__Keys__k1` | 32 bytes en base64 | sí |
| `Sunat__BillServiceUrl` | `https://e-beta.sunat.gob.pe/ol-ti-itcpfegem-beta/billService` | no |
| `Sunat__CdrQueryUrl` | vacío en Beta | no |
| `Sunat__TimeoutSeconds` | `30` | no |
| `Sunat__IgvRate` | `0.18` | no |
| `Submission__DeadlineRules__0__EffectiveFrom` (y resto de la regla) | vacío usa las reglas internas | no |
| `Signature__SignatureAlgorithm` / `DigestAlgorithm` / `Canonicalization` | `RsaSha256` / `Sha256` / `Exclusive` | no |
| `Pdf__RegularFontPath` / `Pdf__BoldFontPath` | fuentes del sistema | no |
| `Pdf__ConsultationUrl`, `Pdf__Tenants__<RUC>__ConsultationUrl` (respaldo si el tenant no guardó la suya; `https` fuera de `Development`) | vacío | no |
| `Submission__PollSeconds` | `5` | no |
| `RateLimiting__TenantPerMinute` | `300` | no |
| `ForwardedHeaders__KnownNetworks__0` | red del ingress, obligatoria fuera de Development | no |
| `ForwardedHeaders__NoProxy` | `false` | no |
| `Certificate__RequireRucMatch` | `true` | no |
| `Webhooks__AllowInsecureTargets` | `false` | no |

La aplicación valida la configuración al arrancar y no inicia si falta un secreto, si la clave activa no existe o si no mide 32 bytes. El repositorio solo contiene valores de ejemplo; las credenciales públicas de SUNAT Beta van únicamente en configuración de ejemplo o Development.

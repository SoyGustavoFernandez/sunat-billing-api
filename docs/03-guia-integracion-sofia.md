# 03. Guía de integración: SOFIA con sunat-billing-api

Cómo hacer que el backend de SOFIA (.NET 10) envíe a SUNAT los comprobantes que ya numera cuando se cobra una venta en el POS.

Es una **propuesta**: no se ha modificado nada en `sofia-apis`. El código C# de esta guía compila sobre una copia del código de SOFIA (2026-12-03), con la salvedad de la sección 11: no se ha ejecutado contra una base de datos ni contra la API.

Las rutas de SOFIA son relativas a `sofia-apis/src` y los números de línea corresponden a esa fecha.

## 1. Qué hace SOFIA hoy

| Qué | Dónde |
|---|---|
| Venta al contado: cobra y emite la boleta | `SOFIA.Application/Ventas/Commands/CreateVenta/CreateVentaCommandHandler.cs`, `CobrarAsync`, líneas 122 y 134 |
| Venta pendiente que se cobra después | `SOFIA.Application/Ventas/Commands/CompletarVenta/CompletarVentaCommandHandler.cs`, líneas 90, 104 y 106 |
| Genera el comprobante local en `NoEnviado` | `SOFIA.Application/Ventas/Common/VentaComprobanteGenerator.cs`, `EmitirBoletaAsync` (línea 15) y `GenerateAsync` (línea 41) |
| Desglosa el IGV de todo el total entre 1.18 | mismo archivo, `DesglosarIgv`, líneas 94 a 98 |
| Evento de venta cobrada | `SOFIA.Application/Ventas/Events/VentaCompletadaEvent.cs`, línea 6 |
| El evento se guarda como outbox | `SOFIA.Infrastructure/Persistence/ApplicationDbContext.cs`, líneas 127 a 145 |
| El outbox se publica cada 10 segundos | `SOFIA.Infrastructure/Services/OutboxProcessor.cs` |
| Anulación: marca el comprobante como `Anulado` solo en local | `SOFIA.Application/Ventas/Commands/AnularVenta/AnularVentaCommandHandler.cs`, líneas 66 a 81 |
| Devolución: crea una nota de crédito local | `SOFIA.Application/Devoluciones/Commands/ProcesarDevolucion/ProcesarDevolucionCommandHandler.cs`, `GenerateCreditNoteAsync`, líneas 198 a 217 |
| Estados | `SOFIA.Domain/Enums/EstadoComprobanteSunat.cs`: `NoEnviado`, `Aceptado`, `Rechazado`, `Anulado` |
| Numeración | `SunatSerieFiscal` y `IncrementarCorrelativoSunatAsync` (`ApplicationDbContext.cs`, línea 195) |

## 2. Punto de enganche

**No llames a la API desde los handlers de venta.** Corren dentro de una transacción (`TransactionBehavior`), con bloqueo de stock: una llamada HTTP que espera a SUNAT alargaría los bloqueos del POS.

**Tampoco envíes desde un handler de `VentaCompletadaEvent`.** Hoy ningún handler lo escucha y el `OutboxProcessor` no sirve como cola de envío:

- Si un handler lanza una excepción, guarda `ErrorPublicacion` y el filtro de la línea 44 no vuelve a tomar el evento: no hay reintentos.
- Las devoluciones y anulaciones no publican ningún evento.

**La propuesta: la tabla `SUNAT_Comprobantes_Emitidos` ya es el outbox.** Se escribe en la misma transacción que la venta (y que la devolución), y cada fila en `NoEnviado` es trabajo pendiente. Un `BackgroundService` nuevo la recorre.

```mermaid
sequenceDiagram
    participant POS
    participant SOFIA as SOFIA (handler)
    participant DB as BD de SOFIA
    participant W as SunatEnvioWorker
    participant API as sunat-billing-api
    POS->>SOFIA: cobrar venta
    SOFIA->>DB: venta + comprobante NoEnviado (misma transacción)
    SOFIA-->>POS: respuesta inmediata
    W->>DB: comprobantes sin envío
    W->>DB: guarda SUNAT_Envios (payload fijo)
    W->>API: POST /documents/invoices
    API-->>W: 201, 202, 200 o error
    W->>DB: Aceptado, Rechazado, reintento o fallo
    API-->>SOFIA: webhook firmado (despierta el envío)
```

Con esto, los handlers de venta, anulación y devolución **no cambian**. El único registro nuevo es una línea en `SOFIA.Infrastructure/DependencyInjection.cs`, junto a `AddHostedService<OutboxProcessor>()` (línea 146):

```csharp
_ = services.AddSunatBilling(configuration);
```

## 3. Cambios necesarios en SOFIA

### 3.1 Imprescindibles para esta guía

1. Dos tablas nuevas: `SUNAT_Envios` y `SUNAT_Configuracion` (sección 5).
2. Un método en `SunatComprobanteEmitido` para guardar la respuesta (sección 6.1). Hoy solo existe `Update`, que obliga a repasar todos los campos.
3. Un servicio de cifrado para la API key y el secreto de webhook (`ISecretosSunat`). SOFIA no tiene ninguno; usa ASP.NET Data Protection con el llavero persistido fuera del contenedor, o Key Vault.
4. Los archivos nuevos de la sección 6, el registro de la sección 2 y el controller del webhook.
5. La serie de nota de crédito de cada sucursal debe empezar con `B`. Hoy se acepta `B` o `F` (`SunatSerieFiscal.EsPrefijoValido`) y la API exige la misma letra que el comprobante afectado.

### 3.2 Lo que SOFIA no tiene hoy

Esto no lo resuelve la guía. Decídelo antes de facturar de verdad.

| Falta | Consecuencia |
|---|---|
| **Afectación IGV por producto** | Todo se declara gravado al 18 % (`DesglosarIgv`, `MontoExonerado = 0`). Un medicamento exonerado o inafecto saldría mal declarado. Hace falta el campo en `Medicamento` y `ServicioCatalogo`, copiarlo a la línea de venta y enviarlo en `taxType` |
| **Importe de línea guardado** | `PrecioFijadoUnidad` es `DECIMAL(10,2)` por unidad base (precio de presentación dividido entre sus unidades), así que `cantidad * precio` puede no sumar `MontoTotalBruto`. La guía usa el precio actual de la presentación y, si no cuadra, no envía (`Sunat.TotalNoCuadra`). Guarda en `DetalleVenta` la descripción, la cantidad, el precio vendido y el importe |
| **Líneas de precio cero** | `DetalleVenta` admite precio 0; la API exige `unitPrice > 0`. Los obsequios deben ir como `taxType: free` con valor referencial |
| **Facturas** | El POS solo emite boletas (`EmitirBoletaAsync`). Hace falta elegir tipo de comprobante, exigir RUC válido y usar la serie `F` |
| **Dos series de nota de crédito** | Con facturas necesitarás una serie `FC..` y otra `BC..` activas a la vez; el índice `UX_SUNAT_Series_Fiscales_Sucursal_Tipo_Activa` solo permite una |
| **Notas de débito** | No existe el flujo |
| **Cliente obligatorio sobre S/ 700** | El POS permite boletas anónimas de cualquier monto; la API las rechaza (`Document.Customer.Required`). En moneda distinta de PEN una boleta anónima exige además `exchangeRate` y `total × exchangeRate <= 700` |
| **Documento del cliente largo** | SOFIA admite 20 caracteres; la API, 15. La guía envía esas boletas como anónimas |
| **Motivos de devolución** | El validador acepta 2 caracteres cualesquiera. Limítalo al catálogo 09 que admite la API: `01, 02, 03, 05, 06, 07, 08, 09, 10` (la web hoy ofrece `06` y `07`). La API admite además `13` (cuotas), que usa `paymentTerms` en lugar de líneas |
| **Nota de crédito por anulación fuera de plazo** | Pasado el plazo de baja hay que emitir una nota con motivo `01`; SOFIA no tiene ese flujo |
| **Datos fiscales del emisor** | `Empresa` solo tiene nombre y RUC (validado por longitud, no por dígito verificador). Para registrar el tenant faltan razón social, ubigeo, departamento, provincia, distrito y dirección fiscal |
| **Código de establecimiento por sucursal** | `Sucursal` no lo tiene, así que todo sale con el del tenant. Agrega el campo (`0000` solo para el local del domicilio fiscal; `0001`, `0002`... para los anexos declarados a SUNAT) y envíalo en `branch.establishmentCode`. Con `0000` la API solo admite la dirección fiscal registrada (400 `Document.Branch.EstablishmentCode.NotFiscalAddress`), así que envía la línea fiscal exacta u omite `branch.address`; sin código y con otra dirección emite en `0000` y avisa en `warnings` |
| **Código de producto SUNAT** | No existe; revisa su obligatoriedad desde 2027 (`lines[].sunatProductCode`) |
| **Pantalla de seguimiento** | No hay dónde ver `Fallido` o `Rechazado`, reintentar, ni descargar el PDF. SOFIA debe actuar de intermediario: la web no puede llevar la API key |
| **Datos impresos** | El ticket actual no tiene hash ni QR. Imprime el PDF de la API (`a4`, `ticket80` o `ticket58`, sección 6.3) o usa `digestValue` y `qrContent` en el tuyo |

## 4. Configuración por tenant

Cada empresa de SOFIA es un tenant de la API, identificado por su RUC.

**Alta (una vez, la hace el operador de la plataforma):**

1. `POST /api/v1/tenants` con `X-Platform-Key`, datos fiscales, usuario SOL y PFX (el certificado debe declarar el RUC que registras). La clave de plataforma **no** se configura en SOFIA, y SOFIA no almacena certificados ni claves SOL.
2. Cifra la `apiKey` devuelta (se muestra una sola vez) y guárdala en `SUNAT_Configuracion`.
3. Opcional: `POST /api/v1/webhooks` con la URL `https://<sofia>/api/v1/webhooks/sunat/{empresaId}`; cifra y guarda el `secret`.
4. Opcional: `PUT /api/v1/tenants/me/consultation-url` con `{ "consultationUrl": "https://..." }` (o `consultationUrl` en el paso 1) para que el pie del PDF muestre la página de consulta de la empresa. Solo `https` fuera de `Development`.
5. Fija `DesdeUtc` con la fecha de arranque. Los comprobantes anteriores no se envían: los vencidos serían rechazados con `Document.IssueDate.Invalid` (3 días para factura, 7 para boleta).

**Global**, en `appsettings.json` o variables de entorno:

```json
{ "SunatBilling": { "BaseUrl": "https://<sunat-billing-api>/" } }
```

Sin `BaseUrl`, la integración queda apagada. La API key va en cada petición, nunca en `DefaultRequestHeaders`, porque cambia según la empresa. Para rotarla: `POST /api/v1/tenants/me/api-keys/rotate` y guarda la nueva antes de 24 horas. La clave anterior no puede volver a rotar (409 `Auth.ApiKey.AlreadyRotated`): la siguiente rotación se hace con la nueva.

Numeración: SOFIA sigue numerando y envía `number`. No mezcles en una serie números de SOFIA y números automáticos de la API, y no reutilices en Beta una serie que ya usó otro emisor.

## 5. Base de datos

Script nuevo en `SOFIA.DbUp/Scripts` (el siguiente número libre; hoy el último es `0037`):

```sql
IF OBJECT_ID('SUNAT_Envios') IS NULL
    CREATE TABLE SUNAT_Envios (
        Envio_ID UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
        TenantId UNIQUEIDENTIFIER NOT NULL,
        ComprobanteId UNIQUEIDENTIFIER NOT NULL REFERENCES SUNAT_Comprobantes_Emitidos(Comprobante_ID),
        ExternalId NVARCHAR(64) NOT NULL,
        Ruta NVARCHAR(100) NOT NULL,
        PayloadJson NVARCHAR(MAX) NOT NULL,
        DocumentoApiId UNIQUEIDENTIFIER NULL,
        Estado NVARCHAR(20) NOT NULL,
        Intentos INT NOT NULL,
        ProximoIntentoUtc DATETIME2(3) NOT NULL,
        UltimoCodigo NVARCHAR(100) NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        CreatedBy VARCHAR(100) NULL,
        LastModifiedAt DATETIMEOFFSET NULL,
        LastModifiedBy VARCHAR(100) NULL,
        IsDeleted BIT NOT NULL DEFAULT 0,
        DeletedAt DATETIMEOFFSET NULL,
        DeletedBy VARCHAR(100) NULL,
        CONSTRAINT UX_SUNAT_Envios_Comprobante UNIQUE (ComprobanteId)
    );
GO

IF OBJECT_ID('SUNAT_Configuracion') IS NULL
    CREATE TABLE SUNAT_Configuracion (
        Configuracion_ID UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
        TenantId UNIQUEIDENTIFIER NOT NULL,
        Habilitado BIT NOT NULL,
        ApiKeyCifrada NVARCHAR(1000) NOT NULL,
        WebhookSecretCifrado NVARCHAR(1000) NULL,
        DesdeUtc DATETIME2(3) NOT NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        CreatedBy VARCHAR(100) NULL,
        LastModifiedAt DATETIMEOFFSET NULL,
        LastModifiedBy VARCHAR(100) NULL,
        IsDeleted BIT NOT NULL DEFAULT 0,
        DeletedAt DATETIMEOFFSET NULL,
        DeletedBy VARCHAR(100) NULL,
        CONSTRAINT UX_SUNAT_Configuracion_Tenant UNIQUE (TenantId)
    );
GO
```

El estado de envío va aparte de `EstadoAceptacion` a propósito: `Anular()` sobrescribe ese campo con `Anulado` y se perdería si SUNAT ya había aceptado el comprobante.

## 6. Código

### 6.1 Dominio

`SOFIA.Domain/Entities/SunatEnvio.cs`

```csharp
using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

public enum EstadoEnvioSunat { Pendiente, EnProceso, Aceptado, Rechazado, Fallido, BajaEnCurso, DadoDeBaja }

// Local delivery state of one comprobante towards the billing API, kept apart from EstadoAceptacion
public sealed class SunatEnvio : BaseEntity
{
    private SunatEnvio() { }

    public Guid ComprobanteId { get; private set; }
    public string ExternalId { get; private set; } = string.Empty;
    public string Ruta { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public Guid? DocumentoApiId { get; private set; }
    public EstadoEnvioSunat Estado { get; private set; }
    public int Intentos { get; private set; }
    public DateTime ProximoIntentoUtc { get; private set; }
    public string? UltimoCodigo { get; private set; }

    // The payload is stored once so every retry sends exactly the same request
    public static SunatEnvio Crear(Guid empresaId, Guid comprobanteId, string externalId, string ruta, string payloadJson) => new()
    {
        TenantId = empresaId,
        ComprobanteId = comprobanteId,
        ExternalId = externalId,
        Ruta = ruta,
        PayloadJson = payloadJson,
        Estado = EstadoEnvioSunat.Pendiente,
        ProximoIntentoUtc = DateTime.UtcNow
    };

    public void Registrar(EstadoEnvioSunat estado, Guid? documentoApiId, string? codigo)
    {
        Estado = estado;
        DocumentoApiId = documentoApiId ?? DocumentoApiId;
        UltimoCodigo = Recortar(codigo);
        Intentos = 0;
        ProximoIntentoUtc = DateTime.UtcNow.AddMinutes(1);
    }

    // Exponential backoff from 30 seconds up to 2 hours
    public void Reintentar(string? codigo, TimeSpan? espera = null)
    {
        Intentos++;
        UltimoCodigo = Recortar(codigo);
        ProximoIntentoUtc = DateTime.UtcNow + (espera ?? TimeSpan.FromSeconds(Math.Min(30 * Math.Pow(2, Math.Min(Intentos - 1, 10)), 7200)));
    }

    public void Despertar() => ProximoIntentoUtc = DateTime.UtcNow;

    private static string? Recortar(string? codigo) => codigo is { Length: > 100 } ? codigo[..100] : codigo;
}
```

`SOFIA.Domain/Entities/SunatTenantConfig.cs`

```csharp
using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

// One row per company, TenantId is the EmpresaId
public sealed class SunatTenantConfig : BaseEntity
{
    private SunatTenantConfig() { }

    public bool Habilitado { get; private set; }
    public string ApiKeyCifrada { get; private set; } = string.Empty;
    public string? WebhookSecretCifrado { get; private set; }

    // Comprobantes issued before this instant are never sent
    public DateTime DesdeUtc { get; private set; }

    public static SunatTenantConfig Crear(Guid empresaId, string apiKeyCifrada, string? webhookSecretCifrado, DateTime desdeUtc) => new()
    {
        TenantId = empresaId,
        Habilitado = true,
        ApiKeyCifrada = apiKeyCifrada,
        WebhookSecretCifrado = webhookSecretCifrado,
        DesdeUtc = desdeUtc
    };
}
```

Agrega este método en `SOFIA.Domain/Entities/SunatComprobanteEmitido.cs`, junto a `Anular()` (línea 155):

```csharp
    // Copies what the billing API answered, a locally voided document keeps its Anulado state
    public void RegistrarRespuestaSunat(string? hash, string estado, string? urlXml, string? urlCdr, decimal gravado, decimal exonerado, decimal igv)
    {
        HashFirmaDigital = hash;
        EstadoAceptacion = EstadoAceptacion == EstadoComprobanteSunat.Anulado ? EstadoAceptacion : estado;
        RutaArchivoXml = urlXml;
        RutaArchivoCdr = urlCdr;
        MontoGravadoIgv = gravado;
        MontoExonerado = exonerado;
        MontoTotalIgv = igv;
    }
```

### 6.2 Configuración de EF Core

En `SOFIA.Infrastructure/Persistence/Configurations`. `ApplicationDbContext` las toma solas (`ApplyConfigurationsFromAssembly`) y aplica los filtros de tenant y borrado lógico.

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public class SunatEnvioConfiguration : IEntityTypeConfiguration<SunatEnvio>
{
    public void Configure(EntityTypeBuilder<SunatEnvio> builder)
    {
        _ = builder.ToTable("SUNAT_Envios");
        _ = builder.HasKey(x => x.Id);
        _ = builder.Property(x => x.Id).HasColumnName("Envio_ID");
        _ = builder.Property(x => x.ExternalId).HasMaxLength(64).IsRequired();
        _ = builder.Property(x => x.Ruta).HasMaxLength(100).IsRequired();
        _ = builder.Property(x => x.PayloadJson).IsRequired();
        _ = builder.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20);
        _ = builder.Property(x => x.UltimoCodigo).HasMaxLength(100);
        _ = builder.HasIndex(x => x.ComprobanteId).IsUnique();
    }
}
```

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public class SunatTenantConfigConfiguration : IEntityTypeConfiguration<SunatTenantConfig>
{
    public void Configure(EntityTypeBuilder<SunatTenantConfig> builder)
    {
        _ = builder.ToTable("SUNAT_Configuracion");
        _ = builder.HasKey(x => x.Id);
        _ = builder.Property(x => x.Id).HasColumnName("Configuracion_ID");
        _ = builder.Property(x => x.ApiKeyCifrada).HasMaxLength(1000).IsRequired();
        _ = builder.Property(x => x.WebhookSecretCifrado).HasMaxLength(1000);
        _ = builder.HasIndex(x => x.TenantId).IsUnique();
    }
}
```

### 6.3 Contratos y cliente HTTP tipado

Archivos nuevos en `SOFIA.Infrastructure/Sunat`. La API rechaza con 400 cualquier propiedad desconocida: no agregues campos que no estén en su contrato.

`SunatContracts.cs`

```csharp
namespace SOFIA.Infrastructure.Sunat;

// The API rejects unknown properties, so these records mirror its contract exactly
public sealed record ComprobanteRequest(
    string ExternalId,
    string DocumentType,
    string Series,
    int Number,
    string IssueDate,
    string IssueTime,
    string Currency,
    bool PricesIncludeIgv,
    ClienteRequest? Customer,
    IReadOnlyList<LineaRequest> Lines)
{
    // Printed on the PDF and its code goes to the XML, notes inherit it from the affected document
    public SucursalRequest? Branch { get; init; }
}

public sealed record SucursalRequest(string Name, string? Address, string? EstablishmentCode = null);

public sealed record NotaRequest(
    string ExternalId,
    string Series,
    int Number,
    string IssueDate,
    string IssueTime,
    DocumentoAfectado AffectedDocument,
    string ReasonCode,
    string Reason,
    bool PricesIncludeIgv,
    IReadOnlyList<LineaRequest> Lines);

public sealed record DocumentoAfectado(string DocumentType, string Series, int Number);

public sealed record ClienteRequest(string DocumentType, string DocumentNumber, string Name);

public sealed record LineaRequest(string? Code, string Description, string UnitCode, decimal Quantity, decimal UnitPrice, string TaxType);

public sealed record BajaRequest(string ExternalId, IReadOnlyList<BajaItem> Documents);

public sealed record BajaItem(Guid DocumentId, string Reason);

public sealed record BajaResponse(string ExternalId, IReadOnlyList<LoteBaja> Batches);

public sealed record LoteBaja(Guid Id, string Status);

public sealed record DocumentoResponse(
    Guid Id,
    string ExternalId,
    string Status,
    TotalesResponse Totals,
    string DigestValue,
    SunatRespuesta? Sunat,
    ErrorRespuesta? Error,
    EnlacesRespuesta Links,
    IReadOnlyList<AvisoRespuesta>? Warnings = null);

public sealed record TotalesResponse(decimal TaxableAmount, decimal ExemptAmount, decimal IgvAmount, decimal TotalAmount);

public sealed record SunatRespuesta(string? ResponseCode, string? Description);

public sealed record ErrorRespuesta(string Code, string Message);

// Advice of the API on an accepted request, only the issue operations send it
public sealed record AvisoRespuesta(string Code, string Message);

public sealed record EnlacesRespuesta(string Self, string Xml, string? Cdr, string Pdf);

public sealed record ApiRespuesta<T>(int Status, T? Body, string? Code, TimeSpan? RetryAfter)
    where T : class
{
    public bool Ok => Status is >= 200 and < 300 && Body is not null;
}
```

`SunatBillingClient.cs`

```csharp
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace SOFIA.Infrastructure.Sunat;

// Typed HttpClient, the API key travels per request because it changes with the company
public sealed class SunatBillingClient(HttpClient http)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<ApiRespuesta<DocumentoResponse>> EmitirAsync(string ruta, string payloadJson, string apiKey, CancellationToken ct) =>
        EnviarAsync<DocumentoResponse>(HttpMethod.Post, ruta, payloadJson, apiKey, ct);

    public Task<ApiRespuesta<DocumentoResponse>> ConsultarAsync(Guid documentoId, string apiKey, CancellationToken ct) =>
        EnviarAsync<DocumentoResponse>(HttpMethod.Get, $"api/v1/documents/{documentoId}", null, apiKey, ct);

    public Task<ApiRespuesta<BajaResponse>> AnularAsync(BajaRequest baja, string apiKey, CancellationToken ct) =>
        EnviarAsync<BajaResponse>(HttpMethod.Post, "api/v1/documents/voided", JsonSerializer.Serialize(baja, Json), apiKey, ct);

    // The format is a4, ticket80 or ticket58, null means the PDF could not be downloaded
    public async Task<byte[]?> DescargarPdfAsync(Guid documentoId, string formato, string apiKey, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/documents/{documentoId}/pdf?format={Uri.EscapeDataString(formato)}");
        request.Headers.Add("X-Api-Key", apiKey);
        try
        {
            using var response = await http.SendAsync(request, ct);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsByteArrayAsync(ct) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }
    }

    private async Task<ApiRespuesta<T>> EnviarAsync<T>(HttpMethod method, string ruta, string? json, string apiKey, CancellationToken ct)
        where T : class
    {
        using var request = new HttpRequestMessage(method, ruta);
        request.Headers.Add("X-Api-Key", apiKey);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        try
        {
            using var response = await http.SendAsync(request, ct);
            var status = (int)response.StatusCode;
            if (response.IsSuccessStatusCode)
            {
                return new(status, await response.Content.ReadFromJsonAsync<T>(Json, ct), null, null);
            }

            return new(status, null, await LeerCodigoAsync(response, ct), response.Headers.RetryAfter?.Delta);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            // Status 0 means unknown outcome, repeating is safe thanks to the externalId
            return new(0, null, ex.GetType().Name, null);
        }
    }

    // Errors come as ProblemDetails with a stable "code" extension
    private static async Task<string?> LeerCodigoAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var texto = await response.Content.ReadAsStringAsync(ct);
        if (!texto.StartsWith('{'))
        {
            return null;
        }

        using var problem = JsonDocument.Parse(texto);
        return problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
```

#### Cómo pedir cada formato

`GET api/v1/documents/{documentoId}/pdf?format=...`, con `documentoId` = `SunatEnvio.DocumentoApiId` y la API key de la empresa. La web no puede llevar la API key: expón en SOFIA un endpoint propio, autenticado y filtrado por empresa, que llame a `DescargarPdfAsync` y devuelva el archivo.

| Impresora | Llamada |
|---|---|
| Hoja A4 (por defecto) | `await client.DescargarPdfAsync(documentoId, "a4", apiKey, ct)` |
| Ticketera de 80 mm | `await client.DescargarPdfAsync(documentoId, "ticket80", apiKey, ct)` |
| Ticketera de 58 mm | `await client.DescargarPdfAsync(documentoId, "ticket58", apiKey, ct)` |

Otro valor responde 400 `Document.Pdf.Format.Invalid`. Imprime los tickets al 100 %, sin "ajustar a la página". El PDF se genera al pedirlo y refleja el estado de ese momento: si el comprobante no está `Accepted`, lo dice en grande.

### 6.4 Mapeo

`SunatTexto.cs`: los textos de SOFIA pueden traer saltos de línea (los motivos salen de un `textarea`) y la API los rechaza con 400.

```csharp
using System.Text;

namespace SOFIA.Infrastructure.Sunat;

// The API only takes single line texts, each with its own maximum and sometimes a minimum
public static class SunatTexto
{
    // Breaks, tabs, controls and broken characters become spaces, the fallback replaces a blank value
    public static string Linea(string? valor, int maximo, string porDefecto = "", int minimo = 0)
    {
        var limpio = new StringBuilder();
        foreach (var rune in (valor ?? string.Empty).EnumerateRunes())
        {
            _ = Rune.IsControl(rune) || rune.Value is 0x2028 or 0x2029 or 0xFFFD or 0xFFFE or 0xFFFF
                ? limpio.Append(' ')
                : limpio.Append(rune.ToString());
        }

        var texto = limpio.ToString().Trim();
        if (texto.Length == 0)
        {
            texto = porDefecto;
        }

        if (texto.Length > maximo)
        {
            // Never cut a surrogate pair in half
            texto = texto[..(char.IsHighSurrogate(texto[maximo - 1]) ? maximo - 1 : maximo)].TrimEnd();
        }

        // A blank value without fallback stays blank, so the API refuses it instead of billing a made up one
        return texto.Length == 0 ? texto : texto.PadRight(minimo, '.');
    }
}
```

`SunatPayloadBuilder.cs`

```csharp
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.Infrastructure.Persistence;

namespace SOFIA.Infrastructure.Sunat;

// Turns a stored comprobante into the request of the billing API
public sealed class SunatPayloadBuilder(ApplicationDbContext db)
{
    public async Task<SunatEnvio> CrearEnvioAsync(SunatComprobanteEmitido comprobante, Guid empresaId, CancellationToken ct)
    {
        var serie = await DeEmpresa<SunatSerieFiscal>(empresaId).SingleAsync(s => s.Id == comprobante.SerieId, ct);
        return serie.TipoComprobante == TipoComprobante.NotaCredito
            ? await CrearNotaAsync(comprobante, serie, empresaId, ct)
            : await CrearVentaAsync(comprobante, serie, empresaId, ct);
    }

    private async Task<SunatEnvio> CrearVentaAsync(SunatComprobanteEmitido comprobante, SunatSerieFiscal serie, Guid empresaId, CancellationToken ct)
    {
        var venta = await DeEmpresa<Venta>(empresaId)
            .Include(v => v.Detalles).ThenInclude(d => d.Lote!).ThenInclude(l => l.Producto)
            .Include(v => v.Detalles).ThenInclude(d => d.PresentacionVenta)
            .Include(v => v.Servicios)
            .AsSplitQuery()
            .SingleAsync(v => v.Id == comprobante.TransaccionId, ct);

        var lineas = venta.Detalles.OrderBy(d => d.Id).Select(Linea).ToList();
        var ids = venta.Servicios.Select(s => s.ServicioId).ToList();
        var nombres = await DeEmpresa<ServicioCatalogo>(empresaId).Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Nombre, ct);
        lineas.AddRange(venta.Servicios.OrderBy(s => s.Id)
            .Select(s => new LineaRequest(null, SunatTexto.Linea(nombres.GetValueOrDefault(s.ServicioId), 500, "SERVICIO"), "ZZ", 1m, s.Precio, "taxed")));

        Cuadrar(lineas, comprobante.MontoTotalVenta);

        // The sale id is the externalId, so this sale can never be billed twice
        var externalId = venta.Id.ToString();
        var (fecha, hora) = FechaLima(comprobante.FechaEmision);
        var request = new ComprobanteRequest(
            externalId, TipoSunat(serie.TipoComprobante), serie.PrefijoSerie, comprobante.NumeroCorrelativo,
            fecha, hora, "PEN", true, Cliente(comprobante, serie.TipoComprobante), lineas)
        {
            Branch = await SucursalAsync(venta.SucursalId, empresaId, ct)
        };

        return SunatEnvio.Crear(empresaId, comprobante.Id, externalId, "api/v1/documents/invoices", JsonSerializer.Serialize(request, SunatBillingClient.Json));
    }

    private async Task<SunatEnvio> CrearNotaAsync(SunatComprobanteEmitido nota, SunatSerieFiscal serie, Guid empresaId, CancellationToken ct)
    {
        var devolucion = await DeEmpresa<DevolucionCabecera>(empresaId).SingleAsync(d => d.ComprobanteNcId == nota.Id, ct);
        var origen = await DeEmpresa<SunatComprobanteEmitido>(empresaId).SingleAsync(c => c.Id == devolucion.ComprobanteOrigenId, ct);
        var serieOrigen = await DeEmpresa<SunatSerieFiscal>(empresaId).SingleAsync(s => s.Id == origen.SerieId, ct);

        var devueltos = await DeEmpresa<DevolucionDetalle>(empresaId).Where(d => d.DevolucionId == devolucion.Id).OrderBy(d => d.Id).ToListAsync(ct);
        var ids = devueltos.Select(d => d.DetalleVentaId).ToList();
        var vendidos = await DeEmpresa<DetalleVenta>(empresaId)
            .Include(d => d.Lote!).ThenInclude(l => l.Producto)
            .Where(d => ids.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, ct);

        // Same unit price and quantity SOFIA used to compute the credited amount
        var lineas = new List<LineaRequest>();
        foreach (var devuelto in devueltos)
        {
            var vendido = vendidos[devuelto.DetalleVentaId];
            var producto = vendido.Lote!.Producto!;
            lineas.Add(new(Codigo(producto), Descripcion(producto.NombreComercial), "NIU", devuelto.CantidadDevuelta, vendido.PrecioFijadoUnidad, "taxed"));
        }

        Cuadrar(lineas, nota.MontoTotalVenta);

        // The sale id already belongs to the boleta, each return has its own externalId
        var externalId = devolucion.Id.ToString();
        var (fecha, hora) = FechaLima(nota.FechaEmision);
        var request = new NotaRequest(
            externalId, serie.PrefijoSerie, nota.NumeroCorrelativo, fecha, hora,
            new DocumentoAfectado(TipoSunat(serieOrigen.TipoComprobante), serieOrigen.PrefijoSerie, origen.NumeroCorrelativo),
            devolucion.MotivoSunatCatalogo, SunatTexto.Linea(devolucion.SustentoDescriptivo, 255, "DEVOLUCION"), true, lineas);

        return SunatEnvio.Crear(empresaId, nota.Id, externalId, "api/v1/documents/credit-notes", JsonSerializer.Serialize(request, SunatBillingClient.Json));
    }

    private async Task<SucursalRequest> SucursalAsync(Guid sucursalId, Guid empresaId, CancellationToken ct)
    {
        var sucursal = await DeEmpresa<Sucursal>(empresaId).SingleAsync(s => s.Id == sucursalId, ct);
        var direccion = SunatTexto.Linea(sucursal.Direccion_Fisica, 200);
        // Replace null with the stored code once Sucursal has it
        var codigo = (string?)null;
        // 0000 accepts nothing but the exact fiscal line, without a code the address is accepted with a warning
        var omitir = codigo == "0000" || direccion.Length == 0;
        return new(SunatTexto.Linea(sucursal.Nombre, 100, "PRINCIPAL"), omitir ? null : direccion, codigo);
    }

    // Background work has no tenant, so the filter is replaced by an explicit company condition
    private IQueryable<T> DeEmpresa<T>(Guid empresaId)
        where T : Domain.Common.BaseEntity =>
        db.Set<T>().IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking().Where(e => e.TenantId == empresaId);

    private static LineaRequest Linea(DetalleVenta detalle)
    {
        var producto = detalle.Lote!.Producto!;

        // Presentations are billed as sold, the stored base unit price only keeps 2 decimals
        return detalle is { PresentacionVenta: { } presentacion, CantidadEnPresentacion: { } cantidad }
            ? new(Codigo(producto), Descripcion($"{producto.NombreComercial} - {presentacion.Descripcion}"), "NIU", cantidad, presentacion.PrecioVenta, "taxed")
            : new(Codigo(producto), Descripcion(producto.NombreComercial), "NIU", detalle.CantidadVendida, detalle.PrecioFijadoUnidad, "taxed");
    }

    private static string Codigo(Medicamento producto) => SunatTexto.Linea(producto.CodigoNacional, 30);

    private static string Descripcion(string texto) => SunatTexto.Linea(texto, 500, "PRODUCTO");

    // A fiscal document must never differ from what was charged
    private static void Cuadrar(IReadOnlyList<LineaRequest> lineas, decimal esperado)
    {
        var total = lineas.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero));
        if (total != esperado)
        {
            throw new InvalidOperationException($"Sunat.TotalNoCuadra: lineas {total}, comprobante {esperado}");
        }
    }

    private static ClienteRequest? Cliente(SunatComprobanteEmitido c, TipoComprobante tipo)
    {
        var numero = c.NumeroIdentidadCliente;
        var anonimo = numero == VentaComprobanteGenerator.NumeroClienteEventual
            || numero.Length > 15
            || !numero.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-');

        // An anonymous boleta omits the customer, the API fills "CLIENTES VARIOS"
        return anonimo && tipo == TipoComprobante.Boleta
            ? null
            : new ClienteRequest(c.TipoDocIdentidadCliente, numero, SunatTexto.Linea(c.RazonSocialCliente, 200, minimo: 3));
    }

    private static string TipoSunat(TipoComprobante tipo) => tipo switch
    {
        TipoComprobante.Factura => "01",
        TipoComprobante.Boleta => "03",
        _ => throw new InvalidOperationException($"Sunat.TipoNoSoportado: {tipo}")
    };

    // SOFIA stores UTC, SUNAT expects the date and time of Lima
    private static (string Fecha, string Hora) FechaLima(DateTime utc)
    {
        var lima = utc.AddHours(-5);
        return (lima.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), lima.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
    }
}
```

### 6.5 Procesamiento, worker y registro

`SunatEnvioProcessor.cs`

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using SOFIA.Infrastructure.Persistence;

namespace SOFIA.Infrastructure.Sunat;

// Queue of one company: enqueue new comprobantes, send, poll and void
public sealed class SunatEnvioProcessor(
    ApplicationDbContext db,
    SunatPayloadBuilder builder,
    SunatBillingClient client,
    ILogger<SunatEnvioProcessor> logger)
{
    private const string BajaSolicitada = "Sunat.Baja.Solicitada";

    public async Task ProcesarAsync(SunatTenantConfig config, string apiKey, CancellationToken ct)
    {
        var empresaId = config.TenantId!.Value;
        await EncolarAsync(empresaId, config.DesdeUtc, ct);
        await EncolarBajasAsync(empresaId, ct);

        var ahora = DateTime.UtcNow;
        var pendientes = await Envios(empresaId)
            .Where(e => e.ProximoIntentoUtc <= ahora
                && (e.Estado == EstadoEnvioSunat.Pendiente || e.Estado == EstadoEnvioSunat.EnProceso || e.Estado == EstadoEnvioSunat.BajaEnCurso))
            .OrderBy(e => e.ProximoIntentoUtc)
            .Take(20)
            .ToListAsync(ct);

        foreach (var envio in pendientes)
        {
            var comprobante = await Comprobantes(empresaId).SingleAsync(c => c.Id == envio.ComprobanteId, ct);
            if (envio.Estado == EstadoEnvioSunat.BajaEnCurso)
            {
                await DarDeBajaAsync(envio, comprobante, apiKey, ct);
            }
            else
            {
                var respuesta = envio.DocumentoApiId is { } id
                    ? await client.ConsultarAsync(id, apiKey, ct)
                    : await client.EmitirAsync(envio.Ruta, envio.PayloadJson, apiKey, ct);
                Aplicar(envio, comprobante, respuesta);
            }

            _ = await db.SaveChangesAsync(ct);
        }
    }

    // The comprobante table is the outbox: it already covers sales and returns
    private async Task EncolarAsync(Guid empresaId, DateTime desdeUtc, CancellationToken ct)
    {
        var envios = Envios(empresaId);
        var nuevos = await Comprobantes(empresaId)
            .Where(c => c.FechaEmision >= desdeUtc && c.EstadoAceptacion != EstadoComprobanteSunat.Aceptado
                && c.EstadoAceptacion != EstadoComprobanteSunat.Rechazado && !envios.Any(e => e.ComprobanteId == c.Id))
            .OrderBy(c => c.FechaEmision)
            .Take(20)
            .ToListAsync(ct);

        foreach (var comprobante in nuevos)
        {
            try
            {
                _ = db.Set<SunatEnvio>().Add(await builder.CrearEnvioAsync(comprobante, empresaId, ct));
            }
            catch (InvalidOperationException ex)
            {
                // Stored as failed so it is visible and not rebuilt on every cycle
                var fallido = SunatEnvio.Crear(empresaId, comprobante.Id, comprobante.Id.ToString(), "-", "{}");
                fallido.Registrar(EstadoEnvioSunat.Fallido, null, ex.Message);
                _ = db.Set<SunatEnvio>().Add(fallido);
                logger.LogError(ex, "Comprobante {ComprobanteId} cannot be mapped", comprobante.Id);
            }
        }

        _ = await db.SaveChangesAsync(ct);
    }

    // AnularVenta only marks the comprobante, the accepted ones must also be voided in SUNAT
    private async Task EncolarBajasAsync(Guid empresaId, CancellationToken ct)
    {
        var anulados = Comprobantes(empresaId).Where(c => c.EstadoAceptacion == EstadoComprobanteSunat.Anulado);
        var aceptados = await Envios(empresaId)
            .Where(e => e.Estado == EstadoEnvioSunat.Aceptado && anulados.Any(c => c.Id == e.ComprobanteId))
            .ToListAsync(ct);

        foreach (var envio in aceptados)
        {
            envio.Registrar(EstadoEnvioSunat.BajaEnCurso, null, null);
            envio.Despertar();
        }

        _ = await db.SaveChangesAsync(ct);
    }

    private async Task DarDeBajaAsync(SunatEnvio envio, SunatComprobanteEmitido comprobante, string apiKey, CancellationToken ct)
    {
        var actual = await client.ConsultarAsync(envio.DocumentoApiId!.Value, apiKey, ct);
        if (actual.Body?.Status is "Voided")
        {
            envio.Registrar(EstadoEnvioSunat.DadoDeBaja, null, null);
            return;
        }

        if (actual.Body?.Status is not "Accepted")
        {
            // Voiding in progress or the query failed, ask again later
            envio.Reintentar(envio.UltimoCodigo == BajaSolicitada ? BajaSolicitada : actual.Code ?? actual.Body?.Status);
            return;
        }

        // Accepted again after a request means SUNAT rejected the void, asking again would loop
        if (envio.UltimoCodigo == BajaSolicitada)
        {
            envio.Registrar(EstadoEnvioSunat.Fallido, null, "Sunat.Baja.Rechazada");
            return;
        }

        var motivo = await db.Set<Venta>().IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(v => v.Id == comprobante.TransaccionId && v.TenantId == envio.TenantId)
            .Select(v => v.MotivoAnulacion)
            .SingleAsync(ct);
        var baja = new BajaRequest(
            $"baja-{comprobante.TransaccionId}",
            [new BajaItem(envio.DocumentoApiId.Value, SunatTexto.Linea(motivo, 100, "ANULACION DE LA OPERACION", 3))]);

        var respuesta = await client.AnularAsync(baja, apiKey, ct);
        if (respuesta.Ok)
        {
            if (respuesta.Body!.Batches.Any(b => b.Status is "Rejected" or "NeedsReview"))
            {
                envio.Registrar(EstadoEnvioSunat.Fallido, null, "Sunat.Baja.Rechazada");
            }
            else
            {
                envio.Reintentar(BajaSolicitada, TimeSpan.FromSeconds(30));
            }
        }
        else if (EsTransitorio(respuesta.Status, respuesta.Code))
        {
            envio.Reintentar(respuesta.Code, respuesta.RetryAfter);
        }
        else
        {
            // Void.Document.DeadlineExceeded ends here: a credit note with reason 01 is needed
            envio.Registrar(EstadoEnvioSunat.Fallido, null, respuesta.Code);
        }
    }

    private void Aplicar(SunatEnvio envio, SunatComprobanteEmitido comprobante, ApiRespuesta<DocumentoResponse> respuesta)
    {
        if (!respuesta.Ok)
        {
            if (EsTransitorio(respuesta.Status, respuesta.Code))
            {
                envio.Reintentar(respuesta.Code, respuesta.RetryAfter);
            }
            else
            {
                envio.Registrar(EstadoEnvioSunat.Fallido, null, respuesta.Code ?? $"HTTP {respuesta.Status}");
                logger.LogError("Comprobante {ComprobanteId} failed with {Status} {Code}", comprobante.Id, respuesta.Status, respuesta.Code);
            }

            return;
        }

        // 201, 202 and 200 share the body: only "status" tells what happened
        var doc = respuesta.Body!;
        var (estado, estadoSofia) = doc.Status switch
        {
            "Accepted" => (EstadoEnvioSunat.Aceptado, EstadoComprobanteSunat.Aceptado),
            "Rejected" => (EstadoEnvioSunat.Rechazado, EstadoComprobanteSunat.Rechazado),
            "Voided" => (EstadoEnvioSunat.DadoDeBaja, EstadoComprobanteSunat.Anulado),
            // The API requeues credential errors by itself once the SOL password is fixed, so keep polling
            "Error" when doc.Error?.Code == "Sunat.Credentials.Invalid" => (EstadoEnvioSunat.EnProceso, EstadoComprobanteSunat.NoEnviado),
            "Error" or "NeedsReview" => (EstadoEnvioSunat.Fallido, EstadoComprobanteSunat.NoEnviado),
            _ => (EstadoEnvioSunat.EnProceso, EstadoComprobanteSunat.NoEnviado)
        };

        foreach (var aviso in doc.Warnings ?? [])
        {
            logger.LogWarning("Comprobante {ComprobanteId} answered with {Code}", comprobante.Id, aviso.Code);
        }

        envio.Registrar(estado, doc.Id, doc.Error?.Code ?? doc.Sunat?.ResponseCode);
        comprobante.RegistrarRespuestaSunat(
            doc.DigestValue, estadoSofia, doc.Links.Xml, doc.Links.Cdr,
            doc.Totals.TaxableAmount, doc.Totals.ExemptAmount, doc.Totals.IgvAmount);
    }

    // Everything that can succeed later without changing the request
    private static bool EsTransitorio(int status, string? code) =>
        status is 0 or 401 or 403 or 429 or >= 500
        || code is "Concurrency.Conflict" or "Document.Affected.NotAccepted" or "Document.Affected.NotFound" or "Tenant.Certificate.Unusable";

    // Tracked on purpose, the processor updates these rows
    private IQueryable<SunatEnvio> Envios(Guid empresaId) =>
        db.Set<SunatEnvio>().IgnoreQueryFilters([QueryFilters.Tenant]).Where(e => e.TenantId == empresaId);

    private IQueryable<SunatComprobanteEmitido> Comprobantes(Guid empresaId) =>
        db.Set<SunatComprobanteEmitido>().IgnoreQueryFilters([QueryFilters.Tenant]).Where(c => c.TenantId == empresaId);
}
```

`ISecretosSunat.cs`

```csharp
namespace SOFIA.Infrastructure.Sunat;

// Implement it with ASP.NET Data Protection or Key Vault, SOFIA has no encryption service today
public interface ISecretosSunat
{
    string Descifrar(string cifrado);
}
```

`SunatEnvioWorker.cs`

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;
using SOFIA.Infrastructure.Persistence;

namespace SOFIA.Infrastructure.Sunat;

public sealed class SunatEnvioWorker(IServiceScopeFactory scopes, ILogger<SunatEnvioWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcesarEmpresasAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "SUNAT delivery cycle failed");
            }
        }
    }

    private async Task ProcesarEmpresasAsync(CancellationToken ct)
    {
        List<SunatTenantConfig> configs;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            configs = await db.Set<SunatTenantConfig>().IgnoreQueryFilters([QueryFilters.Tenant])
                .AsNoTracking().Where(c => c.Habilitado).ToListAsync(ct);
        }

        foreach (var config in configs)
        {
            // One scope per company, and one failing company never stops the others
            using var scope = scopes.CreateScope();
            try
            {
                var apiKey = scope.ServiceProvider.GetRequiredService<ISecretosSunat>().Descifrar(config.ApiKeyCifrada);
                await scope.ServiceProvider.GetRequiredService<SunatEnvioProcessor>().ProcesarAsync(config, apiKey, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "SUNAT delivery failed for company {EmpresaId}", config.TenantId);
            }
        }
    }
}
```

`SunatServiceCollectionExtensions.cs` (registra además tu implementación de `ISecretosSunat`):

```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SOFIA.Infrastructure.Sunat;

public static class SunatServiceCollectionExtensions
{
    // ISecretosSunat must also be registered by the host
    public static IServiceCollection AddSunatBilling(this IServiceCollection services, IConfiguration configuration)
    {
        var baseUrl = configuration["SunatBilling:BaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            // Without a URL the integration stays off
            return services;
        }

        // The API answers inline after calling SUNAT (30 s by default), so the timeout is longer
        _ = services.AddHttpClient<SunatBillingClient>(http =>
        {
            http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
            http.Timeout = TimeSpan.FromSeconds(90);
        });
        _ = services.AddScoped<SunatPayloadBuilder>();
        _ = services.AddScoped<SunatEnvioProcessor>();
        _ = services.AddHostedService<SunatEnvioWorker>();
        return services;
    }
}
```

El worker supone **una sola instancia** de SOFIA. Con varias, el `externalId` impide emitir dos veces, pero dos instancias chocarían al insertar en `SUNAT_Envios`; agrega entonces una reserva por fila.

### 6.6 Webhook

El webhook es opcional: el worker ya consulta lo que está en curso. Solo adelanta la consulta.

`SOFIA.Infrastructure/Sunat/SunatWebhookSignature.cs`

```csharp
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SOFIA.Infrastructure.Sunat;

// Header: t=<unix seconds>,v1=<hex HMAC-SHA256(secret, t + "." + body)>
public static class SunatWebhookSignature
{
    public static bool EsValida(string? header, string secret, byte[] body, DateTimeOffset ahora)
    {
        var partes = header?.Split(',') ?? [];
        if (partes.Length != 2 || !partes[0].StartsWith("t=", StringComparison.Ordinal) || !partes[1].StartsWith("v1=", StringComparison.Ordinal)
            || !long.TryParse(partes[0].AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp)
            || Math.Abs(ahora.ToUnixTimeSeconds() - timestamp) > 300)
        {
            return false;
        }

        // The whole secret string, "whsec_" included, is the HMAC key
        byte[] datos = [.. Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{timestamp}.")), .. body];
        var esperado = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), datos));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(esperado), Encoding.ASCII.GetBytes(partes[1][3..]));
    }
}
```

`SOFIA.API/Controllers/SunatWebhookController.cs`

```csharp
using System.Text.Json;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;
using SOFIA.Infrastructure.Persistence;
using SOFIA.Infrastructure.Sunat;

namespace SOFIA.API.Controllers;

// Each company registers its own URL, the signature proves the origin
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/webhooks/sunat")]
public class SunatWebhookController(ApplicationDbContext db, ISecretosSunat secretos) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("{empresaId:guid}")]
    [RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> Recibir(Guid empresaId, CancellationToken ct)
    {
        using var memoria = new MemoryStream();
        await Request.Body.CopyToAsync(memoria, ct);
        var body = memoria.ToArray();

        var config = await db.Set<SunatTenantConfig>().IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking().SingleOrDefaultAsync(c => c.TenantId == empresaId && c.Habilitado, ct);
        var firma = Request.Headers["X-Webhook-Signature"].ToString();
        if (config?.WebhookSecretCifrado is null
            || !SunatWebhookSignature.EsValida(firma, secretos.Descifrar(config.WebhookSecretCifrado), body, DateTimeOffset.UtcNow))
        {
            return Unauthorized();
        }

        // The event is only a wake-up call, the worker reads the real state from the API (duplicates are harmless)
        using var evento = JsonDocument.Parse(body);
        if (evento.RootElement.GetProperty("data").TryGetProperty("externalId", out var externalId))
        {
            var id = externalId.GetString();
            var envio = await db.Set<SunatEnvio>().IgnoreQueryFilters([QueryFilters.Tenant])
                .SingleOrDefaultAsync(e => e.TenantId == empresaId && e.ExternalId == id, ct);
            if (envio is not null)
            {
                envio.Despertar();
                _ = await db.SaveChangesAsync(ct);
            }
        }

        return Ok();
    }
}
```

Detalles:

- Verifica sobre los **bytes crudos** del cuerpo, antes de deserializar, con comparación en tiempo constante y una tolerancia de 5 minutos.
- La clave HMAC es el secreto completo, incluido el prefijo `whsec_`.
- La entrega es al menos una vez y sin orden. Como el controller no confía en el estado del evento, los duplicados no hacen daño; si algún día lo usas como dato, deduplica por `eventId`.
- La URL debe ser `https`, puerto 443, con un nombre público. Revisa `AllowedHosts` en SOFIA. En desarrollo, la API necesita `ASPNETCORE_ENVIRONMENT=Development` y `Webhooks__AllowInsecureTargets=true` para entregar a `localhost`.
- El endpoint es anónimo: aplícale un límite de peticiones de SOFIA.

## 7. Mapeo campo a campo

### 7.1 Boleta o factura: `POST /api/v1/documents/invoices`

| API | SOFIA | Nota |
|---|---|---|
| `externalId` | `Venta.Id` | Una venta, un comprobante |
| `documentType` | `SunatSerieFiscal.TipoComprobante` | `Factura` = `01`, `Boleta` = `03`; `Ticket` y `Proforma` no se envían |
| `series` | `SunatSerieFiscal.PrefijoSerie` | |
| `number` | `SunatComprobanteEmitido.NumeroCorrelativo` | |
| `issueDate`, `issueTime` | `SunatComprobanteEmitido.FechaEmision` | De UTC a hora de Lima |
| `currency` | fijo `PEN` | |
| `branch.name`, `branch.address` | `Sucursal.Nombre`, `Sucursal.Direccion_Fisica` | La de `Venta.SucursalId`. Opcional, solo para imprimir. Omite la dirección solo si el código es `0000`; sin código se envía, se emite en `0000` y llega un aviso en `warnings` |
| `branch.establishmentCode` | Campo nuevo en `Sucursal` | 4 dígitos; va en el XML y el PDF. Sin él se usa el del tenant. `0000` solo con la dirección fiscal exacta o sin dirección. Una nota de un anexo con otra dirección exige el código (`Document.Branch.EstablishmentCode.Required`). Una vez enviado el comprobante, reintenta con el mismo cuerpo guardado |
| `pricesIncludeIgv` | fijo `true` | El total coincide con lo cobrado |
| `customer.documentType` | `TipoDocIdentidadCliente` | Catálogo 06 |
| `customer.documentNumber` | `NumeroIdentidadCliente` | `00000000` en boleta: se omite `customer` |
| `customer.name` | `RazonSocialCliente` | |
| `lines[].code` | `Medicamento.CodigoNacional` | Recortado a 30 |
| `lines[].description` | `Medicamento.NombreComercial` (más `PresentacionVenta.Descripcion`) | Vía `DetalleVenta.Lote.Producto` |
| `lines[].quantity` | `CantidadEnPresentacion` o `CantidadVendida` | |
| `lines[].unitPrice` | `PresentacionVenta.PrecioVenta` o `PrecioFijadoUnidad` | Con IGV |
| `lines[].unitCode` | `NIU`; `ZZ` para servicios | |
| `lines[].taxType` | fijo `taxed` | Ver sección 3.2 |
| línea de servicio | `VentaServicio.Precio` y `ServicioCatalogo.Nombre` | Cantidad 1 |

Los textos son de una sola línea: `SunatTexto.Linea` (sección 6.4) cambia saltos de línea, tabuladores y controles por espacios y aplica los límites. `customer.name` necesita al menos 3 caracteres: un nombre más corto se completa con puntos y uno vacío se deja así para que la API lo rechace. La guía no envía `customer.address`; si lo agregas, usa `SunatTexto.Linea(direccion, 200)`.

Los pagos y la cobertura del seguro no cambian el comprobante: se factura el total de la venta.

### 7.2 Nota de crédito: `POST /api/v1/documents/credit-notes`

| API | SOFIA |
|---|---|
| `externalId` | `DevolucionCabecera.Id` (el id de la venta ya pertenece a la boleta; el `externalId` es único por tenant entre todos los comprobantes) |
| `series`, `number` | serie de nota de crédito y correlativo del comprobante nuevo |
| `affectedDocument` | tipo, serie y número del comprobante `ComprobanteOrigenId` |
| `reasonCode` | `MotivoSunatCatalogo` |
| `reason` | `SustentoDescriptivo` |
| `lines[]` | `DevolucionDetalle.CantidadDevuelta` con el `PrecioFijadoUnidad` de su `DetalleVenta` |

Cliente y moneda los hereda la API del comprobante afectado.

### 7.3 Respuesta hacia SOFIA

| API | SOFIA |
|---|---|
| `id` | `SunatEnvio.DocumentoApiId` |
| `status` | `Accepted` = `Aceptado`, `Rejected` = `Rechazado`, `Voided` = `Anulado`, el resto sigue `NoEnviado` |
| `digestValue` | `HashFirmaDigital` |
| `links.xml`, `links.cdr` | `RutaArchivoXml`, `RutaArchivoCdr` (rutas relativas a la API; se descargan con la API key) |
| `totals.taxableAmount`, `exemptAmount`, `igvAmount` | `MontoGravadoIgv`, `MontoExonerado`, `MontoTotalIgv` |

La API redondea el IGV línea por línea y SOFIA sobre el total, así que base e IGV pueden diferir en céntimos: manda lo declarado, y por eso se sobrescriben. `UrlPublicaVerificacion` queda vacía porque la API no publica enlaces anónimos.

## 8. Respuestas y reintentos

| Respuesta | Qué significa | Qué hace SOFIA |
|---|---|---|
| 201 | Creado con respuesta definitiva, que **puede ser** `Rejected`, `Error` o `NeedsReview` | Lee `status` |
| 202 | Creado, sigue `Pending` o `Sending` | Consulta después por `id` o espera el webhook |
| 200 | Repetición idempotente | Toma el estado actual |
| 400, 422 de datos | No se creó nada ni se consumió número | `Fallido`; hay que corregir |
| 422 `Document.Affected.NotFound`, 409 `Document.Affected.NotAccepted` | La boleta de la nota aún no está aceptada, o ya está anulada o en anulación | Reintenta; si la boleta quedó anulada, marca `Fallido` porque la nota nunca se enviará |
| 422 `Tenant.Certificate.Unusable` | Certificado vencido, ausente o que no puede firmar; `GET /api/v1/tenants/me/certificate` permite avisar antes del vencimiento | Reintenta; avisa al operador |
| 409 `Document.ExternalId.Conflict` | Mismo `externalId`, contenido distinto | `Fallido`; revisa (no debería pasar con payload fijo) |
| 409 `Document.Number.Duplicated` | Serie y número ya usados | `Fallido`; revisa la numeración |
| 422 `Document.Series.Exhausted` | La serie llegó al número 99999999 | `Fallido`; usa otra serie |
| 409 `Concurrency.Conflict` | Choque puntual | Reintenta |
| 401, 403 | API key mala o tenant inactivo | Reintenta; avisa al operador |
| 429 | Límite de peticiones | Respeta `Retry-After` |
| 5xx, timeout, red | Resultado desconocido | Reintenta la **misma** petición; no hay riesgo de duplicar |

Reglas:

- El payload se guarda una vez y se reenvía igual. No lo reconstruyas en cada intento: un cambio de nombre de producto o de paciente provocaría `ExternalId.Conflict`.
- Espera exponencial de 30 segundos hasta 2 horas. Los reintentos hacia SUNAT los hace la API; los de SOFIA solo cubren la comunicación SOFIA-API.
- El timeout del `HttpClient` es de 90 segundos porque la emisión llama a SUNAT en línea.
- No hace falta Polly. Si lo agregas, no multipliques reintentos sobre los del worker.
- **`Rejected`**: el número queda consumido. Repetir la misma petición devuelve el rechazado. Para corregir hay que enviar el mismo `externalId` con la petición corregida y **otro número**, lo que en SOFIA implica un nuevo correlativo.
- **`Error` por credenciales**: al actualizar la clave SOL, la API reencola sola el comprobante.
- **`Error` por contenido**: corrige y reenvía; la API conserva el número. Para reintentar a mano, pon el envío en `Pendiente`, borra `DocumentoApiId` y, si hace falta, actualiza `PayloadJson`.
- **`NeedsReview`**: no reenvíes con otro número; verifica en SUNAT.
- Alerta si una nota de crédito reintenta por `Document.Affected.NotFound` durante mucho tiempo: su boleta no está en la API (por ejemplo, es anterior a `DesdeUtc`).

## 9. Anulación y devoluciones

| Caso en SOFIA | En SUNAT |
|---|---|
| Anular la venta (`AnularVentaCommand`), dentro del plazo | `POST /api/v1/documents/voided`: la API elige comunicación de baja (factura) o resumen diario (boleta) |
| Anular fuera del plazo (`Void.Document.DeadlineExceeded`) | Nota de crédito con motivo `01`. Requiere desarrollo (sección 3.2) |
| Devolución total o parcial (`ProcesarDevolucionCommand`) | Nota de crédito, motivo `06` o `07`. Nunca baja |
| Error en un comprobante ya entregado | Normalmente nota de crédito, no baja |
| Venta pendiente anulada | Nada: no tiene comprobante |

Plazo de anulación: 7 días calendario, contados desde la aceptación hasta fin de 2026 y desde la emisión a partir del 2027-01-01.

Flujo de la baja:

1. `AnularVenta` marca el comprobante `Anulado`, como hoy.
2. Si aún no se había enviado, el worker lo envía primero (así no quedan números sin declarar) y, ya aceptado, pide la baja. Confirma este criterio con tu contador.
3. La baja usa `externalId = "baja-{ventaId}"`; responde 202 y se resuelve con un ticket. El envío pasa a `DadoDeBaja` cuando el comprobante figura `Voided`.
4. Si SUNAT rechaza la baja, el comprobante vuelve a `Accepted` en la API mientras SOFIA lo tiene anulado. El worker no la repite: deja el envío en `Fallido` con `Sunat.Baja.Rechazada` y **requiere atención**. Trata igual cualquier envío `Fallido` cuyo comprobante esté `Anulado`. Para volver a pedirla, pon el envío en `BajaEnCurso` y borra `UltimoCodigo`.

La API no permite anular un comprobante con notas vigentes; SOFIA ya impide anular ventas con devoluciones.

Impacto en caja y stock: no cambia. La integración solo declara a SUNAT lo que SOFIA ya registró; un rechazo no revierte la venta.

## 10. Antes de activarlo

- Registra una empresa de prueba contra Beta y prueba: boleta anónima, boleta con DNI, venta con presentación de precio no divisible, venta con servicio, devolución parcial, anulación y API caída.
- Agrega pruebas de `SunatPayloadBuilder` y `SunatEnvioProcessor`, y de la firma del webhook.
- No actives producción mientras no exista la afectación IGV por producto y la API no esté homologada (ver el [README](../README.md#pendientes-antes-de-producción)).

## 11. Cómo se comprobó el código

En un proyecto desechable fuera de los repositorios, con una copia de `SOFIA.Domain`, `SOFIA.Application`, `SOFIA.Infrastructure` y `SOFIA.SharedKernel`:

- Los archivos de la sección 6 compilan con .NET 10.
- `SunatTexto.Linea` limpia saltos, tabuladores y controles y respeta mínimos y máximos sin partir un emoji.
- El modelo de EF Core se construye con las dos entidades nuevas.
- `SunatWebhookSignature` acepta una firma generada con el mismo algoritmo de la API y rechaza un secreto distinto.
- JSON de muestra generado con los records de la sección 6.3 (boleta anónima, boleta con DNI, nota de crédito y baja) pasa la deserialización estricta y los validadores de la API.

**No** se ejecutaron las consultas contra SQL Server, ni el worker, ni llamadas reales a la API.

# sunat-billing-api

API REST multi-tenant de facturación electrónica SUNAT (SEE - Del Contribuyente), en ambiente **Beta**. Recibe los datos comerciales de una venta, genera el XML UBL 2.1, lo firma, lo envía a SUNAT, guarda el CDR y expone consultas, descargas (XML, CDR, PDF con QR en A4 o ticket térmico) y webhooks.

Es un proyecto independiente de SOFIA. Si quieres consumirlo desde SOFIA, lee [docs/03-guia-integracion-sofia.md](docs/03-guia-integracion-sofia.md).

> No está listo para producción. Revisa [Límites del alcance](#límites-del-alcance) y [Pendientes antes de producción](#pendientes-antes-de-producción).

## Contenido

- [Arquitectura](#arquitectura)
- [Requisitos](#requisitos)
- [Variables de entorno](#variables-de-entorno)
- [Levantar con Docker Compose](#levantar-con-docker-compose)
- [Levantar en local](#levantar-en-local)
- [Primer uso](#primer-uso)
- [Migraciones](#migraciones)
- [Pruebas](#pruebas)
- [Integración continua](#integración-continua)
- [Despliegue en Azure](#despliegue-en-azure)
- [Límites del alcance](#límites-del-alcance)
- [Pendientes antes de producción](#pendientes-antes-de-producción)

## Arquitectura

```mermaid
flowchart LR
    C[Cliente: ERP o POS] -->|X-Api-Key o JWT| W[WebApi]
    W --> A[Application: MediatR]
    A --> D[Domain: impuestos y estados]
    A --> I[Infrastructure]
    I -->|EF Core escribe, Dapper lee| DB[(SQL Server)]
    I -->|SOAP sendBill, sendSummary, getStatus| S[SUNAT Beta]
    Q[SubmissionWorker] -->|reintentos y tickets| A
    H[WebhookDispatcher] -->|HTTPS firmado con HMAC| C
    M[DbUp] -->|scripts SQL| DB
```

| Proyecto | Contiene |
|---|---|
| `src/SunatBilling.Domain` | Entidades, máquina de estados, `Result`/`Error`, cálculo de impuestos |
| `src/SunatBilling.Application` | Commands, queries, validadores, puertos y procesamiento de envíos |
| `src/SunatBilling.Infrastructure` | Persistencia, UBL, firma, SOAP, CDR, PDF, cifrado, workers y webhooks |
| `src/SunatBilling.WebApi` | Controllers, autenticación, rate limiting, errores y health |
| `src/SunatBilling.DbUp` | Migraciones SQL idempotentes |
| `tests/` | Pruebas unitarias, de integración y de arquitectura |

Comportamientos que conviene conocer antes de integrar:

- **Idempotencia**: `externalId` es único por tenant. Repetir la misma petición devuelve el comprobante existente (200) y nunca emite dos veces.
- **Un 201 no significa aceptado**: lee siempre `status` (`Pending`, `Sending`, `Accepted`, `Rejected`, `Error`, `NeedsReview`, `Voiding`, `Voided`).
- **Envío**: la emisión intenta `sendBill` en línea; si no hay respuesta, responde 202 y el worker reintenta con los mismos bytes firmados hasta el plazo de SUNAT.
- **Correlativo**: lo asigna la API, o envías el tuyo en `number`.
- **Secretos**: certificado, su contraseña, clave SOL y secretos de webhook se guardan cifrados con AES-256-GCM. La API key se guarda solo como hash.

La especificación normativa está en [docs/01-especificacion-sunat.md](docs/01-especificacion-sunat.md) y el diseño en [docs/02-diseno.md](docs/02-diseno.md) (su sección 0 manda sobre el resto).

## Requisitos

- .NET SDK 10
- Docker con Docker Compose (también lo usan las pruebas de integración)
- Un certificado digital en formato PFX, con clave RSA de 2048 bits o más y vigente (para Beta sirve uno autofirmado)
- Salida HTTPS hacia `e-beta.sunat.gob.pe`
- OpenSSL, solo para generar claves y un certificado de pruebas (viene con Git for Windows)

Puertos locales: API en `5080` y SQL Server en `14340`, ambos publicados solo en `127.0.0.1`.

## Variables de entorno

La aplicación valida la configuración al arrancar y no inicia si falta un secreto o una clave tiene un formato incorrecto. En variables de entorno, `__` separa secciones.

### Aplicación

| Variable | Defecto | Secreto | Descripción |
|---|---|---|---|
| `ConnectionStrings__Default` | obligatoria | sí | Cadena de conexión a SQL Server (API y DbUp) |
| `Auth__PlatformKey` | obligatoria | sí | Clave para registrar tenants, mínimo 32 caracteres |
| `Auth__JwtSigningKey` | obligatoria | sí | Firma de los JWT, mínimo 32 caracteres |
| `Auth__JwtIssuer` | `sunat-billing-api` | no | Emisor del JWT |
| `Auth__JwtAudience` | `sunat-billing-api` | no | Audiencia del JWT |
| `Auth__JwtLifetimeMinutes` | `15` | no | De 1 a 60 |
| `Encryption__ActiveKeyId` | obligatoria | no | Id de la clave maestra activa, por ejemplo `k1` (máximo 20) |
| `Encryption__Keys__<id>` | obligatoria | sí | 32 bytes en base64 por cada id |
| `Sunat__BillServiceUrl` | URL de Beta | no | `https://e-beta.sunat.gob.pe/ol-ti-itcpfegem-beta/billService` |
| `Sunat__CdrQueryUrl` | vacío | no | Consulta de CDR; Beta no la tiene |
| `Sunat__TimeoutSeconds` | `30` | no | Mayor que 0 y menor que 100 |
| `Sunat__IgvRate` | `0.18` | no | Tasa de IGV |
| `Signature__SignatureAlgorithm` | `RsaSha256` | no | `RsaSha256` o `RsaSha1` |
| `Signature__DigestAlgorithm` | `Sha256` | no | `Sha256` o `Sha1` |
| `Signature__Canonicalization` | `Exclusive` | no | `Exclusive` o `Inclusive` |
| `Submission__PollSeconds` | `5` | no | Frecuencia del worker de envíos |
| `Submission__LeaseSeconds` | `120` | no | Reserva de un envío, mínimo 60 |
| `Submission__WorkerEnabled` | `true` | no | Apaga el worker de envíos |
| `Submission__DeadlineRules__N__*` | reglas internas | no | `EffectiveFrom`, `InvoiceSubmissionDays` (3), `ReceiptSubmissionDays` (7), `VoidDays` (7), `VoidCountsFromIssueDate`. Si defines una, reemplazan a las internas |
| `RateLimiting__TenantPerMinute` | `300` | no | Peticiones por tenant |
| `RateLimiting__TokenPerMinute` | `10` | no | `/auth/token` por IP |
| `RateLimiting__RegistrationPerMinute` | `5` | no | `/tenants` por IP |
| `RateLimiting__AuthFailuresPerMinute` | `20` | no | Fallos de autenticación por IP |
| `Webhooks__DispatcherEnabled` | `true` | no | Apaga la entrega de webhooks |
| `Webhooks__AllowInsecureTargets` | `false` | no | Permite http y destinos privados; solo tiene efecto en `Development` |
| `ForwardedHeaders__KnownNetworks__N` | vacío | no | Redes (CIDR) del proxy o ingress cuyo `X-Forwarded-For` es confiable. Fuera de `Development` la API no arranca sin al menos una, salvo con `NoProxy` |
| `ForwardedHeaders__NoProxy` | `false` | no | Declara que los clientes se conectan directamente, sin proxy delante |
| `Certificate__RequireRucMatch` | `true` | no | Exige que el certificado declare el RUC del tenant (`OU`, `serialNumber` u `organizationIdentifier`) |
| `Pdf__RegularFontPath`, `Pdf__BoldFontPath` | fuentes del sistema | no | Fuentes TrueType alternativas. La API no arranca si la ruta no existe, no se puede leer, no es TrueType o le faltan caracteres del español |
| `Pdf__ConsultationUrl` | vacío | no | URL de respaldo de la página de consulta para los tenants que no guardaron la suya. `https` (`http` solo en `Development`), máximo 200. Sin ninguna, el PDF indica que pidas el XML al emisor |
| `Pdf__Tenants__<RUC>__ConsultationUrl` | vacío | no | Respaldo para un emisor concreto; tiene prioridad sobre la global, pero no sobre la que guardó el tenant |
| `Swagger__Enabled` | `false` | no | Publica Swagger fuera de `Development` |
| `KeyVault__Uri` | vacío | no | Carga secretos desde Azure Key Vault |
| `ASPNETCORE_ENVIRONMENT` | `Production` | no | `Development` habilita http y Swagger |
| `ASPNETCORE_URLS` | según el host | no | En el contenedor escucha en `8080` |

### Docker Compose (archivo `.env`)

| Variable | Obligatoria | Se traduce a |
|---|---|---|
| `SA_PASSWORD` | sí | Contraseña `sa` del SQL Server local (cumple la política de SQL Server y evita `;` y `$`) |
| `PLATFORM_KEY` | sí | `Auth__PlatformKey` |
| `JWT_SIGNING_KEY` | sí | `Auth__JwtSigningKey` |
| `MASTER_KEY` | sí | `Encryption__Keys__k1` |
| `SUNAT_BILL_SERVICE_URL` | no | `Sunat__BillServiceUrl` |
| `SIGNATURE_ALGORITHM` | no | `Signature__SignatureAlgorithm` |
| `SIGNATURE_DIGEST` | no | `Signature__DigestAlgorithm` |
| `SIGNATURE_CANONICALIZATION` | no | `Signature__Canonicalization` |
| `PDF_CONSULTATION_URL` | no | `Pdf__ConsultationUrl` |
| `FORWARDED_KNOWN_NETWORK` | no | `ForwardedHeaders__KnownNetworks__0` |
| `FORWARDED_NO_PROXY` | no | `ForwardedHeaders__NoProxy` |
| `CERTIFICATE_REQUIRE_RUC_MATCH` | no | `Certificate__RequireRucMatch` |

El compose solo pasa a la API las variables de esta tabla. Para usar cualquier otra, agrégala en un `docker-compose.override.yml`.

## Levantar con Docker Compose

```bash
cp .env.example .env        # completa los cuatro valores obligatorios
openssl rand -hex 32        # PLATFORM_KEY
openssl rand -hex 32        # JWT_SIGNING_KEY
openssl rand -base64 32     # MASTER_KEY

docker compose up -d --build
curl http://localhost:5080/health/ready
```

El orden es `sqlserver` (hasta estar sano), `dbup` (aplica los scripts y termina) y `api`. Swagger queda en `http://localhost:5080/swagger`.

```bash
docker compose logs -f api
docker compose down          # conserva los datos
docker compose down -v       # borra también la base de datos
```

Guarda `MASTER_KEY`: si la pierdes, cada tenant tiene que volver a cargar su certificado y sus credenciales.

## Levantar en local

Con la API fuera de Docker. `dotnet run` no lee `.env`, así que define las variables en tu terminal. El perfil de `launchSettings.json` ya usa `Development` y el puerto 5080.

PowerShell:

```powershell
docker compose up -d sqlserver
$env:ConnectionStrings__Default = "Server=127.0.0.1,14340;Database=SunatBilling;User Id=sa;Password=<tu SA_PASSWORD>;TrustServerCertificate=True"
dotnet run --project src/SunatBilling.DbUp

$env:Auth__PlatformKey = "<al menos 32 caracteres>"
$env:Auth__JwtSigningKey = "<al menos 32 caracteres>"
$env:Encryption__ActiveKeyId = "k1"
$env:Encryption__Keys__k1 = "<32 bytes en base64>"
dotnet run --project src/SunatBilling.WebApi
```

Bash:

```bash
docker compose up -d sqlserver
export ConnectionStrings__Default="Server=127.0.0.1,14340;Database=SunatBilling;User Id=sa;Password=<tu SA_PASSWORD>;TrustServerCertificate=True"
dotnet run --project src/SunatBilling.DbUp

export Auth__PlatformKey="<al menos 32 caracteres>"
export Auth__JwtSigningKey="<al menos 32 caracteres>"
export Encryption__ActiveKeyId="k1"
export Encryption__Keys__k1="<32 bytes en base64>"
dotnet run --project src/SunatBilling.WebApi
```

Usa `127.0.0.1` y no `localhost` en la cadena de conexión: SQL Server se publica solo en IPv4, `localhost` suele resolver primero a `::1` y la conexión falla con el error 258.

`docker compose up -d sqlserver` necesita igualmente el `.env` completo, porque Compose valida todo el archivo. La compilación instala los hooks de Husky.Net; si no los quieres, define `HUSKY=0`.

El primer commit del repositorio pasa por los hooks con todos los archivos a la vez (formato, pruebas de arquitectura y escáner de secretos) y puede tardar unos minutos. No lo interrumpas; los siguientes son mucho más rápidos. El escáner revisa el árbol completo en segundos. Si un archivo de C# está añadido solo en parte, el hook no lo formatea: solo lo comprueba y detiene el commit si no cumple el formato.

## Primer uso

1. Genera un certificado de pruebas (solo Beta; pon en el `OU` el mismo RUC que vas a registrar, o la API responde 400 `Tenant.Certificate.RucMismatch`). En PowerShell puedes usar el script, que te pide la contraseña del PFX:

   ```powershell
   ./scripts/new-test-certificate.ps1 -Ruc 20601234565 -OutputPath test.pfx
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD/test.pfx"))
   ```

   O con OpenSSL:

   ```bash
   MSYS_NO_PATHCONV=1 openssl req -x509 -newkey rsa:2048 -days 365 -nodes \
     -subj "/CN=EMPRESA DE PRUEBA/OU=20601234565" -keyout key.pem -out cert.pem
   openssl pkcs12 -export -inkey key.pem -in cert.pem -out test.pfx
   base64 -w0 test.pfx
   ```

   No subas esos archivos al repositorio (`.gitignore` ya excluye `*.pfx` y `*.pem`).

2. Registra el tenant con `X-Platform-Key`. En Beta, el usuario SOL es `MODDATOS` y la contraseña `moddatos` (credenciales públicas de pruebas). Los ejemplos de Swagger, del `.http` y de Postman traen `CLAVE_SOL_PRUEBAS`: reemplázalo por esa contraseña antes de enviar. El registro no prueba la clave SOL contra SUNAT, así que un valor equivocado recién falla al emitir. La respuesta muestra la `apiKey` una sola vez.
3. Emite con `X-Api-Key`, o canjea la clave por un JWT en `POST /api/v1/auth/token`.

Tienes todas las llamadas listas en:

- [docs/ejemplos/sunat-billing-api.http](docs/ejemplos/sunat-billing-api.http) (extensión REST Client de VS Code)
- [docs/ejemplos/sunat-billing.postman_collection.json](docs/ejemplos/sunat-billing.postman_collection.json)

| Método y ruta | Autenticación |
|---|---|
| `POST /api/v1/tenants` | `X-Platform-Key` |
| `GET` y `PUT /api/v1/tenants/me/certificate` (el `GET` informa el vencimiento), `PUT /api/v1/tenants/me/credentials` | tenant |
| `GET`, `PUT` y `DELETE /api/v1/tenants/me/consultation-url` | tenant |
| `POST /api/v1/tenants/me/api-keys/rotate`, `POST /api/v1/auth/token` | `X-Api-Key` (no JWT) |
| `POST /api/v1/documents/invoices` (facturas y boletas), `/credit-notes`, `/debit-notes` | tenant |
| `POST /api/v1/documents/voided`, `GET /api/v1/documents/voided/{id}` | tenant |
| `GET /api/v1/documents/{id}`, `/{id}/xml`, `/{id}/cdr`, `/{id}/pdf?format=a4\|ticket80\|ticket58` | tenant |
| `POST /api/v1/webhooks`, `GET /api/v1/webhooks`, `DELETE /api/v1/webhooks/{id}` | tenant |
| `GET /health/live`, `GET /health/ready` | anónimo |

## Representación impresa

`GET /api/v1/documents/{id}/pdf?format=...` genera el PDF al vuelo. Cualquier otro valor responde 400 `Document.Pdf.Format.Invalid`.

| `format` | Papel | Detalle |
|---|---|---|
| `a4` (por defecto) | A4 | Emisor y recuadro RUC, tipo y número en la cabecera de cada página; cabecera de la tabla repetida; totales sin cortar |
| `ticket80` | Rollo de 80 mm, imprimibles 72 mm | Una sola página del alto justo, solo negro, QR de 5 puntos por módulo a 203 dpi |
| `ticket58` | Rollo de 58 mm, imprimibles 48 mm | Igual, con letra menor y QR de 4 puntos por módulo |

- Imprime los tickets al **100 %** (sin "ajustar a la página") y con el ancho de papel de la impresora; no hace falta ningún margen del controlador.
- Un comprobante que no está `Accepted` lleva un aviso visible (`RECHAZADO`, `ANULADO`, `ANULACIÓN EN TRÁMITE`, `NO VALIDADO POR SUNAT` o `PENDIENTE DE VALIDACIÓN`), y en A4 además una marca de agua. Solo `Rejected`, `Voided` y `Error` por plazo vencido se declaran sin validez tributaria: una anulación en trámite sigue vigente mientras SUNAT no la acepte.
- El precio unitario se imprime con hasta 10 decimales, como en el XML. Las notas no imprimen descuento por línea: llevan el precio neto, igual que su XML. El total "Descuentos (inc. IGV)" es informativo.
- Mientras `Sunat__BillServiceUrl` no apunte al host de producción de SUNAT (`e-factura.sunat.gob.pe`), cada PDF dice que es de pruebas y no tiene valor tributario.
- Datos opcionales al emitir: `issueTime` (por defecto, la hora de Lima) y `branch` (`name` hasta 100, `address` hasta 200 y `establishmentCode` de 4 dígitos). El nombre y la dirección solo se imprimen; el código va además en `cbc:AddressTypeCode` del XML. Sin `branch` se imprime el código de establecimiento. Las notas heredan la sucursal y el código del comprobante afectado.
- **Establecimientos:** `0000` es el domicilio fiscal; usa `0001`, `0002`, etc. (los que declaraste a SUNAT) en las sucursales anexas. El XML conserva la dirección fiscal y cambia solo el código. Declarar `0000` (en `branch` o en `establishmentCode`) con otra dirección responde 400. Sin código, la emisión se acepta en `0000` y la respuesta avisa en `warnings` (`Document.Branch.EstablishmentCode.Missing`). Una nota de un anexo con otra dirección exige `branch.establishmentCode`.
- **Página de consulta:** guarda la tuya con `PUT /api/v1/tenants/me/consultation-url` (`{ "consultationUrl": "https://..." }`) o al registrar el tenant; aparece al pie del PDF en los tres formatos y se quita con `DELETE`. Exige `https` salvo en `Development`.

> **Al actualizar:** una `Pdf__ConsultationUrl` con `http` o con caracteres no ASCII ahora detiene el arranque fuera de `Development`.
- Solo en un comprobante enorme (más de 5 metros de rollo) el ticket pasa a una segunda página, porque los visores de PDF no admiten páginas más altas.

El número se escribe siempre igual, `F001-1`, sin ceros a la izquierda: en `fullNumber`, el XML, los nombres de archivo, el QR y el PDF. Para cambiar las cuotas de una factura al crédito, emite una nota de crédito con motivo `13` y `paymentTerms`, sin líneas. Envía el JSON en UTF-8. Los textos son de una sola línea: un salto de línea, un tabulador o un nombre de cliente de menos de 3 caracteres responden 400 sin consumir número (mínimos y máximos en [docs/02-diseno.md](docs/02-diseno.md), §0).

"tenant" significa `X-Api-Key` o `Authorization: Bearer <jwt>`. Los errores usan `application/problem+json` con un `code` estable; las propiedades desconocidas en el JSON se rechazan con 400.

La URL de un webhook debe ser `https`, puerto 443 y resolver a direcciones públicas; la de los ejemplos es ficticia, así que cámbiala por la tuya antes de registrar, listar por `id` o eliminar.

Una boleta sin comprador identificado admite hasta S/ 700. En otra moneda debes identificar al comprador, salvo que envíes `exchangeRate` (soles por unidad, solo para este control) y `total × exchangeRate` no supere 700.

El certificado debe declarar el RUC del emisor en `OU`, `serialNumber` u `organizationIdentifier`, solo o con prefijo (`RUC`, `PNRUC`, `VATPE-`, `NTRPE-`). Si el de tu entidad lo declara de otra forma, desactiva el control con `Certificate__RequireRucMatch=false`.

Los webhooks llevan `X-Webhook-Id` y `X-Webhook-Signature: t=<unix>,v1=<hex>`, donde la firma es `HMAC-SHA256(secret, t + "." + cuerpo)` usando el secreto completo, con el prefijo `whsec_`. La entrega es al menos una vez y sin orden: deduplica por `eventId`.

## Migraciones

Los scripts están en `src/SunatBilling.DbUp/Scripts`, numerados e idempotentes. Van embebidos en el ensamblado, así que después de agregar uno hay que recompilar.

```bash
# Local (usa ConnectionStrings__Default o el primer argumento)
dotnet run --project src/SunatBilling.DbUp
dotnet run --project src/SunatBilling.DbUp -- "<cadena de conexión>"

# Ejecuta todos los scripts sin registrarlos, para comprobar que son idempotentes
dotnet run --project src/SunatBilling.DbUp -- --no-journal

# Con Docker Compose
docker compose build dbup
docker compose run --rm dbup
```

DbUp crea la base de datos si no existe y devuelve código 1 si falla. Cada script nuevo debe usar `BEGIN TRY / BEGIN TRANSACTION / BEGIN CATCH`.

## Pruebas

```bash
dotnet test SunatBilling.slnx

dotnet test tests/SunatBilling.UnitTests
dotnet test tests/SunatBilling.ArchitectureTests
dotnet test tests/SunatBilling.IntegrationTests
```

Las pruebas de integración levantan su propio SQL Server con Testcontainers, así que necesitan Docker en marcha. Aplican las migraciones dos veces (para comprobar que son idempotentes) y reemplazan SUNAT y el destino de los webhooks por dobles de prueba: no salen a Internet.

Hoy son 534 pruebas: 359 unitarias, 6 de arquitectura y 169 de integración. De estas últimas, 6 llaman a SUNAT Beta y se omiten si no las activas; la integración continua ejecuta las otras 528.

### Pruebas contra SUNAT Beta

Las pruebas que llaman a SUNAT tienen la categoría `SunatBeta` y solo se ejecutan con la variable `SUNAT_BETA=1`; sin ella aparecen como omitidas:

```bash
# Bash
SUNAT_BETA=1 dotnet test tests/SunatBilling.IntegrationTests --filter "Category=SunatBeta"
```

```powershell
# PowerShell
$env:SUNAT_BETA = "1"; dotnet test tests/SunatBilling.IntegrationTests --filter "Category=SunatBeta"
```

Emiten factura, boleta, nota de crédito, nota de débito, comunicación de baja y resumen diario (con su ticket), además de una factura al crédito con su nota motivo 13, notas con todas las afectaciones y un número corto, a través de la API, con un certificado autofirmado creado al vuelo. Usan las credenciales públicas de `tests/SunatBilling.IntegrationTests/Beta/sunat-beta.example.json` y reescriben la evidencia de [docs/evidencia](docs/evidencia/README.md).

Necesitan salida a Internet y Docker, y dependen de la disponibilidad de Beta, que es un ambiente compartido: un fallo puede no ser del código.

Tras cambiar código: `dotnet format`, `dotnet build`, `dotnet test`.

## Integración continua

[.github/workflows/ci.yml](.github/workflows/ci.yml) se ejecuta con cada push a `main`, `develop` y `qa`, y con cada pull request hacia `main` y `qa`. No necesita secretos y no publica nada.

| Job | Qué hace |
|---|---|
| Security & Governance | Busca secretos en todo el árbol y en cada commit nuevo, y valida los mensajes de commit |
| Build & Test (.NET 10) | `restore`, `format --verify-no-changes`, `build` en Release y `test` sin la categoría `SunatBeta` |
| Docker Build Check | Construye las imágenes de la API y de DbUp, sin subirlas |

- Usa los mismos scripts que los hooks locales: `.husky/scripts/detect-secrets.sh` y `.husky/scripts/validate-commit-msg.csx`.
- `detect-secrets.sh` busca además las formas habituales de escribir un literal en un nombre de contraseña o secreto (`password`, `pwd`, `secret`, `clave`, `contraseña`, `pass`, `solPass` y parecidos): asignaciones, JSON, `.env`, `.http`, YAML, XML, cadenas de conexión, valores de respaldo con `??` y comandos como `dotnet user-secrets set`, `-Password` o `sqlcmd -P`. Es una ayuda por patrones, línea por línea, y no garantiza que no se escape un secreto:
  - No detecta un valor pasado sin nombre (`new Credentials("usuario", "...")`), partido en varias líneas, guardado bajo un nombre neutro o de menos de 3 caracteres.
  - Deja pasar los marcadores (`<...>`, `{{variable}}`, `${VARIABLE}`, `CLAVE_SOL_PRUEBAS`, `REEMPLAZA_...`, `tu-clave`), los códigos de error (`Tenant.Sol.Password.Required`), las claves de configuración de solo letras (`Sol:Password`), las cabeceras `X-...`, las rutas de archivos de secretos y unos pocos valores del repositorio, cada uno válido solo en su archivo. Un secreto real con una de esas formas también pasa.
  - Puede marcar texto inocente. Si pasa, usa un marcador o genera el valor al ejecutar.
- `.husky/scripts/test-detect-secrets.sh` planta casos en un repositorio temporal y comprueba cuáles se marcan. Ejecútalo si cambias el escáner; el job de gobernanza también lo ejecuta.
- [.gitguardian.yaml](.gitguardian.yaml) configura la CLI `ggshield`: ignora las rutas que solo tienen datos sintéticos y la clave pública de SUNAT Beta. No cambia lo que revisa `detect-secrets.sh`, y no cuentes con que la integración de GitHub de GitGuardian lo lea: configura las exclusiones y cierra los incidentes en tu panel de GitGuardian.
- El mensaje de cada commit es solo la línea de asunto: sin cuerpo ni `Co-Authored-By`. Si haces *squash merge* en GitHub, borra la descripción propuesta y deja un título con el mismo formato. Los commits de merge no se validan.
- En una rama nueva o después de un force push se revisan los commits que no están en `main`; si es `main`, todo el historial.
- Un secreto que borras en un commit posterior sigue en el historial y el job falla: revoca la clave y reescribe esos commits antes de integrarlos.
- Un push nuevo cancela la compilación y las imágenes anteriores de la misma rama o pull request; la revisión de secretos y mensajes nunca se cancela, para no dejar commits sin revisar.
- Algunas pruebas de webhooks necesitan que `example.com` resuelva a una dirección pública, aunque nada se conecta a él: el job la fija en `/etc/hosts` para no depender del DNS. En local, esas pruebas necesitan DNS.

Para repetir en local lo mismo que hace el job de compilación (en Linux o en Git Bash, con Docker en marcha):

```bash
dotnet restore SunatBilling.slnx
dotnet format SunatBilling.slnx --verify-no-changes --no-restore
dotnet build SunatBilling.slnx --configuration Release --no-restore
dotnet test SunatBilling.slnx --configuration Release --no-build --filter "Category!=SunatBeta"
```

## Despliegue en Azure

Esquema propuesto en el diseño. No hay infraestructura como código ni despliegue automático en el repositorio, y estos pasos no se han ejecutado: valídalos al desplegar.

| Recurso | Uso |
|---|---|
| Azure Container Registry | Imágenes de la API y de DbUp |
| Azure Container Apps | API con ingress HTTPS y **mínimo 1 réplica** |
| Container Apps Job | Ejecuta DbUp antes de cada despliegue |
| Azure SQL Database | Datos |
| Azure Key Vault | Secretos, con soft delete y purge protection |
| Log Analytics o Application Insights | Logs y alertas |

1. Construye las imágenes desde la raíz:

   ```bash
   az acr build -r <acr> -t sunat-billing-api:<version> -f src/SunatBilling.WebApi/Dockerfile .
   az acr build -r <acr> -t sunat-billing-dbup:<version> -f src/SunatBilling.DbUp/Dockerfile .
   ```

2. Crea los secretos en Key Vault, con `--` en lugar de `__`: `ConnectionStrings--Default`, `Auth--PlatformKey`, `Auth--JwtSigningKey`, `Encryption--Keys--k1`.
3. Crea la base de datos y ejecuta DbUp como Job con un login que tenga permisos DDL. DbUp no lee Key Vault: pásale `ConnectionStrings__Default` como secreto del Job.
4. Despliega la Container App con Managed Identity (rol `Key Vault Secrets User`), puerto de destino `8080`, `--min-replicas 1` y estas variables: `ASPNETCORE_ENVIRONMENT=Production`, `KeyVault__Uri`, `Encryption__ActiveKeyId=k1` y `ForwardedHeaders__KnownNetworks__0=<red del ingress>` (obligatoria: sin ella la API no arranca).
5. Da a la identidad de la API solo lectura y escritura de datos en la base (por ejemplo, con `Authentication=Active Directory Default` en la cadena de conexión).
6. Configura las probes: liveness `/health/live` y readiness `/health/ready`.
7. Configura alertas sobre comprobantes en `Error` o `NeedsReview` y webhooks `Failed`.

Ten en cuenta:

- Con escala a cero no habría reintentos ni consulta de tickets, porque los workers viven en el proceso. Varias réplicas son posibles: cada envío se reserva antes de procesarse.
- Sin `ForwardedHeaders__KnownNetworks`, todos los clientes parecerían venir de la IP del ingress y un atacante bloquearía a todos; por eso la API se niega a arrancar. Usa `ForwardedHeaders__NoProxy=true` solo si no hay ningún proxy delante.
- Para rotar la clave maestra: agrega la nueva, ponla como `ActiveKeyId`, reinicia y deja que `SecretReencryptionService` recifre. Retira la anterior cuando ninguna fila la use.
- El `docker-compose.yml` es solo para desarrollo (usa `Development`, http y el usuario `sa`).

## Límites del alcance

Incluye comprobantes 01, 03, 07 y 08; operaciones gravadas, exoneradas, inafectas y gratuitas con descuento por línea; comunicación de baja y resumen diario de anulación; consulta, XML, CDR, PDF (A4 y ticket de 80 y 58 mm) y webhooks. Monedas `PEN` y `USD`.

No incluye:

- Producción de SUNAT, OSE o PSE
- Guías de remisión, retenciones, percepciones, detracciones, ICBPER y exportación
- Descuentos globales, anticipos y descuento por línea informado en notas
- Impresión directa en la impresora (ESC/POS): la API entrega PDF
- Envío de boletas por resumen diario (se envían una a una con `sendBill`; el resumen solo se usa para anularlas)
- Administración de series, y listado o búsqueda de comprobantes (la consulta es solo por `id`)
- Administración de tenants: no hay endpoints para desactivar un tenant, editar sus datos fiscales ni revocar de inmediato una API key (solo rotación, con 24 horas de solapamiento; una clave ya rotada no puede rotar otra vez)
- CORS: es una API entre servidores

Límites: 500 líneas por comprobante, 100 comprobantes por petición de anulación, 5 webhooks activos por tenant, cuerpo de 512 KB (128 KB al registrar o cambiar el certificado) y PFX de hasta 64 KB.

## Pendientes antes de producción

Normativa y SUNAT:

- Revisar los cambios que rigen **desde el 2027-01-01** (sección 6.2 de la especificación): plazos de baja, código de producto SUNAT obligatorio y nuevas validaciones. Los plazos son configurables, pero hoy `sunatProductCode` es opcional.
- Confirmar los puntos marcados **SIN VERIFICAR** en la especificación, en especial las operaciones gratuitas (`FreeOperationConvention`) y la identificación del cliente anónimo.
- Usar un certificado de una entidad autorizada y registrado en SOL, un usuario SOL secundario y las URL de producción; hacer la homologación que SUNAT exija.
- Configurar `Sunat__CdrQueryUrl`; sin él, un código "ya registrado" termina en `NeedsReview`.
- Definir quién atiende `Error` y `NeedsReview`: no hay pantalla ni endpoint para resolverlos a mano.

Operación y seguridad:

- Infraestructura como código, despliegue automático y copias de seguridad probadas.
- El rate limiting y el bloqueo por fallos de autenticación son por instancia y en memoria.
- Definir la retención y el archivo de XML y CDR (hoy se guardan en la base de datos).
- Revisión de seguridad y pruebas de carga.

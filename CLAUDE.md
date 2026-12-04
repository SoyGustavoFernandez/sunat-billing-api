# sunat-billing-api: reglas de trabajo

API REST multi-tenant de facturación electrónica SUNAT (SEE - Del Contribuyente), ambiente Beta.
Independiente de SOFIA: PROHIBIDO modificar ../sofia-apis, ../sofia-web-spa o ../sofia-docs (solo lectura).

## Stack y estructura (fijado por el orquestador)
- .NET 10 / C# 13, solución `SunatBilling.slnx`
- `src/`: SunatBilling.Domain, .Application, .Infrastructure, .WebApi, .DbUp
- `tests/`: SunatBilling.UnitTests, .IntegrationTests, .ArchitectureTests
- MediatR 14.1.0, FluentValidation 11.11.0, Result Pattern, EF Core 10.0.7 (escritura), Dapper (lecturas)
- xUnit 2.9.3, FluentAssertions 7.2.0 (NO 8.x: licencia comercial), Moq 4.20.72, Testcontainers.MsSql 4.15.0
- SonarAnalyzer.CSharp 9.32.0.97167 en proyectos que no son de test (src/Directory.Build.props)
- Resiliencia con Polly (Microsoft.Extensions.Http.Resilience)

## Decisiones de diseño obligatorias
- Auth: clave de plataforma (configuración) para `POST /api/v1/tenants`; devuelve una API key por tenant que se guarda solo como hash. `X-Api-Key` y, opcionalmente, JWT canjeado por esa clave
- Certificado PFX, su contraseña y la clave SOL se guardan cifrados (AES-256-GCM); clave maestra desde configuración o Azure Key Vault
- Aislamiento estricto por tenant en toda consulta (query filter + prueba que lo demuestre)
- Idempotencia por `externalId` único por tenant: reintentar una venta nunca emite dos comprobantes
- Correlativo: lo asigna la API de forma atómica; el cliente puede enviar el suyo (SOFIA ya numera sus series)
- El DTO de entrada solo lleva datos comerciales; admite precio unitario con o sin IGV
- Dinero en `decimal`, redondeo `MidpointRounding.AwayFromZero`
- Migraciones: scripts SQL idempotentes en SunatBilling.DbUp, cada uno con `BEGIN TRY / BEGIN TRANSACTION / BEGIN CATCH`
- Webhooks firmados con HMAC-SHA256 y protegidos contra SSRF
- Puertos locales: API http 5080, SQL Server propio en 14340 (no usar el contenedor `sqlserver_db` de SOFIA)

## Reglas de código
- Un archivo por clase (Command, Validator y Handler separados)
- Códigos de error con puntos: `Entidad.Campo.Motivo`
- Comentarios en inglés, de UNA sola línea (también `/// <summary>` y cabeceras SQL)
- Identificadores en inglés; documentación en español, con tuteo (nunca voseo)
- Pruebas: `Metodo_Escenario_ResultadoEsperado`
- Nunca secretos reales en el repo; las credenciales públicas de SUNAT Beta (MODDATOS) van solo en configuración de ejemplo/Development
- Tras cambiar código: `dotnet format`, `dotnet build`, `dotnet test`
- NO hacer `git commit`, `git add` ni `push`: eso lo decide el usuario

## Commits (cuando el usuario lo pida)
`<feat|fix|docs|style|refactor|perf|test|chore|build|ci>(<domain|app|infra|api|db|test|pdf|ubl|sunat>): descripción`, solo la línea de asunto, sin Co-Authored-By

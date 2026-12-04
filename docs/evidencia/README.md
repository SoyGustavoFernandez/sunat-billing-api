# Evidencia de envíos a SUNAT Beta

La genera la prueba `BetaIssuanceTests` con datos ficticios y un certificado autofirmado que se crea al ejecutarla.
Para regenerarla: `SUNAT_BETA=1 dotnet test tests/SunatBilling.IntegrationTests --filter Category=SunatBeta`.

## Factura gravada F239-5546246

- XML firmado: `20000000001-01-F239-5546246.xml`
- CDR descomprimido: `R-20000000001-01-F239-5546246.xml`
- DigestValue: `txeBFzuoUz7r9sjmizmbThrN99i2tdgfgsv7CBCwQ6s=`
- Envío: sendBill
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: La Factura numero F239-5546246, ha sido aceptada
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:08:37

## Boleta de venta B132-5546246

- XML firmado: `20000000001-03-B132-5546246.xml`
- CDR descomprimido: `R-20000000001-03-B132-5546246.xml`
- DigestValue: `oZ5xjbOlFRgZkZGbAXACMhPXHsUXgz0THMN5qczWfEk=`
- Envío: sendBill
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: La Boleta numero B132-5546246, ha sido aceptada
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:08:37

## Nota de crédito F239-5546246

- XML firmado: `20000000001-07-F239-5546246.xml`
- CDR descomprimido: `R-20000000001-07-F239-5546246.xml`
- DigestValue: `cdcsoD2qHS1HZvMeWgz9TZAZ9gDCSrp+qKZZYD80lr4=`
- Envío: sendBill
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: La Nota de Credito numero F239-5546246, ha sido aceptada
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:08:38

## Nota de débito F239-5546246

- XML firmado: `20000000001-08-F239-5546246.xml`
- CDR descomprimido: `R-20000000001-08-F239-5546246.xml`
- DigestValue: `TWVHblYkBMKDkLTbEh8Z1JFePG2yqHYx9cAVvufvKw8=`
- Envío: sendBill
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: La Nota de Debito numero F239-5546246, ha sido aceptada
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:08:38

## Factura que luego se da de baja F239-5546247

- XML firmado: `20000000001-01-F239-5546247.xml`
- CDR descomprimido: `R-20000000001-01-F239-5546247.xml`
- DigestValue: `KZcW0xhqg5I5ndFUub/wp/kREl72ff8detoTaXXScJE=`
- Envío: sendBill
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: La Factura numero F239-5546247, ha sido aceptada
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:08:38

## Comunicación de baja RA-20261204-57882

- XML firmado: `20000000001-RA-20261204-57882.xml`
- CDR descomprimido: `R-20000000001-RA-20261204-57882.xml`
- DigestValue: `oY4O743ImNTnPeBg/3jxFvrg41Tqevum3DiRFnYxxsU=`
- Envío: sendSummary, ticket `1796378936607` consultado con getStatus
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: La Comunicacion de baja RA-20261204-57882, ha sido aceptada
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:08:39

## Resumen diario (anulación de boleta) RC-20261204-57882

- XML firmado: `20000000001-RC-20261204-57882.xml`
- CDR descomprimido: `R-20000000001-RC-20261204-57882.xml`
- DigestValue: `clFZmdWpVg1eEhD+5qD3QjKrIT4JpFr0vJvite/fxIk=`
- Envío: sendSummary, ticket `1796378964708` consultado con getStatus
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: El Resumen diario RC-20261204-57882, ha sido aceptado
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:08:39

## Factura al crédito con todas las afectaciones F239-5546248

- XML firmado: `20000000001-01-F239-5546248.xml`
- CDR descomprimido: `R-20000000001-01-F239-5546248.xml`
- DigestValue: `23+AhG76Pg12RdCmMkYNjKOPPAi2CLoBKoHmLoK7a6M=`
- Envío: sendBill
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: La Factura numero F239-5546248, ha sido aceptada
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:09:12

## Nota de crédito motivo 13 F239-5546249

- XML firmado: `20000000001-07-F239-5546249.xml`
- CDR descomprimido: `R-20000000001-07-F239-5546249.xml`
- DigestValue: `+yCBVKfCwSrMLeIfMGh0sLIYuwIB3f6cPAL1Ydz/oHU=`
- Envío: sendBill
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: La Nota de Credito numero F239-5546249, ha sido aceptada
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:09:13

## Nota de crédito mixta sobre factura al crédito F239-5546250

- XML firmado: `20000000001-07-F239-5546250.xml`
- CDR descomprimido: `R-20000000001-07-F239-5546250.xml`
- DigestValue: `oLoJjS3Ay5VN8eti5SMhSsWqGuRc51HOWUh6uj6QAjw=`
- Envío: sendBill
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: La Nota de Credito numero F239-5546250, ha sido aceptada
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:09:13

## Nota de débito mixta sobre factura al crédito F239-5546250

- XML firmado: `20000000001-08-F239-5546250.xml`
- CDR descomprimido: `R-20000000001-08-F239-5546250.xml`
- DigestValue: `kW1QpytvOHJ4+3rTYGCU5FxHWO4f4E08IFod97vJm10=`
- Envío: sendBill
- Estado en la API: Accepted
- ResponseCode: 0
- Descripción: La Nota de Debito numero F239-5546250, ha sido aceptada
- Observaciones: ninguna
- Fecha y hora (Lima): 2026-12-04 05:09:13

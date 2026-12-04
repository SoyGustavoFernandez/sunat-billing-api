# Especificación SUNAT: facturación electrónica SEE - Del Contribuyente (UBL 2.1, Beta)

Fecha de la investigación: 2026-12-03. Destinatario: desarrollador .NET de `sunat-billing-api`.

**Cómo leer este documento**

- **SIN VERIFICAR**: no pude confirmarlo en una fuente oficial vigente. No lo des por cierto; pruébalo contra Beta o confírmalo antes de producción.
- **Recomendación**: decisión de diseño propuesta aquí, no es una regla de SUNAT.
- Los datos de los ejemplos son ficticios. El RUC `20000000001` es el emisor de pruebas de Beta.
- **No se obtuvo el archivo oficial vigente de reglas de validación ni su lista de códigos de error** (las páginas HTML de `cpe.sunat.gob.pe` responden 403). Descárgalo manualmente y contrasta con él las secciones 2, 5 y 8.

> **Aviso importante:** el **2027-01-01** cambian plazos de envío, reglas de baja y varias validaciones (RS 000048-2026, aplazada por RS 000143-2026). Faltan menos de cuatro semanas. Mira la sección 6.

---

## 1. Catálogos (Anexo N.° 8)

### Catálogo 01: tipo de documento

| Código | Documento |
|---|---|
| 01 | Factura |
| 03 | Boleta de venta |
| 07 | Nota de crédito |
| 08 | Nota de débito |
| 09 | Guía de remisión remitente |
| 12 | Ticket de máquina registradora |
| 31 | Guía de remisión transportista |
| 20 / 40 | Retención / Percepción |

### Catálogo 02: moneda

ISO 4217. En la práctica: `PEN`, `USD`.

### Catálogo 05: tributos

| Código (`TaxScheme/ID`) | Nombre (`Name`) | `TaxTypeCode` | Categoría UN/ECE 5305 |
|---|---|---|---|
| 1000 | IGV | VAT | S |
| 1016 | IVAP | VAT | |
| 2000 | ISC | EXC | S |
| 7152 | ICBPER | OTH | |
| 9995 | EXP | FRE | G |
| 9996 | GRA | FRE | Z |
| 9997 | EXO | VAT | E |
| 9998 | INA | FRE | O |
| 9999 | OTROS | OTH | S |

### Catálogo 06: documento de identidad

| Código | Documento |
|---|---|
| 0 | Documento tributario de no domiciliado sin RUC |
| 1 | DNI |
| 4 | Carné de extranjería |
| 6 | RUC |
| 7 | Pasaporte |
| A | Cédula diplomática de identidad |
| B | Documento de identidad del país de residencia |
| C | TIN |
| D | IN |
| E | TAM |
| F | PTP |
| G | Salvoconducto |

### Catálogo 07: afectación del IGV

El mapeo a tributo es la convención que usa Greenter.

| Código | Descripción | Tributo |
|---|---|---|
| 10 | Gravado, operación onerosa | 1000 |
| 11 | Gravado, retiro por premio | 9996 |
| 12 | Gravado, retiro por donación | 9996 |
| 13 | Gravado, retiro | 9996 |
| 14 | Gravado, retiro por publicidad | 9996 |
| 15 | Gravado, bonificaciones | 9996 |
| 16 | Gravado, entrega a trabajadores | 9996 |
| 17 | Gravado, IVAP | 1016 |
| 20 | Exonerado, operación onerosa | 9997 |
| 21 | Exonerado, transferencia gratuita | 9996 |
| 30 | Inafecto, operación onerosa | 9998 |
| 31 | Inafecto, retiro por bonificación | 9996 |
| 32 | Inafecto, retiro | 9996 |
| 33 | Inafecto, retiro por muestras médicas | 9996 |
| 34 | Inafecto, retiro por convenio colectivo | 9996 |
| 35 | Inafecto, retiro por premio | 9996 |
| 36 | Inafecto, retiro por publicidad | 9996 |
| 37 | Inafecto, transferencia gratuita (**SIN VERIFICAR**) | 9996 |
| 40 | Exportación | 9995 |

### Catálogo 09: motivo de nota de crédito

| Código | Motivo |
|---|---|
| 01 | Anulación de la operación |
| 02 | Anulación por error en el RUC |
| 03 | Corrección por error en la descripción o atención de reclamo |
| 04 | Descuento global |
| 05 | Descuento por ítem |
| 06 | Devolución total |
| 07 | Devolución por ítem |
| 08 | Bonificación |
| 09 | Disminución en el valor |
| 10 | Otros conceptos |
| 11 | Ajustes de operaciones de exportación |
| 12 | Ajustes afectos al IVAP |
| 13 | Corrección del monto neto pendiente de pago y/o fechas o montos de cuotas (solo forma de pago al crédito) |

### Catálogo 10: motivo de nota de débito

| Código | Motivo |
|---|---|
| 01 | Intereses por mora |
| 02 | Aumento en el valor |
| 03 | Penalidades / otros conceptos |
| 11, 12 | Ajustes de exportación / IVAP (**SIN VERIFICAR**) |
| 13 | Penalidades en el anexo que rige desde 2027, donde 03 queda como "Otros conceptos" (**SIN VERIFICAR**: la tabla del PDF no se extrajo con claridad) |

Desde 2027, la nota de débito por penalidades debe ser inafecta (regla anunciada con error 3507).

### Catálogo 51: tipo de operación

| Código | Descripción | Aplica a |
|---|---|---|
| 0101 | Venta interna | Factura, boleta |
| 0112 | Venta interna que sustenta gastos deducibles de persona natural | Factura (adquirente con RUC o DNI) |
| 0113 | Venta interna NRUS | Boleta |
| 0200 | Exportación de bienes (0201 a 0208: servicios) | |
| 1001 | Operación sujeta a detracción (1002 a 1004: variantes) | |
| 2001 | Operación sujeta a percepción | |

Desde 2027, 0101 pasa a llamarse "Venta interna no sujeta a detracción, retención o percepción".

### Catálogo 52: leyendas

| Código | Leyenda |
|---|---|
| 1000 | Monto en letras (la guía la marca como opcional; **recomendación**: envíala siempre) |
| 1002 | TRANSFERENCIA GRATUITA DE UN BIEN Y/O SERVICIO PRESTADO GRATUITAMENTE (solo si **todas** las líneas son gratuitas) |
| 2000 | Comprobante de percepción |
| 2001 a 2003 | Bienes o servicios en la Amazonía |
| 2004 / 2005 | Agencia de viaje / Emisor itinerante |
| 2006 | Operación sujeta a detracción |
| 3000 | Código interno generado por el software |

### Catálogos auxiliares que también necesitas

- **16 (tipo de precio):** `01` precio unitario con IGV; `02` valor referencial unitario en operaciones no onerosas.
- **11 (resumen diario, tipo de valor):** `01` gravado, `02` exonerado, `03` inafecto, `04` exportación, `05` gratuitas. Desde 2027 se agregan 06 a 09.
- **19 (resumen diario, estado):** `1` adicionar, `2` modificar, `3` anulado.
- **53 (cargos y descuentos):** `00` descuento por ítem que afecta la base; `01` descuento por ítem que no la afecta; `02` descuento global que afecta la base; `03` descuento global que no la afecta; `04` a `06` anticipos; `45` FISE; `46` recargo al consumo; `47` / `48` cargo por ítem que afecta / no afecta; `49` / `50` cargo global que afecta / no afecta; `51` a `53` percepción.

---

## 2. Cálculo y cuadratura

### 2.1 Precisión y redondeo

| Dato | Formato SUNAT |
|---|---|
| Cantidad, valor unitario, precio unitario | n(12,10) |
| Importes | n(12,2) |
| `Percent`, `MultiplierFactorNumeric` | n(3,5) |

- Usa `decimal` y `Math.Round(x, 2, MidpointRounding.AwayFromZero)`.
- Serializa con `CultureInfo.InvariantCulture`.
- **Recomendación:** redondea los importes en cada línea y suma líneas ya redondeadas para los totales.

### 2.2 IGV

18 % total. En 2026 se compone de IGV 15.5 % + IPM 2.5 % y en 2027 de 15 % + 3 % (Ley 32387); en el XML sigue yendo `18.00`. La tasa reducida de restaurantes y hoteles MYPE (10.5 % en 2026) no aplica a una botica.

### 2.3 Fórmulas por línea

```
V  = valor unitario sin IGV          P = precio unitario con IGV
Q  = cantidad                        D00 = descuentos que afectan la base
C47 = cargos que afectan la base

LineExtensionAmount = round(V*Q, 2) - D00 + C47
IGV línea (gravado) = TaxableAmount * 18 %
TaxTotal línea      = suma de los tributos de la línea
Price/PriceAmount   = V (sin IGV)
PricingReference/AlternativeConditionPrice/PriceAmount = precio unitario con IGV (PriceTypeCode 01)
```

**Si el cliente de la API envía precio con IGV incluido** (**recomendación**, para que el total cobrado no se mueva):

```
total línea = round(P*Q, 2)
base        = round(total línea / 1.18, 2)
IGV         = total línea - base
V           = round(P / 1.18, 10)
```

Con descuento por ítem, el precio de referencia es `(LineExtensionAmount + tributos) / Q` (**SIN VERIFICAR**).

### 2.4 Totales del documento

```
TaxTotal/TaxAmount = IGV + ISC + otros tributos + ICBPER     (sin el IGV de gratuitas)

Un TaxSubtotal por tributo presente:
  1000  TaxableAmount = suma gravada      TaxAmount = suma IGV
  9997  TaxableAmount = suma exonerada    TaxAmount = 0.00
  9998  TaxableAmount = suma inafecta     TaxAmount = 0.00
  9996  TaxableAmount = suma referencial  TaxAmount = IGV referencial

LegalMonetaryTotal (en este orden):
  LineExtensionAmount   = suma de líneas onerosas - descuentos globales 02 + cargos globales 49
  TaxInclusiveAmount    = LineExtensionAmount + TaxTotal/TaxAmount
  AllowanceTotalAmount  = solo descuentos que NO afectan la base
  ChargeTotalAmount     = solo cargos que NO afectan la base
  PrepaidAmount         = anticipos
  PayableRoundingAmount = redondeo
  PayableAmount         = TaxInclusiveAmount - AllowanceTotalAmount + ChargeTotalAmount
                          - PrepaidAmount + PayableRoundingAmount
```

El efecto de los descuentos y cargos globales 02/49 sobre `LegalMonetaryTotal/LineExtensionAmount` está **SIN VERIFICAR** contra las reglas de validación.

### 2.5 Operaciones gratuitas

Práctica actual de Greenter:

- `Price/PriceAmount` = 0.
- `PriceTypeCode` = `02` con el valor referencial unitario.
- `LineExtensionAmount` = valor referencial * cantidad; `TaxableAmount` igual.
- Gratuito gravado (11 a 16): `Percent` 18, `TaxAmount` = 18 % referencial, `TaxScheme` 9996 GRA.
- Ese valor y ese IGV **no** suman a `TaxTotal/TaxAmount`, ni a `LineExtensionAmount` del total, ni a `PayableAmount`. Solo aparecen en el `TaxSubtotal` 9996.

**Discrepancia (SIN VERIFICAR):** la guía de 2017 pone `LineExtensionAmount` 0.00 en la línea gratuita, y el texto del anexo vigente ("Total valor de venta" y "Sub total") sugiere incluir las gratuitas y su impuesto. Sigue la convención de Greenter, que cuadra con lo que paga el cliente, y confírmala contra las reglas de validación.

### 2.6 Tolerancias

Se suele citar una tolerancia de ±1 sol entre lo informado y lo recalculado (**SIN VERIFICAR**; fuentes secundarias discrepan). No diseñes para depender de ella. Códigos relacionados vistos en fuentes secundarias o anexos: 3105 (falta tributo en la línea), 3111 (IGV 0.00 en línea gravada), 3103 (factor por base no cuadra), 2956 (falta el total de tributos), observaciones 4310 y 4312 (totales no cuadran).

### 2.7 Ejemplos verificados a mano

**A. Precio con IGV incluido** (3 unidades a 10.00)

```
total = 30.00
base  = round(30.00/1.18) = round(25.4237) = 25.42
IGV   = 30.00 - 25.42 = 4.58          (25.42 * 0.18 = 4.5756 -> 4.58)
V     = 8.4745762712                  (V * 3 = 25.4237288136 -> 25.42)
```

**B. Ítems mixtos**

| # | Detalle | Afect. | V (sin IGV) | Precio / referencia | Valor línea | IGV | Cobro |
|---|---|---|---|---|---|---|---|
| 1 | 2 x 59.00 con IGV | 10 | 50.00 | 59.00 (01) | 100.00 | 18.00 | 118.00 |
| 2 | 3 x 10.00 con IGV | 10 | 8.4745762712 | 10.00 (01) | 25.42 | 4.58 | 30.00 |
| 3 | 4 x 7.50 | 20 | 7.50 | 7.50 (01) | 30.00 | 0.00 | 30.00 |
| 4 | 1 x 15.00 | 30 | 15.00 | 15.00 (01) | 15.00 | 0.00 | 15.00 |
| 5 | 1 bonificación, ref. 12.00 | 15 | 0.00 | 12.00 (02) | 12.00 | 2.16 (ref.) | 0.00 |

```
Gravada 125.42 | IGV 22.58 | Exonerada 30.00 | Inafecta 15.00
Gratuitas 12.00 | IGV gratuitas 2.16
LineExtensionAmount = 125.42 + 30.00 + 15.00 = 170.42
TaxAmount           = 22.58
TaxInclusiveAmount  = 193.00
PayableAmount       = 193.00        (118 + 30 + 30 + 15)
```

**C. Descuento por ítem del 10 % (código 00):** 2 unidades, V = 100.00.

```
BaseAmount 200.00 | factor 0.10 | Amount 20.00
LineExtensionAmount 180.00 | IGV 32.40 | total 212.40
Precio de referencia = 212.40 / 2 = 106.20
Price/PriceAmount = 100.00
```

**D. Descuento global del 10 % (código 02):** líneas gravadas de 120.00 y 80.00.

```
BaseAmount 200.00 | factor 0.10 | Amount 20.00
TaxSubtotal 1000: TaxableAmount 180.00, TaxAmount 32.40
LineExtensionAmount (total) 180.00 | TaxInclusive 212.40 | Payable 212.40
AllowanceTotalAmount: no se informa
Las líneas siguen mostrando 120.00 y 80.00 (IGV 21.60 y 14.40)
```

En este caso la suma de IGV de líneas (36.00) no coincide con el IGV del documento (32.40): es lo esperado con el descuento 02.

**E. Diferencia por redondeo:** tres líneas de 1 x 10.00 con IGV dan cada una base 8.47 e IGV 1.53. Suma: base 25.41, IGV 4.59, total 30.00. En cambio, `round(25.41*0.18)` = 4.57. **Recomendación:** informa la suma de las líneas (4.59).

---

## 3. Estructura XML

### 3.1 Namespaces y versiones

| Prefijo | URI |
|---|---|
| (raíz factura y boleta) | `urn:oasis:names:specification:ubl:schema:xsd:Invoice-2` |
| (raíz NC) | `urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2` |
| (raíz ND) | `urn:oasis:names:specification:ubl:schema:xsd:DebitNote-2` |
| (raíz RA) | `urn:sunat:names:specification:ubl:peru:schema:xsd:VoidedDocuments-1` |
| (raíz RC) | `urn:sunat:names:specification:ubl:peru:schema:xsd:SummaryDocuments-1` |
| `cac` | `urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2` |
| `cbc` | `urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2` |
| `ext` | `urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2` |
| `sac` (RA, RC) | `urn:sunat:names:specification:ubl:peru:schema:xsd:SunatAggregateComponents-1` |
| `ds` | `http://www.w3.org/2000/09/xmldsig#` |

| Documento | `UBLVersionID` | `CustomizationID` |
|---|---|---|
| Factura, boleta, NC, ND | 2.1 | 2.0 |
| Comunicación de baja (RA) | 2.0 | 1.0 |
| Resumen diario (RC) | 2.0 | 1.1 |

### 3.2 Orden de elementos exigido por el XSD

Omite los que no uses, pero nunca cambies el orden.

**Invoice:** `ext:UBLExtensions`, `UBLVersionID`, `CustomizationID`, `ProfileID`, `ProfileExecutionID`, `ID`, `CopyIndicator`, `UUID`, `IssueDate`, `IssueTime`, `DueDate`, `InvoiceTypeCode`, `Note`*, `TaxPointDate`, `DocumentCurrencyCode`, `TaxCurrencyCode`, `PricingCurrencyCode`, `PaymentCurrencyCode`, `PaymentAlternativeCurrencyCode`, `AccountingCostCode`, `AccountingCost`, `LineCountNumeric`, `BuyerReference`, `InvoicePeriod`, `OrderReference`, `BillingReference`, `DespatchDocumentReference`, `ReceiptDocumentReference`, `StatementDocumentReference`, `OriginatorDocumentReference`, `ContractDocumentReference`, `AdditionalDocumentReference`, `ProjectReference`, `Signature`, `AccountingSupplierParty`, `AccountingCustomerParty`, `PayeeParty`, `BuyerCustomerParty`, `SellerSupplierParty`, `TaxRepresentativeParty`, `Delivery`, `DeliveryTerms`, `PaymentMeans`, `PaymentTerms`, `PrepaidPayment`, `AllowanceCharge`, `TaxExchangeRate`, `PricingExchangeRate`, `PaymentExchangeRate`, `PaymentAlternativeExchangeRate`, `TaxTotal`, `WithholdingTaxTotal`, `LegalMonetaryTotal`, `InvoiceLine`.

**CreditNote:** `UBLExtensions`, `UBLVersionID`, `CustomizationID`, `ProfileID`, `ProfileExecutionID`, `ID`, `CopyIndicator`, `UUID`, `IssueDate`, `IssueTime`, `TaxPointDate`, `CreditNoteTypeCode`, `Note`, `DocumentCurrencyCode`, (otras monedas), `AccountingCostCode`, `AccountingCost`, `LineCountNumeric`, `BuyerReference`, `InvoicePeriod`, `DiscrepancyResponse`, `OrderReference`, `BillingReference`, `DespatchDocumentReference`, `ReceiptDocumentReference`, `ContractDocumentReference`, `AdditionalDocumentReference`, `StatementDocumentReference`, `OriginatorDocumentReference`, `Signature`, `AccountingSupplierParty`, `AccountingCustomerParty`, `PayeeParty`, `BuyerCustomerParty`, `SellerSupplierParty`, `TaxRepresentativeParty`, `Delivery`, `DeliveryTerms`, `PaymentMeans`, `PaymentTerms`, (tipos de cambio), `AllowanceCharge`, `TaxTotal`, `LegalMonetaryTotal`, `CreditNoteLine`.

**DebitNote:** `UBLExtensions`, `UBLVersionID`, `CustomizationID`, `ProfileID`, `ProfileExecutionID`, `ID`, `CopyIndicator`, `UUID`, `IssueDate`, `IssueTime`, `Note`, `TaxPointDate`, `DocumentCurrencyCode`, (otras monedas y costos), `LineCountNumeric`, `InvoicePeriod`, `DiscrepancyResponse`, `OrderReference`, `BillingReference`, `DespatchDocumentReference`, `ReceiptDocumentReference`, `StatementDocumentReference`, `ContractDocumentReference`, `AdditionalDocumentReference`, `Signature`, `AccountingSupplierParty`, `AccountingCustomerParty`, `PayeeParty`, `BuyerCustomerParty`, `SellerSupplierParty`, `TaxRepresentativeParty`, `PrepaidPayment`, `AllowanceCharge`, `Delivery`, `DeliveryTerms`, `PaymentMeans`, `PaymentTerms`, (tipos de cambio), `TaxTotal`, `RequestedMonetaryTotal`, `DebitNoteLine`.

La nota de débito usa `RequestedMonetaryTotal` (no `LegalMonetaryTotal`), `DebitNoteLine` y `DebitedQuantity`.

**Líneas**

- `InvoiceLine`: `ID`, `InvoicedQuantity`, `LineExtensionAmount`, `PricingReference`, `AllowanceCharge`, `TaxTotal`, `Item`, `Price`.
- `CreditNoteLine` / `DebitNoteLine`: `ID`, `CreditedQuantity` / `DebitedQuantity`, `LineExtensionAmount`, `PricingReference`, `TaxTotal`, `AllowanceCharge`, `Item`, `Price`. Ojo: `TaxTotal` y `AllowanceCharge` van invertidos respecto de la factura (**SIN VERIFICAR** contra el XSD de componentes comunes).
- `TaxCategory`: (`ID`), `Percent`, `TaxExemptionReasonCode`, `TaxScheme` (`ID`, `Name`, `TaxTypeCode`).
- `Item`: `Description`, `SellersItemIdentification/ID`, `StandardItemIdentification/ID`, `CommodityClassification/ItemClassificationCode`.
- `AllowanceCharge`: `ChargeIndicator`, `AllowanceChargeReasonCode`, `MultiplierFactorNumeric`, `Amount`, `BaseAmount`.
- `unitCode`: `NIU` (unidad, bienes), `ZZ` (servicios).

**Recomendación:** incluye los XSD de UBL 2.1 en el proyecto de pruebas y valida cada XML generado.

### 3.3 Atributos

| Elemento | Atributos |
|---|---|
| `InvoiceTypeCode` | `listID` = tipo de operación (cat. 51); opcionales `listAgencyName="PE:SUNAT"`, `listName="Tipo de Documento"`, `listURI="urn:pe:gob:sunat:cpe:see:gem:catalogos:catalogo01"` |
| `DocumentCurrencyCode` | `listID="ISO 4217 Alpha"`, `listName="Currency"`, `listAgencyName="United Nations Economic Commission for Europe"` |
| `PartyIdentification/ID` | `schemeID` = cat. 06; opcionales `schemeName="Documento de Identidad"`, `schemeAgencyName="PE:SUNAT"`, `schemeURI="...:catalogo06"` |
| Cantidades | `unitCode`; opcional `unitCodeListID="UN/ECE rec 20"` |
| `PriceTypeCode` | `listName="Tipo de Precio"`, `listAgencyName="PE:SUNAT"`, `listURI="...:catalogo16"` |
| `TaxExemptionReasonCode` | `listName="Afectacion del IGV"`, `listURI="...:catalogo07"` |
| `TaxScheme/ID` | `schemeName="Codigo de tributos"`, `schemeAgencyName="PE:SUNAT"`, `schemeURI="...:catalogo05"` |
| `Note` | `languageLocaleID` = código de leyenda (cat. 52) |
| Importes | `currencyID` |

Los atributos opcionales, si los envías, deben tener el valor exacto (un `listName` mal escrito genera la observación 4252). **Recomendación:** envía solo los imprescindibles. La guía de 2017 ponía el tipo de operación en `ProfileID`; hoy usa `InvoiceTypeCode/@listID`.

### 3.4 Forma de pago (obligatoria en factura)

Contado:

```xml
<cac:PaymentTerms>
  <cbc:ID>FormaPago</cbc:ID>
  <cbc:PaymentMeansID>Contado</cbc:PaymentMeansID>
</cac:PaymentTerms>
```

Crédito con cuotas (`Amount` del primer bloque = monto neto pendiente de pago):

```xml
<cac:PaymentTerms>
  <cbc:ID>FormaPago</cbc:ID>
  <cbc:PaymentMeansID>Credito</cbc:PaymentMeansID>
  <cbc:Amount currencyID="PEN">148.00</cbc:Amount>
</cac:PaymentTerms>
<cac:PaymentTerms>
  <cbc:ID>FormaPago</cbc:ID>
  <cbc:PaymentMeansID>Cuota001</cbc:PaymentMeansID>
  <cbc:Amount currencyID="PEN">74.00</cbc:Amount>
  <cbc:PaymentDueDate>2027-01-04</cbc:PaymentDueDate>
</cac:PaymentTerms>
<cac:PaymentTerms>
  <cbc:ID>FormaPago</cbc:ID>
  <cbc:PaymentMeansID>Cuota002</cbc:PaymentMeansID>
  <cbc:Amount currencyID="PEN">74.00</cbc:Amount>
  <cbc:PaymentDueDate>2027-02-04</cbc:PaymentDueDate>
</cac:PaymentTerms>
```

En boleta no se exige (**SIN VERIFICAR**). En nota de crédito solo va con el motivo 13 y en nota de débito no existe (RS 193-2020/SUNAT, anexo V; copia consultada: https://img.lpderecho.pe/wp-content/uploads/2020/11/Resoluci%C3%B3n-000193-2020-sunat-LP.pdf).

Textos, comprobado en Beta el 2026-12-04:

- Nombre del cliente con menos de 3 caracteres o con salto de línea: rechazo 2022. Motivo de nota con salto: rechazo 2135.
- Observaciones: motivo de baja corto, con salto o con espacios en los extremos 4203 y 2314; razón social 4338; nombre comercial 4092; dirección 4094; urbanización 4095; provincia 4096; departamento 4097; distrito 4098; código de producto 4269.

Comprobado en Beta el 2026-12-03:

- Motivo 13 sin forma de pago: 3257. Con importe total distinto de cero: 3315. Con cuotas y total cero: 0.
- Una nota 07 o una nota de débito con `PaymentTerms` también se acepta (Beta no la valida), pero la API no la envía porque la norma no la prevé.
- Reglas de terceros que la API aplica sin poder verificarlas en Beta: factura afectada al crédito (3260), suma no mayor que su total (3320) y fechas posteriores a su emisión (3321).
- Un nombre de archivo cuyo número no coincide literalmente con `cbc:ID` (con y sin ceros): 1036.
- Beta no detecta duplicados: el mismo número enviado dos veces con otros importes devuelve 0, así que 1033 no se puede probar ahí.

### 3.5 Referencia al documento modificado (NC y ND)

- `cac:DiscrepancyResponse`: `ReferenceID` (serie-número), `ResponseCode` (cat. 09 o 10), `Description`.
- `cac:BillingReference/cac:InvoiceDocumentReference`: `ID` y `DocumentTypeCode` (`01` o `03`).
- Solo sobre una factura con CDR aceptado o una boleta ya entregada al mismo cliente.
- La serie de la nota empieza con `F` o `B` según el documento modificado.
- Desde 2027 los importes de la NC no pueden superar los del documento referido (3503 / observación 4028).

### 3.6 Ejemplo: factura gravada

Archivo `20000000001-01-F001-1.xml`.

```xml
<?xml version="1.0" encoding="UTF-8"?>
<Invoice xmlns="urn:oasis:names:specification:ubl:schema:xsd:Invoice-2"
         xmlns:cac="urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2"
         xmlns:cbc="urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2"
         xmlns:ext="urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2"
         xmlns:ds="http://www.w3.org/2000/09/xmldsig#">
  <ext:UBLExtensions>
    <ext:UBLExtension>
      <ext:ExtensionContent><!-- aquí se inserta ds:Signature --></ext:ExtensionContent>
    </ext:UBLExtension>
  </ext:UBLExtensions>
  <cbc:UBLVersionID>2.1</cbc:UBLVersionID>
  <cbc:CustomizationID>2.0</cbc:CustomizationID>
  <cbc:ID>F001-1</cbc:ID>
  <cbc:IssueDate>2026-12-03</cbc:IssueDate>
  <cbc:IssueTime>10:15:00</cbc:IssueTime>
  <cbc:InvoiceTypeCode listID="0101">01</cbc:InvoiceTypeCode>
  <cbc:Note languageLocaleID="1000">SON CIENTO CUARENTA Y OCHO CON 00/100 SOLES</cbc:Note>
  <cbc:DocumentCurrencyCode>PEN</cbc:DocumentCurrencyCode>
  <cac:Signature>
    <cbc:ID>SIGN20000000001</cbc:ID>
    <cac:SignatoryParty>
      <cac:PartyIdentification><cbc:ID>20000000001</cbc:ID></cac:PartyIdentification>
      <cac:PartyName><cbc:Name>EMPRESA DE PRUEBA S.A.C.</cbc:Name></cac:PartyName>
    </cac:SignatoryParty>
    <cac:DigitalSignatureAttachment>
      <cac:ExternalReference><cbc:URI>#SignatureSP</cbc:URI></cac:ExternalReference>
    </cac:DigitalSignatureAttachment>
  </cac:Signature>
  <cac:AccountingSupplierParty>
    <cac:Party>
      <cac:PartyIdentification><cbc:ID schemeID="6">20000000001</cbc:ID></cac:PartyIdentification>
      <cac:PartyName><cbc:Name>BOTICA DE PRUEBA</cbc:Name></cac:PartyName>
      <cac:PartyLegalEntity>
        <cbc:RegistrationName>EMPRESA DE PRUEBA S.A.C.</cbc:RegistrationName>
        <cac:RegistrationAddress>
          <cbc:ID>150101</cbc:ID>
          <cbc:AddressTypeCode>0000</cbc:AddressTypeCode>
          <cbc:CityName>LIMA</cbc:CityName>
          <cbc:CountrySubentity>LIMA</cbc:CountrySubentity>
          <cbc:District>LIMA</cbc:District>
          <cac:AddressLine><cbc:Line>AV. DE PRUEBA 123</cbc:Line></cac:AddressLine>
          <cac:Country><cbc:IdentificationCode>PE</cbc:IdentificationCode></cac:Country>
        </cac:RegistrationAddress>
      </cac:PartyLegalEntity>
    </cac:Party>
  </cac:AccountingSupplierParty>
  <cac:AccountingCustomerParty>
    <cac:Party>
      <cac:PartyIdentification><cbc:ID schemeID="6">20123456786</cbc:ID></cac:PartyIdentification>
      <cac:PartyLegalEntity><cbc:RegistrationName>CLIENTE FICTICIO S.A.C.</cbc:RegistrationName></cac:PartyLegalEntity>
    </cac:Party>
  </cac:AccountingCustomerParty>
  <cac:PaymentTerms>
    <cbc:ID>FormaPago</cbc:ID>
    <cbc:PaymentMeansID>Contado</cbc:PaymentMeansID>
  </cac:PaymentTerms>
  <cac:TaxTotal>
    <cbc:TaxAmount currencyID="PEN">22.58</cbc:TaxAmount>
    <cac:TaxSubtotal>
      <cbc:TaxableAmount currencyID="PEN">125.42</cbc:TaxableAmount>
      <cbc:TaxAmount currencyID="PEN">22.58</cbc:TaxAmount>
      <cac:TaxCategory>
        <cac:TaxScheme><cbc:ID>1000</cbc:ID><cbc:Name>IGV</cbc:Name><cbc:TaxTypeCode>VAT</cbc:TaxTypeCode></cac:TaxScheme>
      </cac:TaxCategory>
    </cac:TaxSubtotal>
  </cac:TaxTotal>
  <cac:LegalMonetaryTotal>
    <cbc:LineExtensionAmount currencyID="PEN">125.42</cbc:LineExtensionAmount>
    <cbc:TaxInclusiveAmount currencyID="PEN">148.00</cbc:TaxInclusiveAmount>
    <cbc:PayableAmount currencyID="PEN">148.00</cbc:PayableAmount>
  </cac:LegalMonetaryTotal>
  <cac:InvoiceLine>
    <cbc:ID>1</cbc:ID>
    <cbc:InvoicedQuantity unitCode="NIU">2</cbc:InvoicedQuantity>
    <cbc:LineExtensionAmount currencyID="PEN">100.00</cbc:LineExtensionAmount>
    <cac:PricingReference>
      <cac:AlternativeConditionPrice>
        <cbc:PriceAmount currencyID="PEN">59.00</cbc:PriceAmount>
        <cbc:PriceTypeCode>01</cbc:PriceTypeCode>
      </cac:AlternativeConditionPrice>
    </cac:PricingReference>
    <cac:TaxTotal>
      <cbc:TaxAmount currencyID="PEN">18.00</cbc:TaxAmount>
      <cac:TaxSubtotal>
        <cbc:TaxableAmount currencyID="PEN">100.00</cbc:TaxableAmount>
        <cbc:TaxAmount currencyID="PEN">18.00</cbc:TaxAmount>
        <cac:TaxCategory>
          <cbc:Percent>18.00</cbc:Percent>
          <cbc:TaxExemptionReasonCode>10</cbc:TaxExemptionReasonCode>
          <cac:TaxScheme><cbc:ID>1000</cbc:ID><cbc:Name>IGV</cbc:Name><cbc:TaxTypeCode>VAT</cbc:TaxTypeCode></cac:TaxScheme>
        </cac:TaxCategory>
      </cac:TaxSubtotal>
    </cac:TaxTotal>
    <cac:Item>
      <cbc:Description>PRODUCTO DE PRUEBA A</cbc:Description>
      <cac:SellersItemIdentification><cbc:ID>P001</cbc:ID></cac:SellersItemIdentification>
    </cac:Item>
    <cac:Price><cbc:PriceAmount currencyID="PEN">50.00</cbc:PriceAmount></cac:Price>
  </cac:InvoiceLine>
  <cac:InvoiceLine>
    <cbc:ID>2</cbc:ID>
    <cbc:InvoicedQuantity unitCode="NIU">3</cbc:InvoicedQuantity>
    <cbc:LineExtensionAmount currencyID="PEN">25.42</cbc:LineExtensionAmount>
    <cac:PricingReference>
      <cac:AlternativeConditionPrice>
        <cbc:PriceAmount currencyID="PEN">10.00</cbc:PriceAmount>
        <cbc:PriceTypeCode>01</cbc:PriceTypeCode>
      </cac:AlternativeConditionPrice>
    </cac:PricingReference>
    <cac:TaxTotal>
      <cbc:TaxAmount currencyID="PEN">4.58</cbc:TaxAmount>
      <cac:TaxSubtotal>
        <cbc:TaxableAmount currencyID="PEN">25.42</cbc:TaxableAmount>
        <cbc:TaxAmount currencyID="PEN">4.58</cbc:TaxAmount>
        <cac:TaxCategory>
          <cbc:Percent>18.00</cbc:Percent>
          <cbc:TaxExemptionReasonCode>10</cbc:TaxExemptionReasonCode>
          <cac:TaxScheme><cbc:ID>1000</cbc:ID><cbc:Name>IGV</cbc:Name><cbc:TaxTypeCode>VAT</cbc:TaxTypeCode></cac:TaxScheme>
        </cac:TaxCategory>
      </cac:TaxSubtotal>
    </cac:TaxTotal>
    <cac:Item>
      <cbc:Description>PRODUCTO DE PRUEBA B</cbc:Description>
      <cac:SellersItemIdentification><cbc:ID>P002</cbc:ID></cac:SellersItemIdentification>
    </cac:Item>
    <cac:Price><cbc:PriceAmount currencyID="PEN">8.4745762712</cbc:PriceAmount></cac:Price>
  </cac:InvoiceLine>
</Invoice>
```

El `Id` de `ds:Signature` (`SignatureSP`) debe coincidir con la URI de `cac:Signature`.

### 3.7 Ejemplo: boleta

Archivo `20000000001-03-B001-1.xml`. La identificación del cliente anónimo (`schemeID="0"`, `00000000`) está **SIN VERIFICAR**; también se ven `schemeID="1"` o `"-"` en integraciones. Pruébalo en Beta.

```xml
<?xml version="1.0" encoding="UTF-8"?>
<Invoice xmlns="urn:oasis:names:specification:ubl:schema:xsd:Invoice-2"
         xmlns:cac="urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2"
         xmlns:cbc="urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2"
         xmlns:ext="urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2"
         xmlns:ds="http://www.w3.org/2000/09/xmldsig#">
  <ext:UBLExtensions>
    <ext:UBLExtension>
      <ext:ExtensionContent><!-- ds:Signature --></ext:ExtensionContent>
    </ext:UBLExtension>
  </ext:UBLExtensions>
  <cbc:UBLVersionID>2.1</cbc:UBLVersionID>
  <cbc:CustomizationID>2.0</cbc:CustomizationID>
  <cbc:ID>B001-1</cbc:ID>
  <cbc:IssueDate>2026-12-03</cbc:IssueDate>
  <cbc:IssueTime>10:20:00</cbc:IssueTime>
  <cbc:InvoiceTypeCode listID="0101">03</cbc:InvoiceTypeCode>
  <cbc:Note languageLocaleID="1000">SON SIETE CON 00/100 SOLES</cbc:Note>
  <cbc:DocumentCurrencyCode>PEN</cbc:DocumentCurrencyCode>
  <cac:Signature>
    <cbc:ID>SIGN20000000001</cbc:ID>
    <cac:SignatoryParty>
      <cac:PartyIdentification><cbc:ID>20000000001</cbc:ID></cac:PartyIdentification>
      <cac:PartyName><cbc:Name>EMPRESA DE PRUEBA S.A.C.</cbc:Name></cac:PartyName>
    </cac:SignatoryParty>
    <cac:DigitalSignatureAttachment>
      <cac:ExternalReference><cbc:URI>#SignatureSP</cbc:URI></cac:ExternalReference>
    </cac:DigitalSignatureAttachment>
  </cac:Signature>
  <cac:AccountingSupplierParty>
    <cac:Party>
      <cac:PartyIdentification><cbc:ID schemeID="6">20000000001</cbc:ID></cac:PartyIdentification>
      <cac:PartyLegalEntity>
        <cbc:RegistrationName>EMPRESA DE PRUEBA S.A.C.</cbc:RegistrationName>
        <cac:RegistrationAddress><cbc:AddressTypeCode>0000</cbc:AddressTypeCode></cac:RegistrationAddress>
      </cac:PartyLegalEntity>
    </cac:Party>
  </cac:AccountingSupplierParty>
  <cac:AccountingCustomerParty>
    <cac:Party>
      <cac:PartyIdentification><cbc:ID schemeID="0">00000000</cbc:ID></cac:PartyIdentification>
      <cac:PartyLegalEntity><cbc:RegistrationName>CLIENTES VARIOS</cbc:RegistrationName></cac:PartyLegalEntity>
    </cac:Party>
  </cac:AccountingCustomerParty>
  <cac:TaxTotal>
    <cbc:TaxAmount currencyID="PEN">1.07</cbc:TaxAmount>
    <cac:TaxSubtotal>
      <cbc:TaxableAmount currencyID="PEN">5.93</cbc:TaxableAmount>
      <cbc:TaxAmount currencyID="PEN">1.07</cbc:TaxAmount>
      <cac:TaxCategory>
        <cac:TaxScheme><cbc:ID>1000</cbc:ID><cbc:Name>IGV</cbc:Name><cbc:TaxTypeCode>VAT</cbc:TaxTypeCode></cac:TaxScheme>
      </cac:TaxCategory>
    </cac:TaxSubtotal>
  </cac:TaxTotal>
  <cac:LegalMonetaryTotal>
    <cbc:LineExtensionAmount currencyID="PEN">5.93</cbc:LineExtensionAmount>
    <cbc:TaxInclusiveAmount currencyID="PEN">7.00</cbc:TaxInclusiveAmount>
    <cbc:PayableAmount currencyID="PEN">7.00</cbc:PayableAmount>
  </cac:LegalMonetaryTotal>
  <cac:InvoiceLine>
    <cbc:ID>1</cbc:ID>
    <cbc:InvoicedQuantity unitCode="NIU">2</cbc:InvoicedQuantity>
    <cbc:LineExtensionAmount currencyID="PEN">5.93</cbc:LineExtensionAmount>
    <cac:PricingReference>
      <cac:AlternativeConditionPrice>
        <cbc:PriceAmount currencyID="PEN">3.50</cbc:PriceAmount>
        <cbc:PriceTypeCode>01</cbc:PriceTypeCode>
      </cac:AlternativeConditionPrice>
    </cac:PricingReference>
    <cac:TaxTotal>
      <cbc:TaxAmount currencyID="PEN">1.07</cbc:TaxAmount>
      <cac:TaxSubtotal>
        <cbc:TaxableAmount currencyID="PEN">5.93</cbc:TaxableAmount>
        <cbc:TaxAmount currencyID="PEN">1.07</cbc:TaxAmount>
        <cac:TaxCategory>
          <cbc:Percent>18.00</cbc:Percent>
          <cbc:TaxExemptionReasonCode>10</cbc:TaxExemptionReasonCode>
          <cac:TaxScheme><cbc:ID>1000</cbc:ID><cbc:Name>IGV</cbc:Name><cbc:TaxTypeCode>VAT</cbc:TaxTypeCode></cac:TaxScheme>
        </cac:TaxCategory>
      </cac:TaxSubtotal>
    </cac:TaxTotal>
    <cac:Item><cbc:Description>PRODUCTO DE PRUEBA C</cbc:Description></cac:Item>
    <cac:Price><cbc:PriceAmount currencyID="PEN">2.9661016949</cbc:PriceAmount></cac:Price>
  </cac:InvoiceLine>
</Invoice>
```

### 3.8 Ejemplo: nota de crédito (devolución de una unidad)

Archivo `20000000001-07-F001-2.xml`. La nota puede usar una serie `F` propia con su correlativo.

```xml
<?xml version="1.0" encoding="UTF-8"?>
<CreditNote xmlns="urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2"
            xmlns:cac="urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2"
            xmlns:cbc="urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2"
            xmlns:ext="urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2"
            xmlns:ds="http://www.w3.org/2000/09/xmldsig#">
  <ext:UBLExtensions>
    <ext:UBLExtension>
      <ext:ExtensionContent><!-- ds:Signature --></ext:ExtensionContent>
    </ext:UBLExtension>
  </ext:UBLExtensions>
  <cbc:UBLVersionID>2.1</cbc:UBLVersionID>
  <cbc:CustomizationID>2.0</cbc:CustomizationID>
  <cbc:ID>F001-2</cbc:ID>
  <cbc:IssueDate>2026-12-03</cbc:IssueDate>
  <cbc:IssueTime>11:00:00</cbc:IssueTime>
  <cbc:Note languageLocaleID="1000">SON DIEZ CON 00/100 SOLES</cbc:Note>
  <cbc:DocumentCurrencyCode>PEN</cbc:DocumentCurrencyCode>
  <cac:DiscrepancyResponse>
    <cbc:ReferenceID>F001-1</cbc:ReferenceID>
    <cbc:ResponseCode>07</cbc:ResponseCode>
    <cbc:Description>DEVOLUCION POR ITEM</cbc:Description>
  </cac:DiscrepancyResponse>
  <cac:BillingReference>
    <cac:InvoiceDocumentReference>
      <cbc:ID>F001-1</cbc:ID>
      <cbc:DocumentTypeCode>01</cbc:DocumentTypeCode>
    </cac:InvoiceDocumentReference>
  </cac:BillingReference>
  <cac:Signature>
    <cbc:ID>SIGN20000000001</cbc:ID>
    <cac:SignatoryParty>
      <cac:PartyIdentification><cbc:ID>20000000001</cbc:ID></cac:PartyIdentification>
      <cac:PartyName><cbc:Name>EMPRESA DE PRUEBA S.A.C.</cbc:Name></cac:PartyName>
    </cac:SignatoryParty>
    <cac:DigitalSignatureAttachment>
      <cac:ExternalReference><cbc:URI>#SignatureSP</cbc:URI></cac:ExternalReference>
    </cac:DigitalSignatureAttachment>
  </cac:Signature>
  <cac:AccountingSupplierParty>
    <cac:Party>
      <cac:PartyIdentification><cbc:ID schemeID="6">20000000001</cbc:ID></cac:PartyIdentification>
      <cac:PartyLegalEntity>
        <cbc:RegistrationName>EMPRESA DE PRUEBA S.A.C.</cbc:RegistrationName>
        <cac:RegistrationAddress><cbc:AddressTypeCode>0000</cbc:AddressTypeCode></cac:RegistrationAddress>
      </cac:PartyLegalEntity>
    </cac:Party>
  </cac:AccountingSupplierParty>
  <cac:AccountingCustomerParty>
    <cac:Party>
      <cac:PartyIdentification><cbc:ID schemeID="6">20123456786</cbc:ID></cac:PartyIdentification>
      <cac:PartyLegalEntity><cbc:RegistrationName>CLIENTE FICTICIO S.A.C.</cbc:RegistrationName></cac:PartyLegalEntity>
    </cac:Party>
  </cac:AccountingCustomerParty>
  <cac:TaxTotal>
    <cbc:TaxAmount currencyID="PEN">1.53</cbc:TaxAmount>
    <cac:TaxSubtotal>
      <cbc:TaxableAmount currencyID="PEN">8.47</cbc:TaxableAmount>
      <cbc:TaxAmount currencyID="PEN">1.53</cbc:TaxAmount>
      <cac:TaxCategory>
        <cac:TaxScheme><cbc:ID>1000</cbc:ID><cbc:Name>IGV</cbc:Name><cbc:TaxTypeCode>VAT</cbc:TaxTypeCode></cac:TaxScheme>
      </cac:TaxCategory>
    </cac:TaxSubtotal>
  </cac:TaxTotal>
  <cac:LegalMonetaryTotal>
    <cbc:PayableAmount currencyID="PEN">10.00</cbc:PayableAmount>
  </cac:LegalMonetaryTotal>
  <cac:CreditNoteLine>
    <cbc:ID>1</cbc:ID>
    <cbc:CreditedQuantity unitCode="NIU">1</cbc:CreditedQuantity>
    <cbc:LineExtensionAmount currencyID="PEN">8.47</cbc:LineExtensionAmount>
    <cac:PricingReference>
      <cac:AlternativeConditionPrice>
        <cbc:PriceAmount currencyID="PEN">10.00</cbc:PriceAmount>
        <cbc:PriceTypeCode>01</cbc:PriceTypeCode>
      </cac:AlternativeConditionPrice>
    </cac:PricingReference>
    <cac:TaxTotal>
      <cbc:TaxAmount currencyID="PEN">1.53</cbc:TaxAmount>
      <cac:TaxSubtotal>
        <cbc:TaxableAmount currencyID="PEN">8.47</cbc:TaxableAmount>
        <cbc:TaxAmount currencyID="PEN">1.53</cbc:TaxAmount>
        <cac:TaxCategory>
          <cbc:Percent>18.00</cbc:Percent>
          <cbc:TaxExemptionReasonCode>10</cbc:TaxExemptionReasonCode>
          <cac:TaxScheme><cbc:ID>1000</cbc:ID><cbc:Name>IGV</cbc:Name><cbc:TaxTypeCode>VAT</cbc:TaxTypeCode></cac:TaxScheme>
        </cac:TaxCategory>
      </cac:TaxSubtotal>
    </cac:TaxTotal>
    <cac:Item><cbc:Description>PRODUCTO DE PRUEBA B</cbc:Description></cac:Item>
    <cac:Price><cbc:PriceAmount currencyID="PEN">8.4745762712</cbc:PriceAmount></cac:Price>
  </cac:CreditNoteLine>
</CreditNote>
```

### 3.9 Comunicación de baja (RA)

Orden: `ext:UBLExtensions`, `UBLVersionID`, `CustomizationID`, `ID`, `ReferenceDate` (fecha de emisión de los documentos), `IssueDate` (fecha de generación de la comunicación), `cac:Signature`, `cac:AccountingSupplierParty`, `sac:VoidedDocumentsLine`*.

```xml
<VoidedDocuments xmlns="urn:sunat:names:specification:ubl:peru:schema:xsd:VoidedDocuments-1"
                 xmlns:cac="urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2"
                 xmlns:cbc="urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2"
                 xmlns:ext="urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2"
                 xmlns:sac="urn:sunat:names:specification:ubl:peru:schema:xsd:SunatAggregateComponents-1"
                 xmlns:ds="http://www.w3.org/2000/09/xmldsig#">
  <ext:UBLExtensions><ext:UBLExtension><ext:ExtensionContent><!-- ds:Signature --></ext:ExtensionContent></ext:UBLExtension></ext:UBLExtensions>
  <cbc:UBLVersionID>2.0</cbc:UBLVersionID>
  <cbc:CustomizationID>1.0</cbc:CustomizationID>
  <cbc:ID>RA-20261204-1</cbc:ID>
  <cbc:ReferenceDate>2026-12-03</cbc:ReferenceDate>
  <cbc:IssueDate>2026-12-04</cbc:IssueDate>
  <!-- cac:Signature igual que en la factura -->
  <cac:AccountingSupplierParty>
    <cbc:CustomerAssignedAccountID>20000000001</cbc:CustomerAssignedAccountID>
    <cbc:AdditionalAccountID>6</cbc:AdditionalAccountID>
    <cac:Party><cac:PartyLegalEntity><cbc:RegistrationName>EMPRESA DE PRUEBA S.A.C.</cbc:RegistrationName></cac:PartyLegalEntity></cac:Party>
  </cac:AccountingSupplierParty>
  <sac:VoidedDocumentsLine>
    <cbc:LineID>1</cbc:LineID>
    <cbc:DocumentTypeCode>01</cbc:DocumentTypeCode>
    <sac:DocumentSerialID>F001</sac:DocumentSerialID>
    <sac:DocumentNumberID>1</sac:DocumentNumberID>
    <sac:VoidReasonDescription>ERROR EN LA EMISION</sac:VoidReasonDescription>
  </sac:VoidedDocumentsLine>
</VoidedDocuments>
```

### 3.10 Resumen diario (RC)

Cabecera igual a la RA, con `ID` `RC-YYYYMMDD-N` y `CustomizationID` 1.1.

Orden de `sac:SummaryDocumentsLine`: `LineID`, `DocumentTypeCode`, `cbc:ID` (serie-número), `cac:AccountingCustomerParty` (`CustomerAssignedAccountID`, `AdditionalAccountID`; desde 2027 también `Party/PartyLegalEntity/RegistrationName`), `cac:BillingReference` (solo notas), `sac:SUNATPerceptionSummaryDocumentReference`, `cac:Status/cbc:ConditionCode`, `sac:TotalAmount`, `sac:BillingPayment`*, `cac:AllowanceCharge`, `cac:TaxTotal`*.

```xml
<sac:SummaryDocumentsLine>
  <cbc:LineID>1</cbc:LineID>
  <cbc:DocumentTypeCode>03</cbc:DocumentTypeCode>
  <cbc:ID>B001-1</cbc:ID>
  <cac:AccountingCustomerParty>
    <cbc:CustomerAssignedAccountID>00000000</cbc:CustomerAssignedAccountID>
    <cbc:AdditionalAccountID>0</cbc:AdditionalAccountID>
  </cac:AccountingCustomerParty>
  <cac:Status><cbc:ConditionCode>1</cbc:ConditionCode></cac:Status>
  <sac:TotalAmount currencyID="PEN">7.00</sac:TotalAmount>
  <sac:BillingPayment>
    <cbc:PaidAmount currencyID="PEN">5.93</cbc:PaidAmount>
    <cbc:InstructionID>01</cbc:InstructionID>
  </sac:BillingPayment>
  <cac:TaxTotal>
    <cbc:TaxAmount currencyID="PEN">1.07</cbc:TaxAmount>
    <cac:TaxSubtotal>
      <cbc:TaxAmount currencyID="PEN">1.07</cbc:TaxAmount>
      <cac:TaxCategory>
        <cac:TaxScheme><cbc:ID>1000</cbc:ID><cbc:Name>IGV</cbc:Name><cbc:TaxTypeCode>VAT</cbc:TaxTypeCode></cac:TaxScheme>
      </cac:TaxCategory>
    </cac:TaxSubtotal>
  </cac:TaxTotal>
</sac:SummaryDocumentsLine>
```

---

## 4. Firma digital XMLDSig

### 4.1 Ubicación y alcance

- Va en `ext:UBLExtensions/ext:UBLExtension/ext:ExtensionContent/ds:Signature`.
- Firma envuelta (enveloped) sobre todo el documento: `Reference URI=""`.
- `KeyInfo/X509Data/X509Certificate` con el certificado.
- Arma el XML completo (incluido `cac:Signature`), firma y **no vuelvas a tocar los bytes**: ni reindentar ni recodificar.

### 4.2 Algoritmos

| Aspecto | Documentación oficial | Práctica |
|---|---|---|
| Firma | Ejemplos con RSA-SHA1 | Greenter usa RSA-SHA1 por defecto |
| Digest | SHA-1 | SHA-1 por defecto |
| Canonicalización | Inclusiva `http://www.w3.org/TR/2001/REC-xml-c14n-20010315` | Inclusiva por defecto; Greenter permite exclusiva |

- No encontré ningún requisito oficial de SHA-256 (**SIN VERIFICAR**).
- El autor del PR 13 de `thegreenter/xmldsig` (octubre de 2026) reporta que Beta devolvió CDR 0 tanto con RSA-SHA256 + SHA-256 como con SHA-1, y 2335 al alterar el XML. No es una fuente oficial.
- La aceptación de la canonicalización exclusiva está **SIN VERIFICAR**.
- **Recomendación:** RSA-SHA256 + SHA-256 + C14N inclusiva, con el algoritmo configurable para volver a SHA-1 sin recompilar. Tu primera prueba en Beta debe confirmar la elección.

URIs para SHA-256: `http://www.w3.org/2001/04/xmldsig-more#rsa-sha256` y `http://www.w3.org/2001/04/xmlenc#sha256`.

```xml
<ds:Signature Id="SignatureSP">
  <ds:SignedInfo>
    <ds:CanonicalizationMethod Algorithm="http://www.w3.org/TR/2001/REC-xml-c14n-20010315"/>
    <ds:SignatureMethod Algorithm="http://www.w3.org/2001/04/xmldsig-more#rsa-sha256"/>
    <ds:Reference URI="">
      <ds:Transforms>
        <ds:Transform Algorithm="http://www.w3.org/2000/09/xmldsig#enveloped-signature"/>
      </ds:Transforms>
      <ds:DigestMethod Algorithm="http://www.w3.org/2001/04/xmlenc#sha256"/>
      <ds:DigestValue>...</ds:DigestValue>
    </ds:Reference>
  </ds:SignedInfo>
  <ds:SignatureValue>...</ds:SignatureValue>
  <ds:KeyInfo><ds:X509Data><ds:X509Certificate>...</ds:X509Certificate></ds:X509Data></ds:KeyInfo>
</ds:Signature>
```

En .NET: `System.Security.Cryptography.Xml.SignedXml` con `XmlDocument { PreserveWhitespace = true }`, `XmlDsigEnvelopedSignatureTransform` y `SignedXml.XmlDsigRSASHA256Url` (conocimiento general de .NET, no de SUNAT).

### 4.3 Elemento `cac:Signature`

No es la firma criptográfica: es su referencia UBL. Lleva `cbc:ID`, `SignatoryParty` (`PartyIdentification/ID` = RUC del emisor, `PartyName/Name`) y `DigitalSignatureAttachment/ExternalReference/URI` = `#` + `Id` de `ds:Signature`. Errores 2076 a 2080 si el ID o el RUC no son coherentes.

### 4.4 Hash o "valor resumen"

Es el `ds:DigestValue` (base64). Guárdalo por comprobante: va en la representación impresa y en el QR. No lo confundas con `ds:SignatureValue` ("valor de la firma").

### 4.5 Certificado

X.509 v3, clave de al menos 1024 bits según el manual (algunas fuentes piden 2048, **SIN VERIFICAR**; usa 2048), RUC en el campo OU del Subject, registrado en SOL, vigente y no revocado. Beta no exige certificado registrado. Un documento alterado se rechaza con 2335.

---

## 5. Servicio SOAP

### 5.1 Endpoints

| Ambiente | URL |
|---|---|
| **Beta** | `https://e-beta.sunat.gob.pe/ol-ti-itcpfegem-beta/billService` (WSDL con `?wsdl`) |
| Producción | `https://e-factura.sunat.gob.pe/ol-ti-itcpfegem/billService` |
| Homologación | `https://www.sunat.gob.pe/ol-ti-itcpgem-sqa/billService` |
| Consulta de CDR (solo producción) | `https://e-factura.sunat.gob.pe/ol-it-wsconscpegem/billConsultService` |

| Operación | Uso | Respuesta |
|---|---|---|
| `sendBill` | Factura, boleta, NC, ND (síncrono) | `applicationResponse`: ZIP del CDR en base64 |
| `sendSummary` | RA y RC (asíncrono) | `ticket` |
| `getStatus` | Estado de un ticket | `statusCode` y `content` |

`getStatusCdr` (en `billConsultService`) recibe `rucComprobante`, `tipoComprobante`, `serieComprobante`, `numeroComprobante`.

### 5.2 Autenticación

WS-Security `UsernameToken` en texto. `Username` = RUC concatenado con el usuario SOL, sin separador.

- Beta: `Username` `20000000001MODDATOS`, `Password` `moddatos`. El manual escribe la clave en mayúsculas en un punto y en minúsculas en los ejemplos; usa minúsculas.
- En producción: usuario SOL **secundario** con el perfil de envío de comprobantes.

### 5.3 Sobres de ejemplo

`sendBill`:

```xml
<soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/"
                  xmlns:ser="http://service.sunat.gob.pe"
                  xmlns:wsse="http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd">
  <soapenv:Header>
    <wsse:Security>
      <wsse:UsernameToken>
        <wsse:Username>20000000001MODDATOS</wsse:Username>
        <wsse:Password>moddatos</wsse:Password>
      </wsse:UsernameToken>
    </wsse:Security>
  </soapenv:Header>
  <soapenv:Body>
    <ser:sendBill>
      <fileName>20000000001-01-F001-1.zip</fileName>
      <contentFile>UEsDBBQAAAAI...</contentFile>
    </ser:sendBill>
  </soapenv:Body>
</soapenv:Envelope>
```

`sendSummary` (mismo sobre, cambia el cuerpo):

```xml
<ser:sendSummary>
  <fileName>20000000001-RC-20261203-1.zip</fileName>
  <contentFile>UEsDBBQAAAAI...</contentFile>
</ser:sendSummary>
```

`getStatus`:

```xml
<ser:getStatus><ticket>1234567890123</ticket></ser:getStatus>
```

Respuesta de `getStatus` (forma general):

```xml
<ns2:getStatusResponse xmlns:ns2="http://service.sunat.gob.pe">
  <status>
    <content>UEsDBBQAAAAI...</content>
    <statusCode>0</statusCode>
  </status>
</ns2:getStatusResponse>
```

- `Content-Type: text/xml; charset=utf-8`. El valor de `SOAPAction` (por ejemplo `urn:sendBill`) está **SIN VERIFICAR**: tómalo del WSDL.
- El manual muestra adjuntos `cid:`; el base64 en línea es la práctica habitual.

### 5.4 Nombres de archivo

| Tipo | Nombre (XML y ZIP) | Ejemplo |
|---|---|---|
| Comprobante | `RUC-TT-SERIE-NUMERO` | `20000000001-01-F001-1` |
| Comunicación de baja | `RUC-RA-YYYYMMDD-N` | `20000000001-RA-20261204-1` |
| Resumen diario | `RUC-RC-YYYYMMDD-N` | `20000000001-RC-20261203-1` |

- Número de 1 a 8 dígitos (admite ceros a la izquierda); correlativo de RA/RC de 1 a 5.
- El nombre debe coincidir con el contenido (RUC, tipo, serie, número).
- La fecha del nombre RC: el manual se contradice (generación del resumen o emisión de las boletas). La guía de resumen dice fecha de emisión de los comprobantes; Greenter usa la fecha de generación (**SIN VERIFICAR**). **Recomendación:** hazlo explícito en el código y confírmalo con el anexo vigente.
- El ZIP lleva un solo XML. El manual menciona una carpeta vacía `dummy`; en la práctica se envía solo el XML (**SIN VERIFICAR** oficialmente).
- Codificación: el manual pide ISO-8859-1; en la práctica se usa UTF-8 (**SIN VERIFICAR** oficialmente).

### 5.5 CDR

- ZIP que contiene `R-<nombre enviado>.xml`.
- Es un `ApplicationResponse` UBL 2.0 firmado por SUNAT.
- `cac:DocumentResponse/cac:Response`: `ReferenceID`, `ResponseCode`, `Description`.
- `cbc:Note`: observaciones con formato "código - descripción".
- `ResponseCode` = `0` es aceptado; otro valor es el código de rechazo.
- Guarda el ZIP tal como llega.
- Al leer el ZIP: limita el tamaño descomprimido, ignora carpetas y analiza el XML con `DtdProcessing.Prohibit`.

### 5.6 Rangos de códigos

| Rango | Significado | Efecto |
|---|---|---|
| 0100 a 0999 | Excepciones de SUNAT | SOAP Fault; el documento no se considera informado |
| 1000 a 1999 | Excepciones atribuibles al contribuyente | SOAP Fault; no informado |
| 2000 a 3999 | Rechazo | CDR rechazado |
| 4000 o más | Observaciones | Aceptado con observaciones |

SOAP Fault de ejemplo:

```xml
<soap-env:Fault>
  <faultcode>soap-env:Server.0835</faultcode>
  <faultstring>...</faultstring>
</soap-env:Fault>
```

El `faultcode` puede ser `soap-env:Server` o `soap-env:Client`. Extrae el código numérico del sufijo de `faultcode` o, si no está, de `faultstring`.

### 5.7 Estados de `getStatus`

| `statusCode` | Significado | `content` |
|---|---|---|
| 0 | Procesado correctamente | CDR |
| 98 | En proceso | Vacío; vuelve a consultar |
| 99 | Procesado con errores | CDR |

Errores asociados: 0126 (el ticket no te pertenece), 0127 (el ticket no existe).

### 5.8 Códigos frecuentes

Fuente secundaria (Nubefact); contrástalos con el listado oficial.

| Código | Significado |
|---|---|
| 0100 | El sistema no puede responder |
| 0101 a 0106 | Cabecera de seguridad, usuario o clave |
| 0109 | Servicio de autenticación no disponible |
| 0111 / 0112 / 0113 | Sin perfil de envío / no es usuario secundario / no afiliado |
| 0130 a 0138 | No se pudo obtener ticket o errores internos |
| 0151 / 0155 / 0156 | Nombre de ZIP incorrecto / ZIP vacío / ZIP corrupto |
| 0152 / 0153 | Archivo enviado por el método equivocado |
| 0154 | El RUC del archivo no corresponde al usuario |
| 0159 / 0160 / 0161 | Nombre de XML incorrecto / XML vacío / XML distinto del ZIP |
| 0306 | No se puede leer el XML |
| 1032 | Comprobante ya informado y anulado o rechazado |
| 1033 | Ya registrado con otros datos |
| 1034 a 1036 | El nombre no coincide con el contenido |
| 2010 | Contribuyente no activo |
| 2017 | El documento del receptor debe ser RUC |
| 2108 / 2329 | Fuera del plazo / fecha de emisión fuera del límite |
| 2223 / 2324 | Archivo ya presentado |
| 2335 | Documento alterado |
| 2987 / 2989 | Ya informado y anulado / documento referido no informado |
| 3205 / 3206 | Falta el tipo de operación / no está en el catálogo 51 |
| 4000 | Documento ya presentado anteriormente |

---

## 6. Reglas de negocio

### 6.1 Plazos vigentes hasta el 2026-12-31

| Caso | Plazo |
|---|---|
| Factura y notas vinculadas | Día de emisión o hasta 3 días calendario desde el día siguiente |
| Boleta (individual o en resumen) | Hasta el 7.° día calendario (una fuente secundaria limita `sendBill` individual a 5 días, **SIN VERIFICAR**) |
| Baja de factura (RA) | Hasta el 7.° día calendario desde el día siguiente de recibido el CDR aceptado |
| Baja de boleta y sus notas (RC, estado 3) | 7 días desde el día siguiente de la generación si no fue informada, o desde el día siguiente del CDR aceptado del resumen si ya lo fue |

La página de orientación de SUNAT menciona también 7 días para factura en otra sección: es una contradicción. Usa 3.

### 6.2 Cambios desde el 2027-01-01 (RS 000048-2026, postergada por RS 000143-2026)

- Factura, documentos autorizados, recibos de servicios públicos y notas: día de emisión o máximo 3 días calendario desde el día siguiente.
- RA: hasta el 7.° día calendario desde el día siguiente de la **generación** del documento (ya no desde el CDR). Una RA puede incluir varios documentos generados el mismo día.
- Baja de boleta por RC: 7.° día desde el día siguiente de la generación, haya sido informada o no.
- Lotes de hasta 1000 XML.
- Nuevas validaciones: entre otras, código de producto SUNAT obligatorio (3496), nombres de archivo (0151, 0159), contratos de colaboración (3497 a 3502) y controles sobre RA, NC, ND y RC.

**Recomendación:** parametriza los plazos por fecha de emisión y prevé el campo de código de producto SUNAT en el DTO de ítems.

### 6.3 Comunicación de baja o resumen diario

| Documento | Cómo se anula |
|---|---|
| Factura y notas de factura | Comunicación de baja (RA), `sendSummary` |
| Boleta y notas de boleta | Resumen diario con estado `3`, `sendSummary` |

- Anular no es corregir: si el comprobante ya se entregó, normalmente corresponde nota de crédito.
- Estados 2 y 3 del resumen requieren que el documento se haya informado antes según el anexo de 2019; la norma también permite anular boletas no informadas (**SIN VERIFICAR** la secuencia exacta; **recomendación**: adiciona con 1, espera el CDR y luego anula con 3).

### 6.4 Boleta: individual o resumen

- Puedes enviarla individualmente con `sendBill` (CDR inmediato) o agrupada en resumen diario.
- Resumen: bloques de hasta 500 líneas, cada uno con nuevo correlativo; los envíos se complementan, no se reemplazan; todos los documentos de un resumen tienen la misma fecha de emisión.
- No informes la misma boleta por los dos caminos como "adicionar".
- **Recomendación:** envío individual por defecto y resumen para bajas y para tenants que lo prefieran.

### 6.5 Identificación del cliente

- Factura: requiere RUC (`schemeID="6"`), salvo operaciones especiales como exportación.
- Boleta: tipo y número de documento (y nombre) obligatorios si el importe total **supera S/ 700.00** o si el cliente lo pide. También para sustentar gasto deducible (DNI o RUC) y otros casos especiales.
- Cómo llenar el XML de una boleta anónima: **SIN VERIFICAR** (ver 3.7).

### 6.6 Series y numeración

- Serie de 4 caracteres alfanuméricos: factura `F` + 3; boleta `B` + 3; notas `F` o `B` según el documento que modifican.
- Correlativo de 1 a 99999999.
- La numeración es independiente por tipo de documento y serie.
- **Factura o nota rechazada: el número queda consumido.** Emite la corrección con un número nuevo.
- RA o RC rechazados: no se registra nada; puedes reenviar, incluso con el mismo nombre.
- Ante una excepción (SOAP Fault) el documento no quedó informado: corrige y reenvía con el mismo número.

---

## 7. Representación impresa y código QR

### 7.1 Cadena del QR

Campos separados por `|`, en este orden:

```
RUC|TIPO DE DOCUMENTO|SERIE|NÚMERO|MONTO TOTAL IGV|MONTO TOTAL DEL COMPROBANTE|FECHA DE EMISIÓN|TIPO DE DOCUMENTO ADQUIRENTE|NÚMERO DE DOCUMENTO ADQUIRENTE|VALOR RESUMEN
```

Ejemplo para la factura de 3.6:

```
20000000001|01|F001|1|22.58|148.00|2026-12-03|6|20123456786|<DigestValue>
```

- Mismo formato que en el XML (fecha `yyyy-MM-dd`, punto decimal).
- Los campos de adquirente van "en la medida que exista": si falta, deja el campo vacío.
- El valor resumen puede imprimirse fuera del QR.
- El `|` final se exige de forma explícita para PDF417; en el QR está **SIN VERIFICAR**.

### 7.2 Características del símbolo

- QR Code 2005 (ISO/IEC 18004:2006), no Micro QR.
- Corrección de errores nivel **Q**.
- Módulo mínimo 0.190 mm; UTF-8; color negro.
- En la parte inferior; máximo 6 x 6 cm incluyendo la zona de silencio de al menos 1 mm.

### 7.3 Contenido mínimo impreso

- Datos del emisor; rótulo "RUC" y número.
- Nombre del tipo de comprobante (no el código), serie y número, fecha.
- Datos del adquirente cuando correspondan.
- Detalle (en boleta puedes omitir la unidad si es NIU o ZZ y la cantidad si es 1).
- Símbolo de moneda.
- Op. gravada, exonerada, inafecta, gratuita; IGV, ISC, ICBPER; otros cargos y descuentos; IMPORTE TOTAL.
- Leyendas (monto en letras, gratuitas).
- "Representación impresa de la factura electrónica" (o del documento que sea).
- En NC y ND: documento modificado y motivo.
- QR y valor resumen.

---

## 8. Beta, transporte y reintentos

### 8.1 Qué se sabe de Beta

- El manual indica que Beta solo prueba la estructura de los XML.
- No exige certificado registrado en SUNAT.
- Solo está documentado `getStatusCdr` en producción: no cuentes con él en Beta.
- **SIN VERIFICAR:** si valida RUC del receptor, estado del contribuyente, duplicados o plazos; frecuencia de errores HTTP 401 o 500 y timeouts; tiempos de los tickets. No hay documentación oficial de las intermitencias.
- Un CDR aceptado en Beta **no garantiza** la aceptación en producción.
- El usuario de Beta es compartido por todos: **recomendación**, usa series y correlativos poco comunes para evitar choques con envíos de terceros (**SIN VERIFICAR** que Beta controle duplicados).

### 8.2 Política de reintentos (recomendación)

| Situación | Acción |
|---|---|
| Error de red, timeout, HTTP 5xx sin Fault | Resultado **desconocido**. Reenvía exactamente el mismo XML firmado, con backoff |
| 0100, 0109, 0130 a 0138, 0200 | Reintentar con backoff exponencial y jitter |
| `getStatus` 98 | Volver a consultar con el mismo ticket; no reenviar |
| 0101 a 0113, 0154 | No reintentar: corregir credenciales o configuración |
| 0151 a 0161, 0306, resto de 1000 a 1999 | Corregir y reenviar con el mismo número |
| 1032, 1033, 4000 y "ya presentado" | No reenviar a ciegas: conciliar el estado |
| 2000 a 3999 | Terminal. No reenviar el mismo número de factura o nota |
| 4000 o más en un CDR aceptado | Aceptado; registra las observaciones |
| Timeout en `sendSummary` | Puede existir un ticket que no recibiste. Reenvía el mismo archivo y trata 2223 / 2324 como estado a conciliar |

Reglas de implementación:

1. Persiste el XML firmado **antes** de enviar; nunca lo regeneres ni lo refirmes al reintentar.
2. Guarda el ticket apenas lo recibas.
3. No pongas reintentos automáticos de Polly sobre `sendBill`/`sendSummary` sin pasar por esta clasificación.
4. Separa estados: pendiente, enviado sin respuesta, aceptado, aceptado con observaciones, rechazado, anulado.
5. No registres en logs el sobre completo (contiene la clave SOL).

---

## Fuentes

### Oficiales SUNAT

- Manual del programador: https://cpe.sunat.gob.pe/sites/default/files/inline-files/manual_programador%20%281%29.pdf
- Guía XML factura 2.1: https://cpe.sunat.gob.pe/sites/default/files/inline-files/guia%2Bxml%2Bfactura%2Bversion%202-1%2B1%2B0%20%282%29_0%20%282%29.pdf
- Guía XML nota de débito 2.1: https://cpe.sunat.gob.pe/sites/default/files/inline-files/guia%2Bxml%2Bnota%20de%20d%C3%A9bito%2Bversion%202-1%2B1%2B0_0_0%20%282%29.pdf
- Guía de resumen diario: https://cpe.sunat.gob.pe/sites/default/files/inline-files/GUIA_Resumen_de_Boletas_11-01-2018%20%282%29_2_0%20%281%29_0.pdf
- Anexos de resoluciones:
  - https://www.sunat.gob.pe/legislacion/superin/2022/anexo-123-2022.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2017/anexoE-245-2017.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2023/anexo-000005-2023.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2019/anexoVII-114-2019.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2019/anexoV-114-2019.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2019/anexoII-114-2019.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2019/anexoVI-114-2019.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2019/anexo-244-2019.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2019/anexos-150-2019.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2018/anexoC-113-2018.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2021/anexo-165-2021.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2021/anexo-026-2021.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2024/anexo1-000240-2024.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2026/000048-2026.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2026/anexo-000048-2026.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2026/000143-2026.pdf
  - https://www.sunat.gob.pe/legislacion/superin/2026/anexo-000108-2026.pdf
- Informe de oficio: https://www.sunat.gob.pe/legislacion/oficios/2025/informe-oficios/i000057-2025-7T0000.pdf
- Orientación (plazos): https://orientacion.sunat.gob.pe/3529-operatividad
- IGV reducido: https://emprender.sunat.gob.pe/principales-impuestos/imp-general-las-ventas-igv/reduccion-igv-para-restaurantes-hoteles
- Boleta (solo visto como extracto de buscador; la página responde 403): https://cpe.sunat.gob.pe/tipos_de_comprobantes/boleta

La numeración de las URL de anexos se anota tal como se consultaron.

### Estándares

- https://docs.oasis-open.org/ubl/os-UBL-2.1/xsd/maindoc/UBL-Invoice-2.1.xsd
- https://docs.oasis-open.org/ubl/os-UBL-2.1/xsd/maindoc/UBL-CreditNote-2.1.xsd
- https://docs.oasis-open.org/ubl/os-UBL-2.1/xsd/maindoc/UBL-DebitNote-2.1.xsd

### Open source y secundarias

- https://raw.githubusercontent.com/thegreenter/xml/master/src/Xml/Templates/ (plantillas invoice2.1, notacr2.1, notadb2.1, voided, summary y parciales)
- https://github.com/thegreenter/xmldsig y https://github.com/thegreenter/xmldsig/pull/13
- https://raw.githubusercontent.com/thegreenter/ws/master/src/Ws/Services/ (SunatEndpoints.php, ExtService.php, BillSender.php)
- https://raw.githubusercontent.com/thegreenter/demo/master/examples/factura-gratuita.php
- https://raw.githubusercontent.com/thegreenter/demo/master/examples/boleta.php
- https://www.nubefact.com/codigos-error-sunat
- https://www.nubefact.com/blog/actualizaciones-sunat/sunat-aplaza-algunas-reglas-de-validacion-para-comprobantes-electronicos-hasta-el-1-de-enero-de-2027
- https://gosocket.net/centro-de-recursos/la-sunat-actualiza-las-reglas-de-validacion-de-los-cpe-10-de-febrero-2026/

**Nota sobre los ejemplos:** los XML y sobres de este documento fueron armados a mano a partir de las fuentes. **No** se validaron contra los XSD ni se enviaron a Beta (**SIN VERIFICAR**).

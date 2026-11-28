/** Exactly three fictional records. Patterned on IMPORT_ORDER.xlsx statistics/field codes; not actual source rows.
 * ACI is an illustrative 19-digit TEXT identifier matching the observed length of the source workbook ACI column. IDs are fabricated and are not authoritative source numbers; spreadsheet numeric precision may have been lost.
 * currency=1 is a raw SOURCE CODE, NOT an ISO currency designation. exchangeRate=0 means no applicable rate supplied.
 */
export const demoShipments=[
  {
    "acid": "4158478851991234001",
    "importerName": "شركة بورسعيد للتجارة العامة (بيانات اختبار)",
    "commercialRegister": "SIM-CR-096041",
    "quotaCode": "SIM-Q-76041",
    "declarationNumber": "SIM-DEC-07308",
    "declarationDate": "2026-06-18",
    "manifestNumber": "SIM-MAN-826312972",
    "billNumber": "SIM-BL-M926312972",
    "deliveryOrder": "SIM-DLVR-07894-2026",
    "loadingCountry": "CN",
    "loadingPort": "Ningbo",
    "dischargePort": "Port Said",
    "shippingDate": "2026-05-21",
    "dischargeDate": "2026-06-15",
    "commodity": "أدوات منزلية",
    "workstation": "PSFZ006",
    "customsFee": 32000,
    "declaredValue": 2512400,
    "categoryCode": "6",
    "declarationTypeCode": "2",
    "invoiceCurrencyCode": "1",
    "containers": [
      {
        "number": "SIM-CONT-124-A",
        "description": "40FT General Purpose"
      },
      {
        "number": "SIM-CONT-124-B",
        "description": "20FT General Purpose"
      }
    ],
    "invoiceNumber": "SIM-INV-SYP7006",
    "invoiceValue": 42250,
    "currency": "1",
    "area": "المنطقة الحرة ببورسعيد (اختباري)",
    "declarant": "مقدم بيان تجريبي A",
    "status": "NOT_READY",
    "items": [
      {
        "lineNumber": 1,
        "description": "أدوات منزلية معدنية",
        "hsCode": "732393",
        "invoiceValue": 28250,
        "currency": "1",
        "exchangeRate": 0,
        "finalValue": 1680000,
        "originCountry": "CN"
      },
      {
        "lineNumber": 2,
        "description": "أدوات مائدة بلاستيكية",
        "hsCode": "392410",
        "invoiceValue": 14000,
        "currency": "1",
        "exchangeRate": 0,
        "finalValue": 832400,
        "originCountry": "CN"
      }
    ]
  },
  {
    "acid": "2300641321991235002",
    "importerName": "شركة القناة للبصريات (بيانات اختبار)",
    "commercialRegister": "SIM-CR-096587",
    "quotaCode": "SIM-Q-76587",
    "declarationNumber": "SIM-DEC-08135",
    "declarationDate": "2026-09-03",
    "manifestNumber": "SIM-MAN-947601277",
    "billNumber": "SIM-BL-947601277",
    "deliveryOrder": "SIM-DO-280-2026",
    "loadingCountry": "AE",
    "loadingPort": "Jebel Ali",
    "dischargePort": "Port Said",
    "shippingDate": "2026-08-20",
    "dischargeDate": "2026-09-01",
    "commodity": "نظارات ولوازمها",
    "workstation": "PSFZ005",
    "customsFee": 28000,
    "declaredValue": 6480000,
    "categoryCode": "6",
    "declarationTypeCode": "2",
    "invoiceCurrencyCode": "1",
    "containers": [
      {
        "number": "SIM-CONT-125-A",
        "description": "20FT General Purpose"
      }
    ],
    "invoiceNumber": "SIM-INV-GLD390226",
    "invoiceValue": 127500,
    "currency": "1",
    "area": "المنطقة الحرة ببورسعيد (اختباري)",
    "declarant": "مقدم بيان تجريبي B",
    "status": "UNDER_REVIEW",
    "items": [
      {
        "lineNumber": 1,
        "description": "نظارات شمسية",
        "hsCode": "900410",
        "invoiceValue": 75500,
        "currency": "1",
        "exchangeRate": 0,
        "finalValue": 3840000,
        "originCountry": "CN"
      },
      {
        "lineNumber": 2,
        "description": "إطارات ولوازم نظارات",
        "hsCode": "900319",
        "invoiceValue": 52000,
        "currency": "1",
        "exchangeRate": 0,
        "finalValue": 2640000,
        "originCountry": "CN"
      }
    ]
  },
  {
    "acid": "4406798181991236003",
    "importerName": "شركة المتوسط للمواد الغذائية (بيانات اختبار)",
    "commercialRegister": "SIM-CR-090187",
    "quotaCode": "SIM-Q-70187",
    "declarationNumber": "SIM-DEC-06387",
    "declarationDate": "2026-05-23",
    "manifestNumber": "SIM-MAN-DXB81766",
    "billNumber": "SIM-BL-DXB81766",
    "deliveryOrder": "SIM-DO-9618",
    "loadingCountry": "AE",
    "loadingPort": "Jebel Ali",
    "dischargePort": "Port Said",
    "shippingDate": "2026-05-11",
    "dischargeDate": "2026-05-21",
    "commodity": "مواد غذائية (مكرونة)",
    "workstation": "PSFZ005",
    "customsFee": 3500,
    "declaredValue": 1081600,
    "categoryCode": "1",
    "declarationTypeCode": "1",
    "invoiceCurrencyCode": "1",
    "containers": [
      {
        "number": "SIM-CONT-126-A",
        "description": "20FT General Purpose"
      }
    ],
    "invoiceNumber": "SIM-INV-DXB81679",
    "invoiceValue": 20800,
    "currency": "1",
    "area": "المنطقة الحرة ببورسعيد (اختباري)",
    "declarant": "مقدم بيان تجريبي C",
    "status": "READY_FOR_DEDUCTION",
    "items": [
      {
        "lineNumber": 1,
        "description": "مكرونة جافة معبأة",
        "hsCode": "190219",
        "invoiceValue": 20800,
        "currency": "1",
        "exchangeRate": 0,
        "finalValue": 1081600,
        "originCountry": "IT"
      }
    ]
  }
];

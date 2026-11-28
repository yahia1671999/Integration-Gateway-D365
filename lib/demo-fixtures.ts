/** Synthetic fixtures modeled on the columns/categories of IMPORT_ORDER.xlsx. NOT real NAFEZA records. */
export const demoShipments = [
  {
    "acid": "124",
    "importerName": "شركة دلتا للأدوات المنزلية (تجريبي)",
    "commercialRegister": "SIM-CR-260124",
    "quotaCode": "SIM-Q-260124",
    "declarationNumber": "SIM-DEC-260124",
    "declarationDate": "2026-10-08",
    "manifestNumber": "SIM-MAN-260124",
    "billNumber": "SIM-BL-260124",
    "deliveryOrder": "SIM-DO-260124",
    "loadingCountry": "CN",
    "loadingPort": "Ningbo",
    "dischargePort": "Port Said",
    "shippingDate": "2026-09-19",
    "dischargeDate": "2026-10-06",
    "commodity": "أدوات منزلية وأطقم مائدة",
    "workstation": "PSFZ-TEST-01",
    "customsFee": 4750,
    "declaredValue": 900144,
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
    "invoiceNumber": "SIM-INV-260124",
    "invoiceValue": 18240,
    "currency": "USD",
    "area": "المنطقة الحرة العامة ببورسعيد",
    "declarant": "مخلص جمركي تجريبي 01",
    "status": "NOT_READY",
    "items": [
      {
        "lineNumber": 1,
        "description": "أدوات مطبخ من الستانلس ستيل",
        "hsCode": "732393",
        "invoiceValue": 11240,
        "currency": "USD",
        "exchangeRate": 49.35,
        "finalValue": 554694,
        "originCountry": "CN"
      },
      {
        "lineNumber": 2,
        "description": "أطقم مائدة بلاستيكية",
        "hsCode": "392410",
        "invoiceValue": 7000,
        "currency": "USD",
        "exchangeRate": 49.35,
        "finalValue": 345450,
        "originCountry": "CN"
      }
    ]
  },
  {
    "acid": "125",
    "importerName": "شركة النور للنظارات والعدسات (تجريبي)",
    "commercialRegister": "SIM-CR-260125",
    "quotaCode": "SIM-Q-260125",
    "declarationNumber": "SIM-DEC-260125",
    "declarationDate": "2026-10-23",
    "manifestNumber": "SIM-MAN-260125",
    "billNumber": "SIM-BL-260125",
    "deliveryOrder": "SIM-DO-260125",
    "loadingCountry": "AE",
    "loadingPort": "Jebel Ali",
    "dischargePort": "Port Said",
    "shippingDate": "2026-10-12",
    "dischargeDate": "2026-10-21",
    "commodity": "نظارات شمسية وإطارات نظارات",
    "workstation": "PSFZ-TEST-02",
    "customsFee": 6200,
    "declaredValue": 3556800,
    "containers": [
      {
        "number": "SIM-CONT-125-A",
        "description": "20FT General Purpose"
      }
    ],
    "invoiceNumber": "SIM-INV-260125",
    "invoiceValue": 72000,
    "currency": "USD",
    "area": "المنطقة الحرة العامة ببورسعيد",
    "declarant": "مخلص جمركي تجريبي 02",
    "status": "UNDER_REVIEW",
    "items": [
      {
        "lineNumber": 1,
        "description": "نظارات شمسية",
        "hsCode": "900410",
        "invoiceValue": 42000,
        "currency": "USD",
        "exchangeRate": 49.4,
        "finalValue": 2074800,
        "originCountry": "CN"
      },
      {
        "lineNumber": 2,
        "description": "إطارات نظارات معدنية",
        "hsCode": "900319",
        "invoiceValue": 30000,
        "currency": "USD",
        "exchangeRate": 49.4,
        "finalValue": 1482000,
        "originCountry": "CN"
      }
    ]
  },
  {
    "acid": "126",
    "importerName": "شركة المتوسط للمواد الغذائية (تجريبي)",
    "commercialRegister": "SIM-CR-260126",
    "quotaCode": "SIM-Q-260126",
    "declarationNumber": "SIM-DEC-260126",
    "declarationDate": "2026-11-11",
    "manifestNumber": "SIM-MAN-260126",
    "billNumber": "SIM-BL-260126",
    "deliveryOrder": "SIM-DO-260126",
    "loadingCountry": "IT",
    "loadingPort": "Genoa",
    "dischargePort": "Port Said",
    "shippingDate": "2026-10-29",
    "dischargeDate": "2026-11-09",
    "commodity": "مكرونة جافة معبأة",
    "workstation": "PSFZ-TEST-03",
    "customsFee": 2950,
    "declaredValue": 616875,
    "containers": [
      {
        "number": "SIM-CONT-126-A",
        "description": "20FT General Purpose"
      }
    ],
    "invoiceNumber": "SIM-INV-260126",
    "invoiceValue": 12500,
    "currency": "USD",
    "area": "المنطقة الحرة العامة ببورسعيد",
    "declarant": "مخلص جمركي تجريبي 03",
    "status": "READY_FOR_DEDUCTION",
    "items": [
      {
        "lineNumber": 1,
        "description": "مكرونة غير مطهية بدون بيض",
        "hsCode": "190219",
        "invoiceValue": 12500,
        "currency": "USD",
        "exchangeRate": 49.35,
        "finalValue": 616875,
        "originCountry": "IT"
      }
    ]
  }
];

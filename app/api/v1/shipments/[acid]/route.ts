import {NextResponse} from "next/server";
import {demoShipments} from "../../../../../lib/demo-fixtures";

/** Simulation only: these three ACID identifiers are NOT live NAFEZA identifiers. */
export async function GET(_request:Request,{params}:{params:Promise<{acid:string}>}){
  const {acid}=await params;
  if(!/^\d{19}$/.test(acid))return NextResponse.json({success:false,error:"INVALID_ACID_FORMAT",message:"Simulation ACID must contain exactly 19 digits",acid},{status:400});
  const shipment=demoShipments.find(x=>x.acid===acid);
  if(!shipment)return NextResponse.json({success:false,error:"ACID_NOT_FOUND",acid},{status:404});
  return NextResponse.json({
    success:true,source:"DEMO_FIXTURE",acid:shipment.acid,
    importerName:shipment.importerName,commercialRegister:shipment.commercialRegister,
    quotaCode:shipment.quotaCode,declarationNumber:shipment.declarationNumber,declarationDate:shipment.declarationDate,
    manifestNumber:shipment.manifestNumber,billNumber:shipment.billNumber,deliveryOrder:shipment.deliveryOrder,
    commodity:shipment.commodity,workstation:shipment.workstation,
    loadingCountry:shipment.loadingCountry,loadingPort:shipment.loadingPort,dischargePort:shipment.dischargePort,
    shippingDate:shipment.shippingDate,dischargeDate:shipment.dischargeDate,
    containers:shipment.containers,containerCount:shipment.containers.length,
    invoices:[{number:shipment.invoiceNumber,value:shipment.invoiceValue,currency:shipment.currency}],
    area:shipment.area,declarant:shipment.declarant,customsFee:shipment.customsFee,declaredValue:shipment.declaredValue,
    declarationStatus:shipment.status,deductionEnabled:shipment.status==="READY_FOR_DEDUCTION",
    items:shipment.items
  });
}

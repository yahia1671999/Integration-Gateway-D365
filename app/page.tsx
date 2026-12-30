"use client";
import {useEffect,useState} from "react";
import * as XLSX from "xlsx";
type Item={itemCategory?:number|null;serviceFees?:number|null;lineNumber:number;description:string;hsCode:string;invoiceValue:number;currency:string;exchangeRate:number;finalValue:number;originCountry:string};
type ReleaseProcedure={holdReference:string;holdReason:string;heldAt:string;decisionReference?:string;decision?:string;completedAt?:string;customsResumeReference?:string;customsResumedAt?:string};
type Bill={billType?:string|null;number:string;manifestNumber?:string|null;deliveryOrder?:string|null;loadingCountry?:string|null;loadingPort?:string|null;dischargePort?:string|null;shippingDate?:string|null;dischargeDate?:string|null};
type Invoice={number:string;value:number;currency:string;billNumber?:string|null};
type Sh={consignee?:string;notify?:string;bills?:Bill[];billCount?:number;declarationYear?:number|null;declarationPart2?:string|null;declarationPart3?:string|null;declarationPart4?:string|null;declarationPart5?:string|null;declarationPart6?:string|null;preliminaryNumber?:string|null;customsAcceptedValue?:number;deductionApprovalMessageId?:string|null;deductionApprovedAt?:string|null;invoices?:Invoice[];date46?:string|null;usdExchangeRateDate46?:number|null;reason?:string|null;releaseProcedure?:ReleaseProcedure|null;acid:string;importerName:string;commercialRegister:string;taxRegistrationNumber?:string;manifestNumber:string;billNumber:string;loadingCountry:string;loadingPort:string;dischargePort:string;shippingDate:string;dischargeDate:string;containers:{number:string;description:string;billNumber?:string|null}[];invoiceNumber:string;invoiceValue:number;currency:string;declarationNumber:string;area:string;declarant:string;status:string;items:Item[];quotaCode?:string;declarationDate?:string;deliveryOrder?:string;commodity?:string;workstation?:string;customsFee?:number;declaredValue?:number};
function billRows(s:Sh):Bill[]{return s.bills??(s.billNumber?[{number:s.billNumber,manifestNumber:s.manifestNumber,deliveryOrder:s.deliveryOrder,loadingCountry:s.loadingCountry,loadingPort:s.loadingPort,dischargePort:s.dischargePort,shippingDate:s.shippingDate,dischargeDate:s.dischargeDate}]:[])}
function invoiceRows(s:Sh):Invoice[]{return s.invoices??(s.invoiceNumber?[{number:s.invoiceNumber,value:s.invoiceValue,currency:s.currency}]:[])}
type QuotaTotal={quotaCode:string;currency:string;totalDeductedAmount:number};
type Event={time:string;acid:string;action:string;status:string};
type D365Check={status:"verified"|"failed"|"not_configured";error?:string};
type ConnectionCheck={state:"idle"|"checking"|"passed"|"failed";gateway:boolean;mock:boolean;detail:string;d365?:D365Check;correlation?:string;checkedAt?:string};
const initialConnection:ConnectionCheck={state:"idle",gateway:false,mock:false,detail:"لم يتم التحقق من المفتاح بعد"};
const gatewayKeyStorageName="nafeza-gateway:local-api-key";

function localGatewayStorage():Storage|undefined {
  if(typeof window==="undefined"||!["localhost","127.0.0.1","[::1]"].includes(window.location.hostname))return;
  try{return window.localStorage;}catch{return;}
}

function dynamicsStatus(result?:D365Check):string {
 if(result?.status==="verified")return "تم التحقق من اتصال Dynamics";
 if(result?.status==="failed")return "فشل اختبار Dynamics";
 if(result?.status==="not_configured")return "اختبار Dynamics غير مهيأ";
 return "لم يُختبر بعد";
}
function normalizeAci(value:string):string {
 return value.replace(/[\s\u061c\u200b-\u200f\u202a-\u202e\u2060-\u2069\ufeff]/g,"")
  .replace(/[٠-٩]/g,c=>String(c.charCodeAt(0)-0x660))
  .replace(/[۰-۹]/g,c=>String(c.charCodeAt(0)-0x6f0));
}
function validAci(value:string):boolean {return /^[0-9]+$/.test(value);}
function integrationError(code:string,status:number):string {
 const labels:Record<string,string>={
  INVALID_ACID_FORMAT:"رقم ACI غير صالح",
  ACID_NOT_FOUND:"رقم ACI غير موجود في مصدر البيانات",
  NAFEZA_ACI_NOT_FOUND:"رقم الاختبار غير موجود داخل محاكي نافذة",
  NAFEZA_UPSTREAM_401:"مفتاح نافذة في إعدادات Gateway غير مطابق لمفتاح المحاكي",
  NAFEZA_UPSTREAM_403:"محاكي نافذة رفض صلاحية الاتصال",
  NAFEZA_PAYLOAD_MAPPING_REQUIRED:"استجابة نافذة لا تطابق عقد بيانات الشحنة",
  NAFEZA_CONNECTOR_NOT_CONFIGURED:"إعدادات اتصال Gateway بنافذة غير مكتملة",
  EXTERNAL_SOURCE_UNAVAILABLE:"محاكي نافذة غير متاح؛ تحقق من تشغيل Port 5090",
  EXTERNAL_SOURCE_TIMEOUT:"انتهت مهلة الاتصال بمحاكي نافذة",
  API_KEY_NOT_CONFIGURED:"مفتاح Gateway غير مضبوط في Backend",
  MOCK_MODE_REQUIRED:"اختبار الاتصال متاح في وضع MOCK فقط"
 };
 return (labels[code]||(status===401?"مفتاح Gateway غير صحيح":code||"تعذر الاتصال"))+" (HTTP "+status+")";
}
const names:Record<string,string>={SHIPMENT_RECEIVED:"إعادة إرسال الشهادة الجمركية",UNDER_REVIEW:"تحت المراجعة",NOT_READY:"غير جاهز للتخصيم",READY_FOR_DEDUCTION:"جاهز للتخصيم",DEDUCTED:"تم التخصيم",CUSTOMS_RELEASE_HOLD:"إيقاف مؤقت من الإفراج الجمركي",FREE_ZONE_PROCEDURES_COMPLETED:"تم اتخاذ إجراءات المنطقة الحرة"};
const columns=[["dashboard","لوحة التحكم"],["shipments","الشحنات والاستعلام"],["import-quotas","الحصص الاستيرادية"],["excel","محاكي Excel"],["status","حالات الإقرار"],["release-control","الرقابة على الإفراج الجمركي"],["workflow","التكامل في الاتجاهين"],["logs","سجل العمليات"],["settings","إعدادات الربط"]] as const;
const fileList=[["Shipments","الشحنات والبوليصة والمستورد والسجل التجاري والرقم الضريبي"],["Bills","البوالص المرتبطة بالشحنة"],["Containers","الحاويات المرتبطة بالشحنة"],["Invoices","الفواتير والقيم والعملات"],["Declarations","الإقرارات والحالة والمنطقة"],["DeclarationItems","أصناف الشهادة الجمركية"]];
export default function Home(){
 const [releaseFilter,setReleaseFilter]=useState("ALL");
 const [releaseSearch,setReleaseSearch]=useState("");
 const [connection,setConnection]=useState<ConnectionCheck>(initialConnection);
 const [lookupBusy,setLookupBusy]=useState(false);
 const [d365SendBusy,setD365SendBusy]=useState(false);
 const [localKeyStorage,setLocalKeyStorage]=useState<"unavailable"|"empty"|"saved">("unavailable");
 const [tab,setTab]=useState("dashboard"),[ships,setShips]=useState<Sh[]>([]),
 [logs,setLogs]=useState<Event[]>([]),[acid,setAcid]=useState("4158478851991234001"),
 [selected,setSelected]=useState("4158478851991234001"),[msg,setMsg]=useState(""),
 [preview,setPreview]=useState<Sh[]>([]),[apiKey,setApiKey]=useState(""),
 [backendOnline,setBackendOnline]=useState(false),[backendMode,setBackendMode]=useState("SIMULATION"),
 [legalEntity,setLegalEntity]=useState("EG01"),[d365Preview,setD365Preview]=useState("");
 useEffect(()=>{
   const storage=localGatewayStorage();
   if(!storage)return;
   try{
     const saved=storage.getItem(gatewayKeyStorageName);
     if(saved)setApiKey(saved);
     setLocalKeyStorage(saved?"saved":"empty");
   }catch{setLocalKeyStorage("unavailable");}
 },[]);
 useEffect(()=>{
   let cancelled=false;
   async function boot(){
     try {
       const health=await fetch("/api/v1/health",{cache:"no-store"});
       if(!health.ok)throw Error("Health "+health.status);
       const liveState=await health.json();
       const r=await fetch("/api/v1/shipments",{cache:"no-store"});
       if(!r.ok)throw Error("Backend "+r.status);
       const data=await r.json();
       if(!cancelled){
         setShips(data.shipments||[]);setBackendOnline(true);
         setBackendMode(liveState.mode||"SIMULATION");
       }
     }catch{
       if(!cancelled){setBackendOnline(false);setMsg("خدمة .NET غير متصلة. البيانات الظاهرة للمعاينة فقط، ولا يمكن حفظ تحديثات حتى تشغيل الـBackend.")}
     }
   }
   void boot();return()=>{cancelled=true};
 },[]);
 useEffect(()=>{
   if(backendMode!=="MOCK")return;
   let stopped=false;
   let refreshing=false;
   const controller=new AbortController();
   async function updateShipments(){
     if(refreshing||document.hidden)return;
     refreshing=true;
     try{
       const response=await fetch("/api/v1/shipments",{cache:"no-store",signal:controller.signal});
       if(response.ok){
         const data=await response.json();
         if(!stopped&&Array.isArray(data.shipments))setShips(data.shipments);
       }
     }catch{}finally{refreshing=false}
   }
   const timer=window.setInterval(updateShipments,15000);
   window.addEventListener("focus",updateShipments);
   return()=>{stopped=true;controller.abort();window.clearInterval(timer);window.removeEventListener("focus",updateShipments)};
 },[backendMode]);
 useEffect(()=>{if(tab==="logs"&&backendOnline&&apiKey)void refreshLogs()},[tab,backendOnline,apiKey]);
 const [quotaTotals,setQuotaTotals]=useState<QuotaTotal[]|null>(null);
 const [quotaError,setQuotaError]=useState("");
 useEffect(()=>{
   if(tab!=="import-quotas"||backendMode!=="MOCK"||!apiKey.trim())return;
   const controller=new AbortController();
   let loading=false;
   setQuotaTotals(null);
   setQuotaError("");
   async function refreshQuotaTotals(){
     if(loading)return;
     loading=true;
     try{
       const response=await fetch("/api/v1/workflow/import-quotas",{
         headers:{"X-Gateway-Api-Key":apiKey.trim()},cache:"no-store",signal:controller.signal
       });
       const data=await response.json();
       if(!response.ok)throw Error(integrationError(data.error,response.status));
       if(!Array.isArray(data.quotas))throw Error("استجابة الحصص الاستيرادية غير صالحة");
       if(!controller.signal.aborted){setQuotaTotals(data.quotas);setQuotaError("");}
     }catch(error){
       if(!controller.signal.aborted)setQuotaError(error instanceof Error?error.message:"تعذر تحميل الحصص الاستيرادية");
     }finally{loading=false;}
   }
   void refreshQuotaTotals();
   const timer=window.setInterval(refreshQuotaTotals,15000);
   return()=>{controller.abort();window.clearInterval(timer);};
 },[tab,backendMode,apiKey]);
 const current=ships.find(s=>s.acid===selected),ready=ships.filter(s=>s.status==="READY_FOR_DEDUCTION").length,deducted=ships.filter(s=>s.status==="DEDUCTED").length;
 const held=ships.filter(s=>s.status==="CUSTOMS_RELEASE_HOLD").length,proceduresCompleted=ships.filter(s=>s.status==="FREE_ZONE_PROCEDURES_COMPLETED").length;
 const releaseRows=ships.filter(s=>s.releaseProcedure && (releaseFilter==="ALL"|| (releaseFilter==="RESUMED"?!!s.releaseProcedure.customsResumeReference:s.status===releaseFilter)) && [s.acid,s.importerName,s.commercialRegister,s.taxRegistrationNumber,s.releaseProcedure.holdReason,s.releaseProcedure.decision,s.releaseProcedure.holdReference].some(v=>String(v||"").toLowerCase().includes(releaseSearch.trim().toLowerCase())));
 function log(a:string,action:string,status="SUCCESS"){setLogs(p=>[{time:new Date().toLocaleString("ar-EG"),acid:a,action,status},...p].slice(0,200))}
 function forgetGatewayKey(){
   try{localGatewayStorage()?.removeItem(gatewayKeyStorageName);}
   catch{setMsg("تعذر مسح المفتاح من تخزين المتصفح");return;}
   setLocalKeyStorage("empty");setApiKey("");setConnection(initialConnection);setLogs([]);setD365Preview("");
 }
 function saveVerifiedGatewayKey(key:string){
   try{
     const storage=localGatewayStorage();
     if(storage){storage.setItem(gatewayKeyStorageName,key);setLocalKeyStorage("saved");}
   }catch{setMsg("تعذر حفظ المفتاح في هذا المتصفح. المفتاح متاح في الصفحة الحالية.");}
 }
 function forgetRejectedGatewayKey(key:string){
   try{
     const storage=localGatewayStorage();
     if(storage?.getItem(gatewayKeyStorageName)===key){
       storage.removeItem(gatewayKeyStorageName);setLocalKeyStorage("empty");
     }
   }catch{setLocalKeyStorage("unavailable");}
 }
 async function testConnection(){
   const probe=normalizeAci(acid);
   const secret=apiKey.trim();
   const simulation=backendOnline&&backendMode==="SIMULATION";
   if(!secret){setConnection({...initialConnection,state:"failed",detail:"أدخل مفتاح Gateway أولًا"});return;}
   if(!simulation&&!validAci(probe)){setConnection({...initialConnection,state:"failed",detail:"أدخل رقم ACI تجريبيًا صالحًا"});return;}
   setApiKey(secret);setAcid(probe);setConnection({...initialConnection,state:"checking",detail:simulation?"جاري التحقق من مفتاح Gateway...":"جاري اختبار Gateway ومصدر نافذة وDynamics..."});
   try{
     const url=simulation?"/api/v1/integration/logs?take=1":"/api/v1/integration/connection-test?acid="+encodeURIComponent(probe);
     const r=await fetch(url,
       {headers:{"X-Gateway-Api-Key":secret},cache:"no-store"});
     const d=await r.json().catch(()=>({}));
     if(r.status===401)forgetRejectedGatewayKey(secret);
     if(simulation&&r.ok&&d.success===true){
       saveVerifiedGatewayKey(secret);
       setConnection({...initialConnection,state:"passed",gateway:true,detail:"تم التحقق من مفتاح Gateway"});return;
     }
     if(d.gatewayAuthenticated===true)saveVerifiedGatewayKey(secret);
     if(r.ok&&d.gatewayAuthenticated===true){setBackendOnline(true);setBackendMode(d.mode||"MOCK");}
     const verified=r.ok&&d.success===true&&d.gatewayAuthenticated===true&&d.mockLookupVerified===true&&d.acid===probe;
     const dynamics:D365Check|undefined=d.d365;
     setConnection({state:verified&&dynamics?.status!=="failed"?"passed":"failed",gateway:d.gatewayAuthenticated===true,mock:verified,d365:dynamics,
       detail:verified?(dynamics?.status==="verified"?"نجح التحقق من Gateway وMock NAFEZA وDynamics 365":
         dynamics?.status==="failed"?"نجح اختبار Gateway ومحاكي نافذة وتعذر الاتصال بـDynamics":"تم التحقق من Gateway واستدعاء الشحنة من محاكي نافذة"):
        integrationError(d.error||(r.status===401?"":r.status===404?"مسار اختبار الاتصال غير متاح؛ حدّث Backend وأعد تشغيله":"استجابة اختبار غير متوقعة"),r.status),
       correlation:d.correlationId||r.headers.get("X-Correlation-ID")||undefined,checkedAt:d.checkedAt});
   }catch{setConnection({...initialConnection,state:"failed",detail:"تعذر الوصول إلى Gateway عبر البورتال؛ تحقق من Port 5080 و DOTNET_BACKEND_URL"});}
 }
 async function lookup(){
   const key=normalizeAci(acid);
   if(!validAci(key)){setMsg("رقم ACI يجب أن يحتوي على أرقام فقط؛ العدد المدخل بعد التنظيف: "+key.length);return;}
   if(lookupBusy)return;
   setAcid(key);setLookupBusy(true);setMsg("جاري الاستعلام عن الشحنة...");
   try{
     const r=await fetch("/api/v1/shipments/"+encodeURIComponent(key),{cache:"no-store"});
     const data=await r.json().catch(()=>({}));
     if(!r.ok){setMsg(integrationError(data.error,r.status));return;}
     if(data.success!==true||data.acid!==key||!Array.isArray(data.items)||!Array.isArray(data.containers)||!Array.isArray(data.invoices)){
       setMsg("استجابة الشحنة غير مطابقة لعقد API");return;
     }
     setBackendOnline(true);
     const invoice=data.invoices?.[0]||{};
     const shipment:Sh={...data,invoiceNumber:invoice.number??"",invoiceValue:invoice.value??0,currency:invoice.currency??"",status:data.declarationStatus};
     setShips(p=>[...p.filter(x=>x.acid!==key),shipment]);
     setSelected(key);setTab("shipments");setMsg(backendMode==="MOCK"?"تم سحب الشحنة عبر HTTP من Third-Party Mock إلى .NET Gateway":"تم جلب الشحنة من .NET API");
   }catch{setMsg("فشل الاتصال بخدمة .NET للاستعلام؛ تحقق من Port 5080");}
   finally{setLookupBusy(false);}
 }
 async function status(value:string){
   if(!current)return;
   if(!backendOnline){setMsg("خدمة .NET غير متصلة");return}
   if(backendMode!=="SIMULATION"){setMsg("في وضع MOCK تُغيَّر الحالة داخل محاكي نافذة الخارجي على Port 5090، ثم أعد الاستعلام عن ACI هنا.");return}
   if(!apiKey){setMsg("أدخل مفتاح API التجريبي من إعدادات الربط أولًا");return}
   try{
     const r=await fetch("/api/v1/simulator/status",{method:"POST",headers:{"Content-Type":"application/json","X-Gateway-Api-Key":apiKey},body:JSON.stringify({acid:current.acid,status:value})});
     const data=await r.json();
     if(!r.ok){setMsg("رفض التحديث: "+(data.error||r.status));return}
     setShips(p=>p.map(x=>x.acid===current.acid?{...x,status:value}:x));
     setMsg("تم تحديث الحالة في .NET Backend (لا يوجد تخصيم مالي)");
   }catch{setMsg("خطأ في اتصال .NET أثناء تحديث الحالة")}
 }
 async function refreshLogs(){
   try{
     const r=await fetch("/api/v1/integration/logs",{headers:{"X-Gateway-Api-Key":apiKey},cache:"no-store"});
     if(!r.ok)return;
     const data=await r.json();
     setLogs((data.logs||[]).map((x:any)=>({time:new Date(x.occurredAt).toLocaleString("ar-EG"),acid:x.acid,action:x.action,status:x.result})));
   }catch{}
 }
 function tmpl(){const b=XLSX.utils.book_new();const sheets:Record<string,object[]>={
 Shipments:ships.map(s=>({acid:s.acid,quotaCode:s.quotaCode,importerName:s.importerName,commercialRegister:s.commercialRegister,taxRegistrationNumber:s.taxRegistrationNumber||"",consignee:s.consignee||"",notify:s.notify||"",manifestNumber:s.manifestNumber,billNumber:s.billNumber,deliveryOrder:s.deliveryOrder,loadingCountry:s.loadingCountry,loadingPort:s.loadingPort,dischargePort:s.dischargePort,shippingDate:s.shippingDate,dischargeDate:s.dischargeDate,commodity:s.commodity,workstation:s.workstation})),
 Bills:ships.flatMap(s=>billRows(s).map(b=>({acid:s.acid,...b}))),
 Containers:ships.flatMap(s=>s.containers.map(c=>({acid:s.acid,...c}))),
 Invoices:ships.flatMap(s=>invoiceRows(s).map(i=>({acid:s.acid,invoiceNumber:i.number,invoiceValue:i.value,currency:i.currency,billNumber:i.billNumber??""}))),
 Declarations:ships.map(s=>({acid:s.acid,declarationNumber:s.declarationNumber,declarationYear:s.declarationYear??"",declarationPart2:s.declarationPart2??"",declarationPart3:s.declarationPart3??"",declarationPart4:s.declarationPart4??"",declarationPart5:s.declarationPart5??"",declarationPart6:s.declarationPart6??"",preliminaryNumber:s.preliminaryNumber??"",customsAcceptedValue:s.customsAcceptedValue??"",deductionApprovalMessageId:s.deductionApprovalMessageId??"",deductionApprovedAt:s.deductionApprovedAt??"",declarationDate:s.declarationDate,date46:s.date46??"",usdExchangeRateDate46:s.usdExchangeRateDate46??"",area:s.area,declarant:s.declarant,status:s.status,customsFee:s.customsFee,declaredValue:s.declaredValue})),
 DeclarationItems:ships.flatMap(s=>s.items.map(i=>({acid:s.acid,declarationNumber:s.declarationNumber,...i})))
 };Object.entries(sheets).forEach(([n,v])=>{
 const header=n==="Shipments"?["acid","quotaCode","importerName","commercialRegister","taxRegistrationNumber","consignee","notify","manifestNumber","billNumber","deliveryOrder","loadingCountry","loadingPort","dischargePort","shippingDate","dischargeDate","commodity","workstation"]:n==="Bills"?["acid","number","manifestNumber","billType","deliveryOrder","loadingCountry","loadingPort","dischargePort","shippingDate","dischargeDate"]:undefined;
 const ws=XLSX.utils.json_to_sheet(v,header?{header}:{});
 XLSX.utils.book_append_sheet(b,ws,n);
 });XLSX.writeFile(b,"NAFEZA_Three_Synthetic_Shipments.xlsx")}
 async function upload(file:File){try{const w=XLSX.read(await file.arrayBuffer(),{type:"array"});const rows=(n:string):Record<string,any>[]=>w.Sheets[n]?XLSX.utils.sheet_to_json(w.Sheets[n],{defval:"",raw:false}):[];const ss=rows("Shipments"),cc=rows("Containers"),bb=rows("Bills"),ii=rows("Invoices"),dd=rows("Declarations"),jj=rows("DeclarationItems");if(!ss.length)throw Error("يجب وجود ورقة Shipments");const parsed:Sh[]=ss.map(r=>{const a=normalizeAci(String(r.acid||r.ACID||"")),invoiceData=ii.filter(x=>normalizeAci(String(x.acid))===a),dec=dd.find(x=>String(x.acid)===a);const invoices:Invoice[]=invoiceData.length?invoiceData.map(x=>({number:String(x.invoiceNumber??""),value:Number(x.invoiceValue??0),currency:String(x.currency??""),billNumber:String(x.billNumber||"")||undefined})):r.invoiceNumber?[{number:String(r.invoiceNumber),value:Number(r.invoiceValue||0),currency:String(r.currency||"")}]:[];if(invoices.some(x=>!x.number.trim()||!x.currency.trim()||!Number.isFinite(x.value)||x.value<0)||new Set(invoices.map(x=>x.number)).size!==invoices.length)throw Error("بيانات الفواتير غير صالحة أو مكررة للشحنة "+a);const date46=String(dec?.date46||"");const usdRate=String(dec?.usdExchangeRateDate46??"");if((date46||usdRate)&&(!/^\d{4}-\d{2}-\d{2}$/.test(date46)||!Number.isFinite(Number(usdRate))||Number(usdRate)<=0))throw Error("تاريخ 46 وسعر الدولار الموجب مطلوبان معًا للشحنة "+a);const inv=invoices[0];if(!validAci(a)||!r.importerName||!r.commercialRegister)throw Error("رقم ACID يجب أن يحتوي على أرقام فقط، مع استكمال بيانات المستورد والسجل التجاري");const tax=normalizeAci(String(r.taxRegistrationNumber??"")).replace(/-/g,"");if(tax&&!/^[0-9]{9}$/.test(tax))throw Error("رقم التسجيل الضريبي غير صالح للشحنة "+a+"؛ يجب أن يكون 9 أرقام");const bills:Bill[]=bb.filter(x=>normalizeAci(String(x.acid))===a).map(x=>({number:String(x.number||""),billType:String(x.billType||"")||undefined,manifestNumber:String(x.manifestNumber||"")||undefined,deliveryOrder:String(x.deliveryOrder||"")||undefined,loadingCountry:String(x.loadingCountry||"")||undefined,loadingPort:String(x.loadingPort||"")||undefined,dischargePort:String(x.dischargePort||"")||undefined,shippingDate:String(x.shippingDate||"")||undefined,dischargeDate:String(x.dischargeDate||"")||undefined}));const containers=cc.filter(x=>String(x.acid)===a).map(x=>({number:String(x.number),description:String(x.description||""),billNumber:String(x.billNumber||"")||undefined}));const billKeys=(bills.length?bills.map(b=>b.number):[String(r.billNumber||"")]).map(n=>n.trim().toUpperCase());if(billKeys.some(n=>!n)||new Set(billKeys).size!==billKeys.length||[...invoices,...containers].some(x=>x.billNumber&&!billKeys.includes(x.billNumber.trim().toUpperCase())))throw Error("بيانات البوالص أو الربط غير صحيحة: "+a);const items=jj.filter(x=>String(x.acid)===a).map((x,i)=>({lineNumber:Number(x.lineNumber||i+1),itemCategory:x.itemCategory===""||x.itemCategory==null?null:x.itemCategory==="مسموح"?1:x.itemCategory==="مرشد"?2:Number(x.itemCategory),serviceFees:x.serviceFees===""||x.serviceFees==null?null:Number(x.serviceFees),description:String(x.description||""),hsCode:String(x.hsCode||""),invoiceValue:Number(x.invoiceValue||0),currency:String(x.currency||"USD"),exchangeRate:Number(x.exchangeRate||0),finalValue:Number(x.finalValue||0),originCountry:String(x.originCountry||"")}));return {acid:a,importerName:String(r.importerName),commercialRegister:String(r.commercialRegister),taxRegistrationNumber:tax,consignee:String(r.consignee||""),notify:String(r.notify||""),manifestNumber:String(r.manifestNumber||""),billNumber:bills[0]?.number??String(r.billNumber||""),bills:bills.length?bills:undefined,loadingCountry:String(r.loadingCountry||""),loadingPort:String(r.loadingPort||""),dischargePort:String(r.dischargePort||""),shippingDate:String(r.shippingDate||""),dischargeDate:String(r.dischargeDate||""),containers,invoices,date46:date46||null,usdExchangeRateDate46:usdRate?Number(usdRate):null,invoiceNumber:inv?.number??"",invoiceValue:inv?.value??0,currency:inv?.currency??"",declarationNumber:String(dec?.declarationNumber||""),declarationYear:dec?.declarationYear?Number(dec.declarationYear):null,declarationPart2:String(dec?.declarationPart2||"")||null,declarationPart3:String(dec?.declarationPart3||"")||null,declarationPart4:String(dec?.declarationPart4||"")||null,declarationPart5:String(dec?.declarationPart5||"")||null,declarationPart6:String(dec?.declarationPart6||"")||null,preliminaryNumber:String(dec?.preliminaryNumber||"")||null,area:String(dec?.area||""),declarant:String(dec?.declarant||""),status:String(dec?.status||"NOT_READY"),quotaCode:String(r.quotaCode||""),deliveryOrder:String(r.deliveryOrder||""),commodity:String(r.commodity||""),workstation:String(r.workstation||""),declarationDate:String(dec?.declarationDate||""),customsFee:Number(dec?.customsFee||0),declaredValue:Number(dec?.declaredValue||0),items}});if(new Set(parsed.map(x=>x.acid)).size!==parsed.length)throw Error("تكرار ACID في ملف الشحنات");setPreview(parsed);setMsg("تمت قراءة "+parsed.length+" شحنة. اضغط اعتماد الاستيراد بعد المراجعة.")}catch(e){setPreview([]);setMsg("خطأ في قراءة Excel: "+(e instanceof Error?e.message:"Unknown"))}}
 async function previewD365(){
   if(backendMode!=="MOCK"){setMsg("معاينة رسالة Dynamics متاحة فقط في وضع Mock");return}
   if(!apiKey){setMsg("أدخل مفتاح Gateway API في إعدادات الربط");return}
   const s=ships.find(x=>x.acid===selected);
   if(!s){setMsg("ابحث أولًا عن شحنة ACI ليتم سحب بياناتها من Mock NAFEZA");return}
   try {
     const r=await fetch("/api/v1/integration/d365/preview",{
       method:"POST",headers:{"Content-Type":"application/json","X-Gateway-Api-Key":apiKey},
       body:JSON.stringify({acid:s.acid,legalEntity:legalEntity.trim(),operation:s.status==="READY_FOR_DEDUCTION"?"DECLARATION_READY":"SHIPMENT"})
     });
     const data=await r.json();
     if(!r.ok){setD365Preview("");setMsg("فشلت معاينة D365: "+(data.error||r.status));return}
     setD365Preview(JSON.stringify(data,null,2));
     setMsg("معاينة JSON فقط — لم يتم إرسال أي بيانات إلى Dynamics");
   } catch {setMsg("لم يتم الاتصال بخدمة .NET للمعاينة")}
 }
 async function validateMockShipmentInDynamics(){
   const shipmentAci=normalizeAci(acid);
   if(!validAci(shipmentAci)){setMsg("أدخل رقم ACI تجريبيًا صالحًا");return;}
   if(!apiKey.trim()){setMsg("أدخل مفتاح Gateway API في إعدادات الربط");return;}
   setD365SendBusy(true);setD365Preview("");
   try {
     const response=await fetch("/api/v1/integration/d365/mock-shipment",{
       method:"POST",headers:{"Content-Type":"application/json","X-Gateway-Api-Key":apiKey.trim()},
       body:JSON.stringify({acid:shipmentAci})
     });
     const result=await response.json();
     setD365Preview(JSON.stringify(result,null,2));
     setMsg(response.ok&&result.dynamicsValidated===true?"Dynamics استلم الشحنة التجريبية وأكد رقم ACI":"تعذر التحقق من الشحنة في Dynamics: "+(result.error||response.status));
   } catch {setMsg("تعذر الوصول إلى Gateway لاختبار إرسال الشحنة");}
   finally {setD365SendBusy(false);}
 }
 async function importData(){
   if(!preview.length)return;
   if(backendMode!=="SIMULATION"){setMsg("استيراد Excel إلى Gateway متاح فقط في Simulation؛ في Mock استخدم إدارة مصدر البيانات الخارجي.");return}
   if(!backendOnline){setMsg("لا يمكن الحفظ: خدمة .NET غير متصلة");return}
   if(!apiKey){setMsg("أدخل مفتاح API من إعدادات الربط أولًا");return}
   try{
     const r=await fetch("/api/v1/simulator/import",{method:"POST",headers:{"Content-Type":"application/json","X-Gateway-Api-Key":apiKey},body:JSON.stringify({shipments:preview})});
     const data=await r.json();
     if(!r.ok){setMsg("فشل الاستيراد: "+(data.error||r.status));return}
     const list=await fetch("/api/v1/shipments",{cache:"no-store"});
     if(list.ok){const body=await list.json();setShips(body.shipments||[])}
     setMsg("تم استيراد "+preview.length+" شحنة إلى .NET Backend");
     setPreview([]);
   }catch{setMsg("تعذر إرسال البيانات إلى .NET Backend")}
 }
 const [workflowAci,setWorkflowAci]=useState("4158478851991234001");
 const [workflowOp,setWorkflowOp]=useState("payment-approval");
 const [workflowJson,setWorkflowJson]=useState("");
 const [workflowResult,setWorkflowResult]=useState("");
 const [workflowBusy,setWorkflowBusy]=useState(false);
 const [resendReason,setResendReason]=useState("");
 const [certificateRevision,setCertificateRevision]=useState(1);
 const [certificateNumber,setCertificateNumber]=useState("SIM-CERT-001");
 function sampleWorkflow(){
   const common={messageId:crypto.randomUUID(),acid:normalizeAci(workflowAci)};
   const target=ships.find(s=>s.acid===common.acid);
   const procedure=target?.releaseProcedure;
   const sample=workflowOp==="free-zone-completion"?
     {...common,holdReference:procedure?.holdReference||"SIM-HOLD-001",decisionReference:"SIM-FZ-DEC-"+common.acid.slice(-4),decision:"تم استكمال إجراءات المنطقة الحرة (اختبار)",completedAt:new Date().toISOString()}:
    workflowOp==="payment-approval"?
    {...common,legalEntity:"EG01",importPermitNumber:"SIM-PERMIT-001",importDeclarationNumber:"SIM-IMPORT-001",paymentReference:"SIM-PAY-001",paidAmount:100,currency:"EGP",approvedAt:new Date().toISOString()}:
    workflowOp==="discrepancies"?
    {...common,certificateNumber,revision:certificateRevision,reason:"اختلاف في وصف الصنف - اختبار",fields:["items[0].description"]}:
    {...common,certificateNumber,revision:certificateRevision,importPermitNumber:"SIM-PERMIT-001",transactionId:"SIM-D365-TXN-001",quotaCode:target?.quotaCode||"",customsAcceptedValue:target?.customsAcceptedValue??0,rationedValue:1000,deductedAmount:1000,remainingQuota:5000,currency:"EGP",approvedAt:new Date().toISOString()};
   setWorkflowJson(JSON.stringify(sample,null,2));
 }
 async function runWorkflow(action:string,write=false){
   const secret=apiKey.trim();
   if(backendMode!=="MOCK"||!secret){setMsg("شغل MOCK وأدخل مفتاح Gateway من الإعدادات");return}
   const key=normalizeAci(workflowAci);
   if(!validAci(key)){setMsg("رقم ACI يجب أن يكون أرقامًا دون طول ثابت");return}
   setWorkflowBusy(true);setWorkflowResult("");
   try{
     let body:string|undefined;
     if(write&&action==="shipment-status"){
       const reason=resendReason.trim();
       if(!reason||reason.length>2000)throw Error("أدخل سبب إعادة إرسال الشهادة الجمركية بحد أقصى 2000 حرف");
       body=JSON.stringify({acid:key,status:"SHIPMENT_RECEIVED",reason,messageId:crypto.randomUUID()});
     }else if(write){
       const parsed=JSON.parse(workflowJson);
       if(parsed.acid!==key)throw Error("ACI داخل JSON لا يطابق ACI المحدد");
       body=JSON.stringify(parsed);
     }
     const route=write?action:encodeURIComponent(key)+(action==="certificate"?"/certificate":"");
     const r=await fetch("/api/v1/workflow/"+route,{method:write?"POST":"GET",headers:{"X-Gateway-Api-Key":secret,"Content-Type":"application/json"},body,cache:"no-store"});
     const d=await r.json().catch(()=>null);
     if(r.status===401){
       forgetRejectedGatewayKey(secret);
       setConnection({...initialConnection,state:"failed",detail:integrationError("",401)});
       setWorkflowResult(JSON.stringify({httpStatus:401,error:"GATEWAY_UNAUTHORIZED"},null,2));
       setMsg("مفتاح Gateway غير صحيح (HTTP 401). أدخل المفتاح الصحيح من إعدادات الربط.");return;
     }
     if(!d||typeof d!=="object"||Array.isArray(d)){
       setWorkflowResult(JSON.stringify({httpStatus:r.status,error:"INVALID_WORKFLOW_RESPONSE"},null,2));
       setMsg("استجابة غير صالحة من Gateway (HTTP "+r.status+")");return;
     }
     setWorkflowResult(JSON.stringify({...d,httpStatus:r.status},null,2));
     if(d.certificate){setCertificateNumber(d.certificate.certificateNumber);setCertificateRevision(d.certificate.revision);}
     if(r.ok && write && ["deduction-approval","free-zone-completion","shipment-status"].includes(action)){
       if(action==="shipment-status"){
         setResendReason("");
         setShips(rows=>rows.map(s=>s.acid===key?{...s,status:d.status,reason:d.reason}:s));
         setMsg("تم إرسال طلب إعادة إرسال الشهادة الجمركية وسببه إلى بوابة نافذة");
         return;
       }
       const fresh=await fetch("/api/v1/shipments",{cache:"no-store"}).catch(()=>null);
       if(fresh?.ok){
         const list=await fresh.json();
         if(Array.isArray(list.shipments))setShips(list.shipments);
       }
       setMsg(action==="free-zone-completion"?"تم إرسال القرار النهائي من Dynamics؛ تم اتخاذ إجراءات المنطقة الحرة (تجريبي)":"تم قبول اعتماد التخصيم التجريبي؛ حالة الشحنة تم التخصيم، دون قيد مالي فعلي");
     }else setMsg(r.ok?"نجحت رسالة التكامل التجريبية؛ لا يوجد قيد أو تخصيم حقيقي":"رفضت الرسالة: "+(d.error||r.status));
   }catch(e){setMsg(e instanceof Error?e.message:"فشل الاتصال");}
   finally{setWorkflowBusy(false)}
 }
 const statusPill=(s:string)=><span className={"pill "+(s==="CUSTOMS_RELEASE_HOLD"?"hold":s==="FREE_ZONE_PROCEDURES_COMPLETED"?"procedures":s==="DEDUCTED"?"deducted":s==="READY_FOR_DEDUCTION"?"ready":s==="UNDER_REVIEW"?"review":s==="SHIPMENT_RECEIVED"?"resend":"")}>{names[s]||s}</span>;
 const field=(k:string,v:unknown)=><div className="detail" key={k}><span>{k}</span><b>{String(v??"—")}</b></div>;
 const table=(list:Sh[])=><div className="table-wrap"><table><thead><tr><th>ACID</th><th>اسم المستورد</th><th>السجل التجاري</th><th>رقم التسجيل الضريبي</th><th>البوليصة</th><th>الفاتورة</th><th>الحالة</th><th>تفاصيل</th></tr></thead><tbody>{list.map(s=><tr key={s.acid}><td>{s.acid}</td><td>{s.importerName}</td><td>{s.commercialRegister}</td><td dir="ltr">{s.taxRegistrationNumber||"غير متوفر"}</td><td>{billRows(s).map(b=>b.number).join(" / ")}</td><td>{invoiceRows(s).length} فاتورة</td><td>{statusPill(s.status)}</td><td><button className="link" onClick={()=>{setSelected(s.acid);setTab("shipments");log(s.acid,"SHIPMENT_VIEW")}}>عرض ←</button></td></tr>)}</tbody></table></div>;
 return <div className="shell"><aside><h2>NAFEZA</h2><small>INTEGRATION GATEWAY</small><nav>{columns.map(([id,label])=><button key={id} className={tab===id?"active":""} onClick={()=>{setTab(id);setMsg("")}}>{label}</button>)}</nav><div style={{marginTop:50,fontSize:12}}>● .NET API Integration Mode</div></aside><main><header><span>الجهاز التنفيذي للمنطقة الحرة / Integration Gateway</span><strong>{backendMode==="MOCK"?"THIRD-PARTY MOCK":backendMode}</strong></header><div className="body"><div className="heading"><div><h1>{columns.find(x=>x[0]===tab)?.[1]}</h1><p>منصة ربط نافذة مع Dynamics 365 Finance & Operations</p></div><span className="badge">بيئة اختبار – بدون ربط حي</span></div>{msg&&<div className="notice">{msg}</div>}
 {tab==="dashboard"&&<><div className="stats"><div className="stat"><span>إجمالي الشحنات</span><b>{ships.length}</b></div><div className="stat"><span>جاهز للتخصيم</span><b>{ready}</b></div><div className="stat deducted-stat"><span>تم التخصيم</span><b>{deducted}</b></div><div className="stat"><span>إيقاف مؤقت</span><b>{held}</b></div><div className="stat"><span>تم اتخاذ إجراءات المنطقة الحرة</span><b>{proceduresCompleted}</b></div><div className="stat"><span>غير جاهز</span><b>{ships.length-ready-deducted-held-proceduresCompleted}</b></div><div className="stat"><span>عمليات التكامل</span><b>{logs.length}</b></div></div><div className="columns"><div className="card"><h3>استعلام سريع برقم ACID</h3><p className="muted">استعلام ACI من  {backendMode==="MOCK"?"خدمة Mock NAFEZA الخارجية":"بيانات المحاكاة"} — رقم رقمي دون طول ثابت</p><div className="search"><input aria-label="ACI ID" dir="ltr" inputMode="numeric" value={acid} onChange={e=>setAcid(e.target.value)} onKeyDown={e=>e.key==="Enter"&&lookup()} placeholder="ACID"/><button className="primary" disabled={lookupBusy} onClick={lookup}>{lookupBusy?"جاري الاستعلام...":"استعلام ACI"}</button></div></div><div className="card"><h3>حالة قنوات الاتصال</h3><div className="statusrow"><span>ASP.NET Core Backend</span>{backendOnline?"متصل":"غير متصل"}</div><div className="statusrow"><span>NAFEZA Mock (آخر اختبار)</span>{connection.mock?"Verified":"Not verified"}</div><div className="statusrow"><span>NAFEZA Live API</span>غير متصل</div><div className="statusrow"><span>Dynamics 365 F&O</span>{dynamicsStatus(connection.d365)}</div></div></div><div className="card"><h3>الشحنات المتاحة</h3>{table(ships)}</div></>}
 {tab==="shipments"&&<><div className="card"><h3>الاستعلام عن رقم ACI / ACID</h3><div className="search"><input aria-label="ACI ID" dir="ltr" inputMode="numeric" value={acid} onChange={e=>setAcid(e.target.value)} onKeyDown={e=>e.key==="Enter"&&lookup()}/><button className="primary" disabled={lookupBusy} onClick={lookup}>{lookupBusy?"جاري الاستعلام...":"استعلام ACI"}</button></div></div><div className="card"><h3>الشحنات</h3>{table(ships)}</div>{current?<div className="card"><h3>تفاصيل الشحنة {current.acid}</h3>{statusPill(current.status)}<div className="details">{[["المستورد",current.importerName],["المستلم",current.consignee],["جهة الإخطار",current.notify],["السجل التجاري",current.commercialRegister],["رقم التسجيل الضريبي",current.taxRegistrationNumber||"غير متوفر"],["المانيفستو",current.manifestNumber],["البوليصة",current.billNumber],["دولة الشحن",current.loadingCountry],["ميناء الشحن",current.loadingPort],["ميناء التفريغ",current.dischargePort],["تاريخ الشحن",current.shippingDate],["تاريخ التفريغ",current.dischargeDate],["عدد الفواتير",invoiceRows(current).length],["رقم الإقرار",current.declarationNumber],["كود الحصة",current.quotaCode],...(current.status==="SHIPMENT_RECEIVED"&&current.reason?[["السبب",current.reason]]:[]),["إذن التسليم",current.deliveryOrder],["المشمول",current.commodity],["تاريخ الإقرار",current.declarationDate],["محطة العمل",current.workstation],["رسوم الخدمات (تجريبية)",current.customsFee],["القيمة المقر عنها (تجريبية)",current.declaredValue],...(current.releaseProcedure?[["سبب الإيقاف",current.releaseProcedure.holdReason],["مرجع الإيقاف",current.releaseProcedure.holdReference],["قرار Dynamics",current.releaseProcedure.decision],["مرجع القرار",current.releaseProcedure.decisionReference],["تاريخ اكتمال الإجراءات",current.releaseProcedure.completedAt],["مرجع استئناف الجمارك",current.releaseProcedure.customsResumeReference]]:[])].map(([k,v])=>field(String(k),v))}</div><h3>بيانات الاستيراد</h3><div className="details">{field("المجمع الجمركي",current.area)}{field("الرقم المبدئي للشهادة الجمركية",current.preliminaryNumber)}{field("القيمة المقبولة جمركيًا (جنيه)",current.customsAcceptedValue??current.items.reduce((sum,i)=>sum+i.finalValue,0))}</div><div className="detail"><span>رقم الإقرار الجمركي (ست خانات من اليمين إلى اليسار)</span><div dir="rtl" style={{display:"grid",gridTemplateColumns:"repeat(6,minmax(0,1fr))",gap:6,marginTop:8}}>{[current.declarationYear,current.declarationPart2,current.declarationPart3,current.declarationPart4,current.declarationPart5,current.declarationPart6].map((v,i)=><div key={i} style={{border:"1px solid #cbd5e1",padding:"8px 3px",textAlign:"center",borderRadius:4,overflowWrap:"anywhere"}} aria-label={"خانة "+(i+1)}>{v??"—"}</div>)}</div></div><div className="details">{field("تاريخ 46",current.date46)}{field("سعر الدولار في تاريخ 46 (جنيه / دولار)",current.usdExchangeRateDate46)}{field("رقم رسالة اعتماد التخصيم",current.deductionApprovalMessageId)}{field("تاريخ ووقت اعتماد التخصيم",current.deductionApprovedAt)}</div><h3>البوالص ({billRows(current).length})</h3><div className="table-wrap"><table><thead><tr><th>رقم البوليصة</th><th>المانيفستو</th><th>نوع البوليصة</th><th>إذن التسليم</th><th>دولة الشحن</th><th>ميناء الشحن</th><th>ميناء التفريغ</th><th>تاريخ الشحن</th><th>تاريخ التفريغ</th></tr></thead><tbody>{billRows(current).map(b=><tr key={b.number}><td>{b.number}</td><td>{b.manifestNumber??"—"}</td><td>{b.billType??"—"}</td><td>{b.deliveryOrder??"—"}</td><td>{b.loadingCountry??"—"}</td><td>{b.loadingPort??"—"}</td><td>{b.dischargePort??"—"}</td><td>{b.shippingDate??"—"}</td><td>{b.dischargeDate??"—"}</td></tr>)}</tbody></table></div><h3>الفواتير ({invoiceRows(current).length})</h3><div className="table-wrap"><table><thead><tr><th>رقم الفاتورة</th><th>القيمة</th><th>العملة (كود المصدر)</th><th>رقم البوليصة</th></tr></thead><tbody>{invoiceRows(current).map(i=><tr key={i.number}><td>{i.number}</td><td>{i.value}</td><td>{i.currency}</td><td>{i.billNumber??"—"}</td></tr>)}</tbody></table></div><h3>الحاويات ({current.containers.length})</h3><div className="table-wrap"><table><thead><tr><th>رقم الحاوية</th><th>الوصف</th><th>رقم البوليصة</th></tr></thead><tbody>{current.containers.map((c,i)=><tr key={i}><td>{c.number}</td><td>{c.description}</td><td>{c.billNumber??"—"}</td></tr>)}</tbody></table></div><h3 style={{marginTop:25}}>أصناف الشهادة الجمركية</h3><div className="table-wrap"><table><thead><tr><th>الصنف</th><th>البند</th><th>التصنيف</th><th>رسوم الخدمات</th><th>القيمة</th><th>العملة</th><th>التحويل</th><th>القيمة النهائية</th><th>المنشأ</th></tr></thead><tbody>{current.items.map(i=><tr key={i.lineNumber}><td>{i.description}</td><td>{i.hsCode}</td><td>{i.itemCategory===1?"مسموح":i.itemCategory===2?"مرشد":"غير محدد"}</td><td>{i.serviceFees??"—"}</td><td>{i.invoiceValue}</td><td>{i.currency}</td><td>{i.exchangeRate}</td><td>{i.finalValue}</td><td>{i.originCountry}</td></tr>)}</tbody></table></div></div>:<div className="card">لا توجد شحنة بالرقم المحدد</div>}</>}
 {tab==="excel"&&<div className="columns"><div className="card"><h3>رفع Excel لمحاكاة نافذة</h3><label className="upload">اضغط لاختيار ملف Excel<br/><br/><small>XLSX / XLS</small><input hidden type="file" accept=".xlsx,.xls" onChange={e=>e.target.files?.[0]&&upload(e.target.files[0])}/></label><button className="outline" onClick={tmpl}>تنزيل نموذج Excel</button>{preview.length>0&&<><p>معاينة {preview.length} شحنة</p>{table(preview)}<button className="primary" onClick={importData}>اعتماد الاستيراد إلى المحاكي</button></>}</div><div className="card"><h3>أوراق ملف Excel</h3>{fileList.map(([a,b])=><div className="statusrow" key={a}><b>{a}</b><span className="muted">{b}</span></div>)}<p className="muted">ملفات Excel تُقرأ في المتصفح ثم تُرسل إلى .NET API عند الضغط على اعتماد الاستيراد. لا يوجد اتصال حي بنافذة أو Dynamics.</p></div></div>}
 {tab==="status"&&<div className="columns"><div className="card"><h3>محاكاة تحديث حالة الإقرار</h3><p>اختر الشحنة</p><select value={selected} onChange={e=>setSelected(e.target.value)}>{ships.map(s=><option value={s.acid} key={s.acid}>{s.acid} — {s.importerName}</option>)}</select><p>الحالة الحالية: {current?statusPill(current.status):"غير موجود"}</p><div className="actions"><button className="outline" disabled={!!current&&["DEDUCTED","CUSTOMS_RELEASE_HOLD","FREE_ZONE_PROCEDURES_COMPLETED"].includes(current.status)} onClick={()=>status("UNDER_REVIEW")}>تحت المراجعة</button><button className="outline" disabled={current?.status==="DEDUCTED"} onClick={()=>status("NOT_READY")}>غير جاهز</button><button className="primary" disabled={current?.status==="DEDUCTED"} onClick={()=>status("READY_FOR_DEDUCTION")}>جاهز للتخصيم</button></div></div><div className="card"><h3>التحقق من شروط الجاهزية</h3><div className="statusrow">ACID <span>{current?.acid?"✓":"✕"}</span></div><div className="statusrow">رقم الإقرار <span>{current?.declarationNumber?"✓":"✕"}</span></div><div className="statusrow">أصناف الشهادة <span>{current?.items.length?"✓":"✕"}</span></div><div className="statusrow">حالة الجاهزية <span>{current?.status==="READY_FOR_DEDUCTION"?"✓":"✕"}</span></div><p className="muted">تظهر حالة تم التخصيم بعد قبول اعتماد Dynamics التجريبي، ولا تعني تنفيذ قيد مالي حقيقي.</p></div></div>}
 {tab==="release-control"&&<><div className="stats"><div className="stat"><span>إيقاف مؤقت من الإفراج الجمركي</span><b>{held}</b></div><div className="stat"><span>تم اتخاذ إجراءات المنطقة الحرة</span><b>{proceduresCompleted}</b></div></div><div className="card"><h3>الرقابة على الإفراج الجمركي</h3><p className="muted">القرارات النهائية الواردة من Dynamics. اكتمال إجراءات المنطقة الحرة لا يساوي الإفراج الجمركي؛ تنتظر الشحنة تأكيد الجمارك.</p><div className="search"><select aria-label="فلتر حالة الإفراج" value={releaseFilter} onChange={e=>setReleaseFilter(e.target.value)}><option value="ALL">جميع حالات الرقابة</option><option value="CUSTOMS_RELEASE_HOLD">إيقاف مؤقت من الإفراج الجمركي</option><option value="FREE_ZONE_PROCEDURES_COMPLETED">تم اتخاذ إجراءات المنطقة الحرة</option><option value="RESUMED">تم استئناف الإجراءات الجمركية</option></select><input aria-label="بحث الرقابة" placeholder="ACI / المتعامل / سبب الإيقاف" value={releaseSearch} onChange={e=>setReleaseSearch(e.target.value)}/></div><p>عدد النتائج: {releaseRows.length}</p><div className="table-wrap"><table><thead><tr><th>ACI</th><th>المتعامل</th><th>الحالة</th><th>سبب الإيقاف</th><th>قرار Dynamics</th><th>تاريخ اتخاذ الإجراءات</th><th>الإجراءات</th></tr></thead><tbody>{releaseRows.map(s=>{const p=s.releaseProcedure!;return <tr key={s.acid}><td dir="ltr">{s.acid}</td><td>{s.importerName}</td><td>{statusPill(s.status)}</td><td>{p.holdReason}<br/><small>{p.holdReference}</small></td><td>{p.decision||"لم يصدر قرار"}<br/><small>{p.decisionReference}</small></td><td>{p.completedAt?new Date(p.completedAt).toLocaleString("ar-EG"):"—"}</td><td><button className="link" onClick={()=>{setSelected(s.acid);setTab("shipments")}}>تفاصيل</button>{s.status==="CUSTOMS_RELEASE_HOLD"&&<button className="link" onClick={()=>{setWorkflowAci(s.acid);setWorkflowOp("free-zone-completion");setWorkflowJson("");setWorkflowResult("");setTab("workflow")}}>إرسال القرار النهائي (محاكاة)</button>}</td></tr>})}{!releaseRows.length&&<tr><td colSpan={7}>لا توجد شحنات مطابقة للفلتر</td></tr>}</tbody></table></div></div></>}
 {tab==="import-quotas"&&<div className="card">
   <h3>الحصص الاستيرادية</h3>
   <p className="muted">إجمالي المبالغ المعتمدة الواردة من Dynamics في بيئة الاختبار لكل كود حصة وعملة.</p>
   {backendMode!=="MOCK"?<p>الحصص الاستيرادية متاحة في وضع MOCK.</p>:
    !apiKey.trim()?<p>أدخل مفتاح Gateway من إعدادات الربط لعرض الحصص.</p>:
    quotaError?<p role="alert">{quotaError}</p>:
    !quotaTotals?<p role="status">جاري تحميل الحصص…</p>:
    !quotaTotals.length?<p>لا توجد مبالغ تخصيم معتمدة.</p>:
    <div className="table-wrap"><table><thead><tr><th>كود الحصة</th><th>العملة</th><th>إجمالي التخصيم</th></tr></thead>
    <tbody>{quotaTotals.map(q=><tr key={q.quotaCode+"|"+q.currency}><td dir="ltr">{q.quotaCode}</td><td>{q.currency}</td><td>{q.totalDeductedAmount.toLocaleString("ar-EG",{maximumFractionDigits:20})}</td></tr>)}</tbody>
    </table></div>}
 </div>}
 {tab==="workflow"&&<div className="columns">
 <div className="card"><h3>اختبار دورة الربط (محاكاة طلبات Dynamics)</h3>
 <p className="muted">نافذة هي مصدر الشهادة، وDynamics هو مصدر الاعتماد المالي. هذه الشاشة لا تنفذ سدادًا أو تخصيمًا. استخدم مفتاح Gateway من الإعدادات ووضع MOCK.</p>
 <label htmlFor="workflow-aci">ACI ID</label><input id="workflow-aci" disabled={workflowBusy} value={workflowAci} onChange={e=>{setWorkflowAci(e.target.value);setWorkflowResult("");setWorkflowJson("");setResendReason("")}} style={{width:"100%",padding:10,margin:"8px 0"}}/>
 <div className="actions"><button className="outline" disabled={workflowBusy} onClick={()=>runWorkflow("status")}>عرض حالة الدورة</button><button className="outline" disabled={workflowBusy} onClick={()=>runWorkflow("certificate")}>استلام الشهادة</button></div>
 <h3 style={{marginTop:20}}>إرسال رسالة من Dynamics إلى نافذة</h3>
 <select aria-label="نوع الرسالة" disabled={workflowBusy} value={workflowOp} onChange={e=>{setWorkflowOp(e.target.value);setWorkflowJson("");setResendReason("")}} style={{width:"100%"}}>
 <option value="payment-approval">اعتماد الإقرار بعد السداد</option><option value="discrepancies">إرسال عدم المطابقة</option><option value="deduction-approval">اعتماد التخصيم النهائي</option><option value="free-zone-completion">القرار النهائي – تم اتخاذ إجراءات المنطقة الحرة</option>
 <option value="shipment-status">إعادة إرسال الشهادة الجمركية</option>
 </select>
 {workflowOp==="shipment-status"?<form onSubmit={e=>{e.preventDefault();void runWorkflow("shipment-status",true)}}>
 <label htmlFor="resend-reason">السبب</label>
 <textarea id="resend-reason" required maxLength={2000} rows={3} disabled={workflowBusy} value={resendReason} onChange={e=>setResendReason(e.target.value)} style={{width:"100%",font:"inherit"}}/>
 <button className="primary" disabled={workflowBusy||!resendReason.trim()}>إعادة إرسال الشهادة الجمركية</button>
 </form>:<>
 <div className="actions"><button className="outline" onClick={sampleWorkflow}>توليد JSON تجريبي</button><button className="primary" disabled={workflowBusy||!workflowJson} onClick={()=>runWorkflow(workflowOp,true)}>إرسال الرسالة إلى المحاكي</button></div>
 <textarea aria-label="Integration JSON" value={workflowJson} onChange={e=>setWorkflowJson(e.target.value)} rows={16} dir="ltr" style={{width:"100%",fontFamily:"monospace",fontSize:12,marginTop:12}}/>
 <p className="muted">لا تغيّر messageId عند إعادة محاولة إرسال نفس الرسالة. استخدم معرفًا جديدًا لعملية مختلفة.</p>
 </>}
 </div><div className="card"><h3>نتيجة التكامل وسجل الاعتمادات</h3><p className="muted">حالة HTTP والاستجابة من مصدر البيانات الخارجي.</p><pre dir="ltr" style={{fontSize:12,textAlign:"left",whiteSpace:"pre-wrap",wordBreak:"break-word",maxHeight:800,overflow:"auto"}}>{workflowResult||"—"}</pre></div>
 </div>}
 {tab==="logs"&&<div className="card"><h3>سجل عمليات المحاكي</h3><div className="table-wrap"><table><thead><tr><th>الوقت</th><th>ACID</th><th>العملية</th><th>النتيجة</th></tr></thead><tbody>{logs.map((e,i)=><tr key={i}><td>{e.time}</td><td>{e.acid}</td><td>{e.action}</td><td>{e.status}</td></tr>)}</tbody></table></div></div>}
 {tab==="settings"&&<div className="columns"><div className="card"><h3>حالة التكامل</h3><div className="statusrow">ASP.NET Core Backend <b>{backendOnline?"Connected":"Disconnected"}</b></div><p>مفتاح Gateway الخاص ببيئة الاختبار</p><input aria-label="Gateway API Key" dir="ltr" type="password" autoComplete="off" value={apiKey} disabled={connection.state==="checking"} onChange={e=>{setApiKey(e.target.value);setConnection(initialConnection)}} placeholder="X-Gateway-Api-Key" style={{width:"100%",padding:12,border:"1px solid #d7e3ec",borderRadius:7}}/>
 <label htmlFor="connection-aci" style={{display:"block",marginTop:12}}>رقم ACI لاختبار الاتصال</label>
 <input id="connection-aci" dir="ltr" inputMode="numeric" value={acid} disabled={connection.state==="checking"} onChange={e=>{setAcid(e.target.value);setConnection(initialConnection)}} style={{width:"100%",padding:12,border:"1px solid #d7e3ec",borderRadius:7}}/>
 <div className="actions"><button className="primary" disabled={connection.state==="checking"} onClick={testConnection}>{connection.state==="checking"?"جاري التحقق...":"حفظ المفتاح واختبار الاتصال"}</button></div>
 {localKeyStorage==="saved"&&<button className="outline" disabled={connection.state==="checking"} onClick={forgetGatewayKey}>مسح المفتاح المحفوظ</button>}
 <div role="status" data-testid="connection-status" style={{padding:12,marginTop:12,border:"1px solid #d7e3ec",borderRadius:8,color:connection.state==="passed"?"#166534":connection.state==="failed"?"#b91c1c":"inherit"}}>
 <strong>{connection.detail}</strong>
 <div className="statusrow">Gateway API Key <b>{connection.gateway?"Verified":"Not verified"}</b></div>
 <div className="statusrow">NAFEZA Mock lookup <b>{connection.mock?"Verified":"Not verified"}</b></div>
 <div className="statusrow">Dynamics 365 <b>{dynamicsStatus(connection.d365)}</b></div>
 {connection.d365?.error&&<p dir="ltr">{connection.d365.error}</p>}
 {connection.checkedAt&&<p>آخر تحقق: {new Date(connection.checkedAt).toLocaleString("ar-EG")}</p>}
 {connection.correlation&&<small dir="ltr">Correlation ID: {connection.correlation}</small>}
 </div><p className="muted">{localKeyStorage==="saved"?"المفتاح محفوظ في هذا المتصفح.":localKeyStorage==="empty"?"يمكن لهذا المتصفح تذكّر المفتاح بعد حفظه.":"المفتاح متاح في الصفحة الحالية."}</p><div className="statusrow">مصدر بيانات نافذة <b>{backendMode==="MOCK"?"Third-Party Mock API (Port 5090)":"Not Connected"}</b></div><div className="statusrow">Backend Mode <b>{backendMode}</b></div></div><div className="card"><h3>API Endpoints</h3><div className="endpoint">GET /api/v1/health</div><div className="endpoint">GET /api/v1/integration/connection-test?acid=...</div><div className="endpoint">GET /api/v1/shipments/4158478851991234001</div><div className="endpoint">POST /api/v1/simulator/import</div><div className="endpoint">POST /api/v1/simulator/status</div><div className="endpoint">POST /api/v1/integration/d365/preview</div>{backendMode==="MOCK"&&<div style={{marginTop:20}}>
 <h3>تكامل الشحنات التجريبية مع Dynamics</h3>
 <p className="muted">أرسل الشحنة التجريبية برقم ACI الحالي للتحقق منها في Dynamics المحلي، أو اعرض شكل رسالة JSON.</p>
 <label htmlFor="mock-legal-entity">Legal Entity</label>
 <input id="mock-legal-entity" value={legalEntity} onChange={e=>setLegalEntity(e.target.value)} maxLength={8} style={{width:"100%",padding:10,marginBottom:10,border:"1px solid #d7e3ec",borderRadius:7}}/>
 <button className="primary" onClick={previewD365}>معاينة D365 JSON</button>
 <button className="outline" disabled={d365SendBusy} onClick={validateMockShipmentInDynamics}>{d365SendBusy?"جاري التحقق في Dynamics...":"إرسال شحنة تجريبية إلى Dynamics"}</button>
 {d365Preview&&<pre style={{whiteSpace:"pre-wrap",wordBreak:"break-all",maxHeight:350,overflowY:"auto",direction:"ltr",textAlign:"left",padding:12,background:"#f4f7fb",fontSize:11}}>{d365Preview}</pre>}
 </div>}{backendMode==="MOCK"&&<p className="muted">افتح محاكي نافذة المستقل محليًا: http://localhost:5090. غيّر الحالة هناك ثم أعد استعلام ACI هنا.</p>}<p className="muted">تُنفذ الخدمات من ASP.NET Core؛ الربط الحقيقي يتطلب API Contract ومصادقة معتمدة من الجهتين.</p></div></div>}<div className="foot">NAFEZA Integration Gateway | Paradise AI Solutions | Preview MVP v0.2.2 • Importer TRN • No Live Data</div></div></main></div>
}

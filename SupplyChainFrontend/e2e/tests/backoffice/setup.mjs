// BO area data setup (idempotent). Writes bo-data.json
import { writeFileSync, readFileSync, existsSync } from 'node:fs';
import { call, login } from '../../api.mjs';
const t = await login('admin@e2epharmacy.test','E2e@Pharma2026');
const api=(m,p,b)=>call(m,p,b,t);
const ok=(r,w)=>{ if(r.status>=300) throw new Error(w+': '+r.status+' '+JSON.stringify(r.body).slice(0,400)); return r.body.result ?? r.body; };
const F = new URL('./bo-data.json', import.meta.url);
const d = existsSync(F) ? JSON.parse(readFileSync(F,'utf8')) : {};
const save=()=>writeFileSync(F, JSON.stringify(d,null,2));
const seed = JSON.parse(readFileSync(new URL('../../seed.json', import.meta.url),'utf8'));
d.wh1 = seed.warehouse;
// supplier
const sl = ok(await api('GET','suppliers?search=BO%20Supplier&pageSize=5'),'sup list').data.find(s=>s.supplierCode==='BO-SUP-1');
d.supplier = { uuid: sl.uuid, name: sl.supplierName, status: sl.status };
// 2nd warehouse
const whs = ok(await api('GET','warehouses?pageSize=50'),'whs');
let w2 = whs.find(w=>w.code==='BO-WH2') ?? ok(await api('POST','warehouses',{code:'BO-WH2',name:'BO Second Warehouse'}),'wh2');
d.wh2 = { id: w2.id, uuid: w2.uuid, code: 'BO-WH2' };
// products
const cats = ok(await api('GET','product-categories'),'cats');
const categoryId = (cats.find(c=>c.code==='FG') ?? cats[0]).id;
d.products ??= {};
for (const [k,name,price,cost,bc,med] of [
  ['P1','BO Amoxil 250 mg Capsule',90,60,'8962000000011',['Amoxicillin','250 mg','Capsule']],
  ['P2','BO Zyrtec 10 mg Tablet',60,40,'8962000000028',['Cetirizine','10 mg','Tablet']],
  ['P3','BO Voltral 50 mg Tablet',70,45,'8962000000035',['Diclofenac','50 mg','Tablet']],
  ['P4','BO Flagyl 400 mg Tablet',55,35,'8962000000042',['Metronidazole','400 mg','Tablet']],
  ['P5','BO Lasix 40 mg Tablet',30,18,'8962000000059',['Furosemide','40 mg','Tablet']],
  ['P6','BO Aspirin Protect 100 mg',25,15,'8962000000066',['Aspirin','100 mg','Tablet']],
]) {
  if (d.products[k]?.variantId) continue;
  let f = ok(await api('GET',`products?search=${encodeURIComponent(name)}&activeOnly=false&pageSize=20`),'find').data.find(x=>x.name===name);
  let id = f?.id;
  if (!id) id = ok(await api('POST','products',{ name, categoryId, sellingPrice:price, purchasePrice:cost, barcode:bc,
     variants:[{variantName:name,barcode:bc,purchasePrice:cost,sellingPrice:price,isDefault:true,isAvailableForRetail:true,isAvailableForPos:true,isAvailableForMirMiv:true}],
     medicine:{genericName:med[0],strength:med[1],dosageForm:med[2]} }),'create '+name).id;
  const det = ok(await api('GET',`products/${id}`),'detail');
  const v = det.variants[0];
  d.products[k] = { id, name, sku: v.sku, productUuid: det.uuid, variantId: v.id, variantUuid: v.uuid, barcode: bc, price, medicine: det.medicine };
  save();
}
save();
console.log(JSON.stringify(d,null,1));

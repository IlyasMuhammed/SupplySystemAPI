import { execFileSync } from 'node:child_process';
import { call, login } from '../../api.mjs';
const PW='E2e@Pharma2026', SQL='np:\\\\.\\pipe\\LOCALDB#C60E3FDF\\tsql\\query';
const t = await login('admin@e2epharmacy.test',PW);
const api=(m,p,b)=>call(m,p,b,t);
const roles=(await api('GET','roles')).body.result; const rid=c=>roles.find(r=>r.roleCode===c).roleId;
for (const [email,first,role] of [['bo-proc@e2epharmacy.test','BOProc','PROCUREMENT_MANAGER'],['bo-inv@e2epharmacy.test','BOInv','INVENTORY_MANAGER'],['bo-wh@e2epharmacy.test','BOWh','WAREHOUSE_OPERATOR'],['bo-pos@e2epharmacy.test','BOPos','POS_CASHIER']]) {
  const l=(await api('GET','users?pageSize=200')).body.result; let u=(l.data??l).find(x=>(x.email??'').toLowerCase()===email);
  let id=u?.userID;
  if(!id){ const r=await api('POST','users',{firstName:first,lastName:'E2E',email,roleID:rid(role),supplierType:'INTERNAL'}); console.log('create',r.status,JSON.stringify(r.body).slice(0,200)); id=r.body.result?.userID; }
  const probe=await call('POST','auth/login',{email,password:PW});
  if(probe.status!==200){
    console.log('reset',(await api('POST',`users/${id}/reset-password`)).status);
    const code=execFileSync('sqlcmd',['-S',SQL,'-d','SMS_Dev','-h','-1','-W','-Q',`SET NOCOUNT ON; SELECT PasswordResetToken FROM auth.UserAccounts WHERE Email='${email}'`]).toString().trim();
    const r=await call('POST','auth/reset-password',{email,password:PW,verificationCode:code}); console.log('setpw',email,r.status,JSON.stringify(r.body).slice(0,150));
  }
  console.log(email,'ok id',id);
}

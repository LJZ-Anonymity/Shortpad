(function(root,factory){
 const api=factory();
 if(typeof module==='object'&&module.exports)module.exports=api;
 else root.ShortpadCatalog=api;
})(typeof globalThis!=='undefined'?globalThis:this,function(){
 const hash=/^[a-f0-9]{64}$/i;
 function versionParts(value){
   if(typeof value!=='string')return null;
   const m=/^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-([0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*))?$/.exec(value);
   return m?[m[1],m[2],m[3],m[4]?.split('.')||[]]:null;
 }
 function validAsset(repository,url){
   if(typeof repository!=='string'||typeof url!=='string')return false;
   const repo=/^https:\/\/github\.com\/([A-Za-z0-9-]+)\/([A-Za-z0-9_.-]+)$/.exec(repository);
   if(!repo||repo[2]==='.'||repo[2]==='..')return false;
   let u;try{u=new URL(url)}catch{return false}
   const parts=u.pathname.split('/');
   return u.protocol==='https:'&&u.hostname==='github.com'&&!u.port&&!u.username&&!u.password&&!u.search&&!u.hash&&
     parts.length===7&&parts[1]===repo[1]&&parts[2]===repo[2]&&parts[3]==='releases'&&parts[4]==='download'&&
     /^[A-Za-z0-9_.-]+$/.test(parts[5])&&!parts[5].includes('..')&&/^[A-Za-z0-9_.-]+\.dll$/i.test(parts[6])&&!parts[6].includes('..');
 }
 function compareNumber(a,b){return a.length-b.length||a.localeCompare(b,'en')}
 function compareVersions(a,b){
   const x=versionParts(a),y=versionParts(b);
   for(let i=0;i<3;i++){const c=compareNumber(x[i],y[i]);if(c)return c}
   const p=x[3],q=y[3];if(!p.length||!q.length)return Number(!p.length)-Number(!q.length);
   for(let i=0;i<Math.min(p.length,q.length);i++){
     const n=/^\d+$/.test(p[i]),m=/^\d+$/.test(q[i]);
     const c=n&&m?compareNumber(p[i],q[i]):n!==m?(n?-1:1):p[i]<q[i]?-1:p[i]>q[i]?1:0;
     if(c)return c;
   }
   return p.length-q.length;
 }
 function normalize(index){
   if(!index||index.schemaVersion!==1||!Array.isArray(index.plugins)||
      (index.revocations!=null&&!Array.isArray(index.revocations)))throw Error('Invalid catalog');
   const revoked=index.revocations||[];
   if(revoked.some(r=>!r||!(typeof r.sha256==='string'&&hash.test(r.sha256))&&
      !(typeof r.id==='string'&&r.id&&versionParts(r.version))))throw Error('Invalid revocation');
   return index.plugins.filter(p=>p&&typeof p.id==='string'&&typeof p.name==='string'&&Array.isArray(p.versions))
     .map(p=>({...p,versions:p.versions.filter(v=>v&&versionParts(v.version)&&
       typeof v.sha256==='string'&&hash.test(v.sha256)&&validAsset(p.repository,v.url)&&Number.isInteger(v.minHostApi)&&v.minHostApi>=1&&Array.isArray(v.platforms)&&v.platforms.every(x=>typeof x==='string')&&
       !revoked.some(r=>(typeof r.sha256==='string'&&r.sha256.toLowerCase()===v.sha256.toLowerCase())||
         (typeof r.id==='string'&&r.id.toLowerCase()===p.id.toLowerCase()&&r.version===v.version)))
       .sort((a,b)=>compareVersions(b.version,a.version))}))
     .filter(p=>p.versions.length);
 }
 return {normalize};
});

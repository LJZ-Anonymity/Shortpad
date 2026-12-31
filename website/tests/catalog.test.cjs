const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const catalog=require('../catalog.js');
const sha='a'.repeat(64),other='b'.repeat(64);
const version=(v,h=sha)=>({version:v,sha256:h,platforms:['windows'],minHostApi:1,url:'https://github.com/owner/repo/releases/download/v1/example.dll'});
const index=(versions,revocations=[])=>({schemaVersion:1,revocations,plugins:[{id:'example',name:'Example',repository:'https://github.com/owner/repo',versions}]});
test('orders release and prerelease versions according to SemVer',()=>{
 const data=catalog.normalize(index(['1.0.0-beta.2','1.0.0','1.0.0-beta.11','2.0.0'].map(v=>version(v))));
 assert.deepEqual(data[0].versions.map(v=>v.version),['2.0.0','1.0.0','1.0.0-beta.11','1.0.0-beta.2']);
});
test('revocations match hashes case-insensitively or a specific ID and version',()=>{
 const data=catalog.normalize(index([version('1.0.0'),version('1.1.0',other),version('1.2.0',other)],[{sha256:sha.toUpperCase()},{id:'example',version:'1.1.0'}]));
 assert.deepEqual(data[0].versions.map(v=>v.version),['1.2.0']);
});
test('rejects malformed revocations and skips incomplete releases',()=>{
 assert.throws(()=>catalog.normalize(index([version('1.0.0')],[null])));
 assert.throws(()=>catalog.normalize({...index([]),revocations:{}}));
 assert.deepEqual(catalog.normalize(index([null,{},version('invalid'),{...version('1.0.0'),sha256:''}])),[]);
});
test('checked-in catalog remains readable',()=>{
 const snapshot=JSON.parse(fs.readFileSync(path.join(__dirname,'../index.json'),'utf8'));
 assert.ok(catalog.normalize(snapshot).length>0);
});

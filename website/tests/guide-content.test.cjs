const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const vm=require('node:vm');
const root=path.resolve(__dirname,'..');
const read=name=>fs.readFileSync(path.join(root,name),'utf8');
function load(){
 const context={window:{},document:{addEventListener(){}}};
 for(const file of ['guide-content.js','guide-settings.js','guide-examples.js','guide-figures.js'])
   vm.runInNewContext(read(file),context,{filename:file});
 return context.window;
}
test('each guide has a unique ID and a usable illustration',()=>{
 const w=load(),ids=new Set();
 for(const d of w.guideDocs){
   assert.ok(!ids.has(d.id),d.id);ids.add(d.id);
   assert.ok(d.title&&d.steps.length&&d.tip,d.id);
   assert.ok(w.guideFigure(d.id).includes('<figure'),d.id);
 }
 assert.ok(ids.size>0);
});
test('page dependencies and inline script are available',()=>{
 const html=read('guide.html');
 for(const match of html.matchAll(/(?:src|href)="([^"]+\.(?:js|css))"/g))
   assert.ok(fs.existsSync(path.join(root,match[1])),match[1]);
 for(const match of html.matchAll(/<script>([\s\S]*?)<\/script>/g))
   assert.doesNotThrow(()=>new vm.Script(match[1]));
});

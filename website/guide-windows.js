(function(){
const targets=['panel','scene','search'];
function mount(){
 if(!targets.includes(location.hash.slice(1)))return;
 const main=document.querySelector('#main');if(!main?.querySelector('.steps')||main.querySelector('.window-lab'))return;
 const lab=document.createElement('section');lab.className='window-lab';
 lab.innerHTML='<h2>窗口交互示例</h2><p>依据 Shortpad 窗口布局绘制。操作仅改变示例数据。</p><div class="window-frame"></div><p class="window-status" aria-live="polite">选择按钮试用，右键动作可查看菜单。</p>';
 const frame=lab.querySelector('.window-frame'),status=lab.querySelector('.window-status');
 const global=['文件夹','浏览器','文档','网页','脚本','剪贴板','','','','','',''];
 const pages=[['文件夹','浏览器','文档','网页','脚本','剪贴板','','','','','','','','','',''],Array(16).fill('')];
 let scene='通用',page=0,locked=false,view='panel',selected=null,clipboard='',scenes=['通用','桌面','任务栏'];
 const esc=s=>String(s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
 function slots(items,region){return '<div class="window-slots">'+items.map((n,i)=>'<button data-region="'+region+'" data-slot="'+i+'" title="'+(n?'动作菜单':'创建动作')+'"><span>'+(n?'◇':'+')+'</span>'+esc(n||'空白')+'</button>').join('')+'</div>'}
 function draw(){
 if(view==='search'){
 frame.innerHTML='<div class="window-title">搜索</div><input class="window-search" placeholder="搜索动作，# 应用，@ 窗口" aria-label="示例搜索"><div class="window-results"></div><button data-win="back">返回面板</button>';
 const input=frame.querySelector('input'),results=frame.querySelector('.window-results');
 function filter(){let q=input.value.trim(),scope=q.startsWith('#')||q.startsWith('/app')?'应用':q.startsWith('@')||q.startsWith('/win')?'窗口':'动作';q=q.replace(/^(\/app|\/win|#|@)/,'').trim();
 const list=scope==='动作'?[...global,...pages[page]].filter(Boolean):scope==='应用'?['示例应用']:['示例窗口'];
 results.replaceChildren();for(const n of [...new Set(list)].filter(n=>n.includes(q))){const b=document.createElement('button');b.textContent=n;b.onclick=()=>status.textContent='选中示例：'+n;results.append(b)}}
 input.oninput=filter;filter();return}
 if(view==='manage'){
 frame.innerHTML='<div class="window-title"><strong>场景与动作</strong><button data-win="back">返回面板</button></div><div class="window-tools"><label>场景 <select data-scene>'+scenes.map(n=>'<option '+(n===scene?'selected':'')+'>'+esc(n)+'</option>').join('')+'</select></label><button data-win="add-scene">添加场景</button><button data-win="edit-scene">修改场景</button><button data-win="delete-scene">删除场景</button><button data-win="add-page">添加动作页</button></div>'+
 '<div class="window-tools">'+pages.map((_,i)=>'<button data-page="'+i+'" aria-pressed="'+(i===page)+'">第 '+(i+1)+' 页</button>').join('')+'</div>'+slots(pages[page],'common');return}
 frame.innerHTML='<div class="window-title"><strong>Shortpad</strong><div><button data-win="menu" title="菜单">···</button><button data-win="close" title="关闭面板">×</button></div></div>'+
 '<div class="window-region-label">全局动作</div>'+slots(global,'global')+
 '<div class="window-title"><strong>'+esc(scene)+'</strong><div><button data-win="search" title="搜索">⌕</button><button data-win="lock" title="锁定或解锁动作页">'+(locked?'已锁定':'切换锁定')+'</button><button data-win="market" title="插件市场">◇</button></div></div>'+
 slots(pages[page],'common')+'<div class="window-tools"><button data-win="prev">‹</button><span>第 '+(page+1)+' / '+pages.length+' 页</span><button data-win="next">›</button></div>';
 }
 function menu(region,i){selected=[region,i];const list=region==='global'?global:pages[page],n=list[i];
 status.innerHTML=n?'<button data-win="edit">编辑</button> <button data-win="copy">复制</button> <button data-win="cut">剪切</button> <button data-win="delete">删除</button> <button data-win="float">悬浮</button>':'<button data-create="文件夹">打开文件夹</button> <button data-create="网页">打开网址</button> <button data-create="程序">启动软件</button> '+(clipboard?'<button data-win="paste">粘贴动作</button>':'');
 }
 function handle(e){const b=e.target.closest('button');if(!b)return;
 if(b.dataset.slot!==undefined){const list=b.dataset.region==='global'?global:pages[page],i=+b.dataset.slot;if(!list[i])menu(b.dataset.region,i);else status.textContent='执行示例动作：'+list[i]+'（不执行系统操作）。右键可编辑。';return}
 if(b.dataset.page!==undefined){page=+b.dataset.page;draw();return}
 if(b.dataset.create){if(!selected)return;const [r,i]=selected;(r==='global'?global:pages[page])[i]=b.dataset.create;draw();status.textContent='已创建示例动作';return}
 const a=b.dataset.win,arr=selected?(selected[0]==='global'?global:pages[page]):null,idx=selected?.[1];
 if(a==='menu'){status.innerHTML='<button data-win="settings">设置</button> <button data-win="manage">场景与动作</button> <button data-win="close">关闭面板</button>';return}
 if(a==='settings'){location.hash='settings-general';return}
 if(a==='market'){location.href='plugins/';return}
 if(a==='close'){frame.innerHTML='<button data-win="back">重新呼出面板</button>';status.textContent='面板示例已关闭';return}
 if(a==='search')view='search';if(a==='manage')view='manage';if(a==='back')view='panel';
 if(a==='lock'){locked=!locked;status.textContent=locked?'已锁定示例切换':'已解锁示例切换'}
 if(a==='prev'||a==='next'){page=(page+(a==='next'?1:pages.length-1))%pages.length;status.textContent='已切换示例动作页'}
 if(a==='delete-scene'&&scene!=='通用'&&confirm('删除此示例场景？')){scenes=scenes.filter(n=>n!==scene);scene='通用';status.textContent='已删除示例场景'}
 if(a==='add-page'){pages.push(Array(16).fill(''));page=pages.length-1;status.textContent='已添加示例动作页'}
 if(a==='add-scene'||a==='edit-scene'){const n=prompt('输入示例场景名称',a==='edit-scene'?scene:'新场景');if(n?.trim()){if(a==='edit-scene')scenes=scenes.map(s=>s===scene?n.trim():s);else scenes.push(n.trim());scene=n.trim()} }
 if(arr&&['copy','cut','delete','paste','edit','float'].includes(a)){
 if(a==='copy'||a==='cut')clipboard=arr[idx];if(a==='cut'||a==='delete')arr[idx]='';if(a==='paste')arr[idx]=clipboard;
 if(a==='edit'){status.textContent='编辑示例动作 ';const input=document.createElement('input');input.value=arr[idx];const save=document.createElement('button');save.textContent='保存';save.onclick=()=>{arr[idx]=input.value;draw();status.textContent='示例已保存'};status.append(input,save);return}
 status.textContent='已处理示例动作';
 }
 draw();
 }
 frame.addEventListener('click',handle);status.addEventListener('click',handle);
 frame.addEventListener('contextmenu',e=>{const b=e.target.closest('[data-slot]');if(b){e.preventDefault();menu(b.dataset.region,+b.dataset.slot)}});
 frame.addEventListener('change',e=>{if(e.target.matches('[data-scene]')){scene=e.target.value;draw();status.textContent='已切换示例场景'}});
 draw();const disclosure=document.createElement('details');disclosure.className='window-disclosure';
 const summary=document.createElement('summary');summary.textContent='查看窗口操作示例';disclosure.append(summary,lab);main.querySelector('.steps').after(disclosure);
}
const original=window.render;if(typeof original==='function')window.render=function(){original.apply(this,arguments);mount()};mount();
})();

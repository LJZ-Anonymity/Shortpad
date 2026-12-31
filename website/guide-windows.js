(function(){
const targets=['panel','scene','pages','action','search'];
function mount(){
 const id=location.hash.slice(1);if(!targets.includes(id))return;
 const main=document.querySelector('#main');if(!main||main.querySelector('.window-lab'))return;
 const lab=document.createElement('section');lab.className='window-lab';
 lab.innerHTML='<h2>窗口交互示例</h2><p>依据 Shortpad 窗口布局绘制。所有操作仅在此示例内生效。</p><div class="window-frame"></div><p class="window-status" aria-live="polite">选择工具栏或动作按钮试用。</p>';
 const frame=lab.querySelector('.window-frame'),status=lab.querySelector('.window-status');
 let scene='默认',page=0,locked=false,view='panel',slots=['文件夹','浏览器','文档','网页','脚本','剪贴板','',''];
 const names=['默认','桌面','应用场景'];
 function draw(){
 if(view==='search'){frame.innerHTML='<div class="window-title">搜索</div><input class="window-search" placeholder="输入动作名，或 # / @ 选择范围" aria-label="示例搜索"><div class="window-results"></div><button data-win="back">返回面板</button>';
 const input=frame.querySelector('input'),results=frame.querySelector('.window-results');
 function filter(){let q=input.value.trim(),scope=q.startsWith('#')||q.startsWith('/app')?'应用':q.startsWith('@')||q.startsWith('/win')?'窗口':'动作';q=q.replace(/^(\/app|\/win|#|@)/,'').trim();let list=scope==='动作'?slots.filter(Boolean):scope==='应用'?['示例应用']:['示例窗口'];results.replaceChildren();for(const n of list.filter(n=>n.includes(q))){let b=document.createElement('button');b.textContent=n;b.onclick=()=>status.textContent='选中示例：'+n;results.append(b)}}
 input.oninput=filter;filter();return}
 frame.innerHTML='<div class="window-title"><strong>Shortpad · '+scene+'</strong><div><button data-win="settings" title="设置">⚙</button><button data-win="manage" title="场景与动作">▤</button><button data-win="search" title="搜索">⌕</button><button data-win="close" title="关闭示例">×</button></div></div>'+
 (view==='manage'?'<div class="window-tools"><label>场景 <select data-scene>'+names.map(n=>'<option '+(n===scene?'selected':'')+'>'+n+'</option>').join('')+'</select></label><button data-win="back">返回面板</button></div>':'<div class="window-tools"><button data-win="lock">'+(locked?'解锁切换':'锁定切换')+'</button><button data-win="manage">场景与动作</button></div>')+
 '<div class="window-slots">'+slots.map((n,i)=>'<button data-slot="'+i+'"><span>'+(n?'◇':'+')+'</span>'+ (n||'空白')+'</button>').join('')+'</div>'+
 '<div class="window-tools"><button data-win="prev">‹</button><span>第 '+(page+1)+' 页</span><button data-win="next">›</button></div>';
 }
 frame.addEventListener('change',e=>{if(e.target.matches('[data-scene]')){scene=e.target.value;draw();status.textContent='已切换示例场景：'+scene}});
 frame.addEventListener('click',e=>{
 let b=e.target.closest('button');if(!b)return;let a=b.dataset.win;
 if(b.dataset.slot!==undefined){let i=+b.dataset.slot;if(!slots[i]){status.innerHTML='创建示例动作 <button data-create="文件夹">文件夹</button> <button data-create="网页">网页</button>';status.querySelectorAll('button').forEach(c=>c.onclick=()=>{slots[i]=c.dataset.create;draw();status.textContent='已添加示例动作'});}else status.textContent='示例动作：'+slots[i]+'，点击不执行系统操作。';return}
 if(a==='close'){frame.innerHTML='<button data-win="back">重新呼出面板</button>';status.textContent='面板示例已关闭';return}
 if(a==='settings'){location.hash='settings-trigger';return}
 if(a==='search')view='search';if(a==='manage')view='manage';if(a==='back')view='panel';
 if(a==='lock'){locked=!locked;status.textContent=locked?'已锁定示例切换':'已解锁示例切换'}
 if(a==='prev'||a==='next'){page=1-page;slots=page?['工具','文本','','','','','','']:['文件夹','浏览器','文档','网页','脚本','剪贴板','',''];status.textContent='已切换示例动作页'}
 draw();
 });
 draw();const anchor=main.querySelector('.steps');if(anchor)anchor.after(lab);else main.append(lab);
}
const original=window.render;if(typeof original==='function')window.render=function(){original.apply(this,arguments);mount()};mount();
})();

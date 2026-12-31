(function(){
const examples={
 search:()=>'<div class="ex-search"><label>试输入搜索前缀 <input data-ex-search value="#记事本" placeholder="输入关键词"></label><div class="ex-chips">'+['动作','应用','窗口'].map((n,i)=>'<button type="button" data-prefix="'+['','#','@'][i]+'" aria-pressed="false">'+n+'</button>').join('')+'</div><p data-result aria-live="polite"></p></div>',
 action:()=>'<div class="ex-form"><label>动作类型 <select data-type>'+['启动软件','打开文件','打开文件夹','打开网址','执行命令','加载插件'].map(n=>'<option>'+n+'</option>').join('')+'</select></label><label>名称 <input value="项目文档"></label><label><span data-target-label>程序路径</span> <input data-target data-last-type="启动软件" value="C:\\Apps\\app.exe"></label><p data-result aria-live="polite"></p></div>',
 web:()=>'<div class="ex-form"><label>动作名称 <input value="项目文档"></label><label>网址 <input type="url" value="https://example.com"></label><p>保存后可从面板打开该网址。</p></div>',
 files:()=>'<div class="ex-form"><label>目标 <input value="C:\\Work"></label><label>参数 <input placeholder="按需填写"></label><label>工作目录 <input placeholder="按需填写"></label><label>窗口状态 <select><option>普通</option><option>最小化</option><option>最大化</option></select></label></div>',
 'radial-actions':()=>'<div class="ex-form"><label>场景槽位 <select data-inherit><option>继承上级</option><option>清空</option><option>绑定网页</option></select></label><p data-result aria-live="polite">示例 · 场景继承通用的网页动作。</p></div>',
 permissions:()=>'<div class="ex-form"><label>应用访问 <select data-permission><option>关闭</option><option>仅搜索</option><option>搜索并启动</option></select></label><p data-result aria-live="polite">示例 · 无应用访问权限。</p></div>',
 sequence:()=>'<div class="ex-sequence"><ol><li><button type="button" data-step>打开文件</button></li><li><button type="button" data-step>执行命令</button></li><li><button type="button" data-step>下一步骤</button></li></ol><div class="ex-chips"><button type="button" data-move="-1">上移选中步骤</button><button type="button" data-move="1">下移选中步骤</button></div><p>点击步骤选择，再调整顺序。</p></div>'
};
window.guideExample=id=>examples[id]?.()||'';
function update(root){
 const q=root.querySelector('[data-ex-search]');if(q){
 let value=q.value.trim().normalize('NFKC'),scope=value==='/'?'范围选择':value.startsWith('#')||value.startsWith('/app')?'应用':value.startsWith('@')||value.startsWith('/win')?'窗口':'动作';
 root.querySelector('[data-result]').textContent='搜索范围 · '+scope+' · '+(scope==='范围选择'?'使用方向键选择动作、应用或窗口':value.replace(/^(#|@|\/app|\/win)/,'').trim()||'等待关键词');
 root.querySelectorAll('[data-prefix]').forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.prefix===(scope==='应用'?'#':scope==='窗口'?'@':scope==='范围选择'?'/':''))));
 }
 const type=root.querySelector('[data-type]');if(type){root.querySelector('[data-target-label]').textContent=({'启动软件':'程序路径','打开文件':'文件路径','打开文件夹':'文件夹路径','打开网址':'网址','执行命令':'命令','加载插件':'插件'})[type.value];const target=root.querySelector('[data-target]');if(target.dataset.lastType!==type.value){target.dataset.lastType=type.value;target.value=({'启动软件':'C:\\Apps\\app.exe','打开文件':'C:\\Work\\notes.txt','打开文件夹':'C:\\Work','打开网址':'https://example.com','执行命令':'echo hello','加载插件':'示例插件'})[type.value]}root.querySelector('[data-result]').textContent='示例动作类型 · '+type.value}
 const inherit=root.querySelector('[data-inherit]');if(inherit)root.querySelector('[data-result]').textContent=({'继承上级':'示例 · 场景继承通用的网页动作。','清空':'示例 · 此槽位不执行动作。','绑定网页':'示例 · 场景使用自己的网页动作。'})[inherit.value];
 const permission=root.querySelector('[data-permission]');if(permission)root.querySelector('[data-result]').textContent=({'关闭':'示例 · 无应用访问权限。','仅搜索':'示例 · 可查找应用，无法启动。','搜索并启动':'示例 · 可查找并启动应用。'})[permission.value];
}
document.addEventListener('input',e=>{const root=e.target.closest('.guide-figure');if(root)update(root)});
document.addEventListener('change',e=>{const root=e.target.closest('.guide-figure');if(root)update(root)});
document.addEventListener('click',e=>{
 const b=e.target.closest('.guide-figure button'),root=b?.closest('.guide-figure');if(!b||!root)return;
 if(b.hasAttribute('data-prefix')){const input=root.querySelector('[data-ex-search]');input.value=b.dataset.prefix;input.focus();update(root)}
 if(b.hasAttribute('data-move')){const list=root.querySelector('.ex-sequence ol'),item=list.querySelector('.chosen')||list.firstElementChild;if(!item)return;const delta=+b.dataset.move;if(delta<0&&item.previousElementSibling)list.insertBefore(item,item.previousElementSibling);if(delta>0&&item.nextElementSibling)list.insertBefore(item.nextElementSibling,item);list.querySelectorAll('li').forEach(x=>{x.classList.toggle('chosen',x===item);x.querySelector('button')?.setAttribute('aria-pressed',String(x===item))})}
});
document.addEventListener('click',e=>{const li=e.target.closest('.guide-figure .ex-sequence li');if(li){li.parentElement.querySelectorAll('li').forEach(x=>(x.classList.toggle('chosen',x===li),x.querySelector('button')?.setAttribute('aria-pressed',String(x===li))))}});
})();

(function(){
const actions=[['▣','程序','打开常用程序'],['▤','文件','打开常用文件'],['▰','文件夹','打开工作目录'],['↗','网页','打开常用网址'],['⌘','命令','执行配置的命令'],['✎','文本','输入常用文本']];
function mount(){
if(location.hash && location.hash!=='#home')return;
const hero=document.querySelector('main .hero');if(!hero)return;
const p=document.createElement('section');p.className='playground';p.innerHTML='<div class="play-head"><strong>动手体验 · 界面示意</strong><div class="play-tabs"><button data-mode="panel" aria-pressed="true">快捷面板</button><button data-mode="wheel" aria-pressed="false">轮盘</button></div></div><div class="play-stage"></div><div class="play-status" aria-live="polite"></div>';hero.after(p);
let mode='panel';const stage=p.querySelector('.play-stage'),status=p.querySelector('.play-status');
function draw(){
 if(mode==='panel'){stage.innerHTML='<div class="mini-panel"><div class="mini-title"><span>全局动作</span><span>···</span></div><div class="mini-grid">'+Array.from({length:12},(_,i)=>{let a=actions[i%actions.length];return '<button data-action="'+(i%actions.length)+'"><span>'+a[0]+'</span>'+a[1]+'</button>'}).join('')+'</div><div class="mini-title" style="margin-top:12px">通用动作</div><div class="mini-grid">'+Array.from({length:16},(_,i)=>'<button data-action="'+(i%actions.length)+'"><span>'+actions[i%actions.length][0]+'</span>'+actions[i%actions.length][1]+'</button>').join('')+'</div></div>'}
 else{
 const at=(r,a)=>[185+r*Math.sin(a),185-r*Math.cos(a)];
 const point=p=>p.map(n=>n.toFixed(2)).join(' ');
 let svg='<svg class="radial-svg" viewBox="0 0 370 370" aria-label="三环八方向轮盘示意">';
 for(let ring=0;ring<3;ring++)for(let i=0;i<8;i++){
 const radii=[12,75,120,180],ri=radii[ring],ro=radii[ring+1],a=(i-.5)*Math.PI/4,b=(i+.5)*Math.PI/4;
 const d='M '+point(at(ri,a))+' L '+point(at(ro,a))+' A '+ro+' '+ro+' 0 0 1 '+point(at(ro,b))+' L '+point(at(ri,b))+' A '+ri+' '+ri+' 0 0 0 '+point(at(ri,a))+' Z';
 const [x,y]=at((ri+ro)/2,i*Math.PI/4),n=(ring*8+i)%actions.length;
 svg+='<g tabindex="0" role="button" aria-label="第'+(ring+1)+'环 '+['北','东北','东','东南','南','西南','西','西北'][i]+'" data-action="'+n+'"><path d="'+d+'"/><text x="'+x+'" y="'+y+'" text-anchor="middle" dominant-baseline="middle">'+actions[n][1]+'</text></g>';
 }
 stage.innerHTML=svg+'</svg>';
 stage.querySelectorAll('g[data-action]').forEach(g=>g.addEventListener('keydown',e=>{if(e.key==='Enter'||e.key===' '){e.preventDefault();g.dispatchEvent(new MouseEvent('click',{bubbles:true}))}}));
 }
 status.textContent='点击一个动作，看看它可以做什么。';
}
p.addEventListener('click',e=>{let tab=e.target.closest('[data-mode]'),key=e.target.closest('[data-action]');if(tab){mode=tab.dataset.mode;p.querySelectorAll('[data-mode]').forEach(b=>b.setAttribute('aria-pressed',String(b===tab)));draw()}if(key){stage.querySelectorAll('[data-action]').forEach(b=>b.classList.toggle('selected',b===key));let a=actions[+key.dataset.action];status.innerHTML='<b>'+a[1]+'</b> · '+a[2]+'（演示，不执行系统操作）'}});
draw();
}
const original=window.render;
if(typeof original==='function')window.render=function(){original.apply(this,arguments);mount()};
mount();
})();

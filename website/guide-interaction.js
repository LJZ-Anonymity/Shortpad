(function(){
const actions=[['▣','程序','打开常用程序'],['▤','文件','打开常用文件'],['▰','文件夹','打开工作目录'],['↗','网页','打开常用网址'],['⌘','快捷键','发送快捷键'],['✎','文本','输入常用文本']];
function mount(){
const hero=document.querySelector('main .hero');if(!hero)return;
const p=document.createElement('section');p.className='playground';p.innerHTML='<div class="play-head"><strong>动手体验 · 界面示意</strong><div class="play-tabs"><button data-mode="panel" aria-pressed="true">快捷面板</button><button data-mode="wheel" aria-pressed="false">轮盘</button></div></div><div class="play-stage"></div><div class="play-status" aria-live="polite">点击一个动作，看看它可以做什么。</div>';hero.after(p);
let mode='panel';
const stage=p.querySelector('.play-stage'),status=p.querySelector('.play-status');
function draw(){
stage.innerHTML=mode==='panel'?'<div class="mini-panel"><div class="mini-title"><span>桌面动作</span><span>···</span></div><div class="mini-grid">'+actions.map((a,i)=>'<button data-action="'+i+'"><span>'+a[0]+'</span>'+a[1]+'</button>').join('')+'</div></div>':'<div class="wheel-demo"><div class="wheel-center">◉</div>'+actions.map((a,i)=>{let t=(i*60-90)*Math.PI/180;return '<button class="wheel-key" data-action="'+i+'" style="left:'+(50+36*Math.cos(t))+'%;top:'+(50+36*Math.sin(t))+'%"><span>'+a[0]+'</span>'+a[1]+'</button>'}).join('')+'</div>';
status.textContent='点击一个动作，看看它可以做什么。';
}
p.addEventListener('click',e=>{let tab=e.target.closest('[data-mode]'),key=e.target.closest('[data-action]');if(tab){mode=tab.dataset.mode;p.querySelectorAll('[data-mode]').forEach(b=>b.setAttribute('aria-pressed',String(b===tab)));draw()}if(key){stage.querySelectorAll('[data-action]').forEach(b=>b.classList.toggle('selected',b===key));let a=actions[+key.dataset.action];status.innerHTML='<b>'+a[1]+'</b> · '+a[2]+'（演示，不执行系统操作）'}});
draw();
}
const original=window.render;
if(typeof original==='function'){window.render=function(){original.apply(this,arguments);mount()}}
mount();
})();

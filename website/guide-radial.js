(function(){
function mount(){
 const id=location.hash.slice(1),main=document.querySelector('#main');
 if(!['settings-radial'].includes(id)||!main?.querySelector('.settings-options')||main.querySelector('.radial-disclosure'))return;
 const details=document.createElement('details');details.className='radial-disclosure';
 details.innerHTML='<summary>查看轮盘方向示意</summary><div class="radial-stage"></div><p class="radial-status" aria-live="polite">选择扇区查看环与方向。示意图不执行动作。</p>';
 const stage=details.querySelector('.radial-stage'),status=details.querySelector('.radial-status');
 const at=(r,a)=>[185+r*Math.sin(a),185-r*Math.cos(a)].map(n=>n.toFixed(2)).join(' ');
 const dirs=['上','右上','右','右下','下','左下','左','左上'];
 let svg='<svg class="radial-svg" viewBox="0 0 370 370" aria-label="三环八方向轮盘示意">';
 for(let ring=0;ring<3;ring++)for(let i=0;i<8;i++){
 const radii=[12,75,120,180],ri=radii[ring],ro=radii[ring+1],a=(i-.5)*Math.PI/4,b=(i+.5)*Math.PI/4;
 const d='M '+at(ri,a)+' L '+at(ro,a)+' A '+ro+' '+ro+' 0 0 1 '+at(ro,b)+' L '+at(ri,b)+' A '+ri+' '+ri+' 0 0 0 '+at(ri,a)+' Z';
 const label='第 '+(ring+1)+' 环 · '+dirs[i];
 svg+='<g tabindex="0" role="button" aria-label="'+label+'" data-label="'+label+'"><path d="'+d+'"/><text x="'+(185+(ri+ro)/2*Math.sin(i*Math.PI/4))+'" y="'+(185-(ri+ro)/2*Math.cos(i*Math.PI/4))+'" text-anchor="middle" dominant-baseline="middle">'+dirs[i]+'</text></g>';
 }
 stage.innerHTML=svg+'</svg>';
 function select(g){stage.querySelectorAll('g').forEach(x=>{x.classList.toggle('selected',x===g);x.setAttribute('aria-pressed',String(x===g))});status.textContent='选中 '+g.dataset.label+'。在轮盘动作管理中可绑定或继承该槽位。'}
 stage.addEventListener('click',e=>{const g=e.target.closest('g');if(g)select(g)});
 stage.addEventListener('keydown',e=>{if(e.key==='Enter'||e.key===' '){const g=e.target.closest('g');if(g){e.preventDefault();select(g)}}});
 main.querySelector('.settings-options').after(details);
}
const original=window.render;if(typeof original==='function')window.render=function(){original.apply(this,arguments);mount()};mount();
})();

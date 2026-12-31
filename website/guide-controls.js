(function(){
const weights=['Thin','ExtraLight','UltraLight','Light','Normal','Regular','Medium','DemiBold','SemiBold','Bold','ExtraBold','UltraBold','Black','Heavy','ExtraBlack','UltraBlack'];
const colors=['背景','边框','工具栏','工具栏图标','动作按钮','动作按钮鼠标悬浮','空白按钮','空白按钮鼠标悬浮','按钮文字','动作矢量图标','触发键文字','其他矢量图标'];
const controls={
'settings-general':[['开机自动启动 Shortpad','check'],['资源管理器右键菜单 · 添加到 Shortpad','check'],['显示启动完成提示','check'],['面板标题','text','默认'],['左键点击空白按钮时显示创建动作菜单','check'],['面板窗口不显示 Tooltip 提示','check'],['翻页使用循环模式','check'],['启用菜单动画','check'],['鼠标滑动触发距离','number',30,1,200,1,'px'],['鼠标长按触发时间','number',500,30,3000,1,'ms'],['记住设置窗口中最后打开的页面','check'],['启用内存优化','check']],
'settings-trigger':[['按下中键','check'],['按下 X1 键','check'],['按下 X2 键','check'],['Ctrl+中键单击','check'],['Ctrl+右键单击','check'],['长按中键','check'],['长按右键','check'],['按右键移动','check'],['单击 Ctrl 键','check'],['弹出位置','select','系统默认',['系统默认','跟随鼠标','屏幕中心','当前窗口中心','上次弹出位置']]],
'settings-radial':[['启用轮盘菜单','check'],['触发按键','select','-无-',['-无-','中键','右键','X1键','X2键']],['轮盘直径','range',740,543,1480,1,'DIP'],['文字大小','range',12,9,24,1,'DIP'],['超时取消','range',10000,1000,60000,1000,'ms'],['场景','select','全局',['全局','通用','桌面','任务栏']],['槽位动作','select','继承上级',['继承上级','未绑定','文件夹','网页']]],
'settings-blacklist':[['禁用应用示例','text','example.exe'],['开启全屏或最大化禁用','check'],['例外进程示例','text','example.exe']],
'settings-appearance':[['配色方案','select','默认设置',['默认设置','深色主题设置']],['按钮大小','range',60,40,100,0.1,'DIP'],['按钮间隙','range',4,0,10,0.1,'DIP'],['边框宽度','range',1,0,15,0.1,'DIP'],['按钮圆角','range',5,0,40,0.1,'DIP'],...colors.map(n=>[n+'颜色','color','#808080']),['字体 1','text',''],['字体 2','text',''],['字体大小','range',13,4,24,0.1,'DIP'],['字体粗细','select','Normal',weights],['背景图片不透明度','range',1,0,1,0.01,''],['模糊模式','select','无',['无','毛玻璃','无（去除窗口阴影）','毛玻璃（去除窗口阴影）']],['Win11 圆角模式','select','默认',['默认','无','圆角','小圆角']],['自动缩小动作名称文字','check'],['鼠标悬浮时放大按钮','check'],['设置动作图标后隐藏名称','check'],['动作图标显示阴影','check'],['开启预览','check']],
'settings-plugins':[['允许使用此插件','check'],['插件示例','select','示例插件',['示例插件']]],
'settings-mcp':[['启用 MCP 服务','check'],['打开网页','check'],['打开 UWP 应用','check'],['打开文件或文件夹','check'],['执行 URI 协议','check'],['加载插件','check'],['应用访问','select','关闭',['关闭','仅搜索','搜索并启动']],['窗口访问','select','关闭',['关闭','仅搜索','搜索并切换']],['端口','number',37125,1024,65535,1,''],['允许局域网访问','check'],['每分钟最多执行次数','number',60,0,null,1,'']],
'settings-logs':[['日志级别','select','全部级别',['全部级别','信息','警告','错误']],['搜索关键词','text','']],
'settings-about':[['自动检查更新','check']]
};
const state={};
function conflict(key){return (key==='中键'&&state['长按中键'])||(key==='右键'&&(state['长按右键']||state['按右键移动']))}
function mountControls(){
 const d=window.guideDocs.find(x=>x.id===location.hash.slice(1));
 if(!d||!controls[d.id])return;
 const main=document.querySelector('#main');if(!main||main.querySelector('.control-lab'))return;
 const lab=document.createElement('section');lab.className='control-lab';
 lab.innerHTML='<h2>设置交互示例</h2><p>在网页中试调选项，观察控件状态。示例不会修改 Shortpad 的本机设置，初始值仅供演示。</p><div class="lab-fields"></div><div class="lab-footer"><button type="button">重置示例</button><span aria-live="polite">示例已就绪</span></div>';
 const fields=lab.querySelector('.lab-fields'),status=lab.querySelector('.lab-footer span');
 const preview=document.createElement('div');preview.className='lab-appearance-preview';preview.hidden=true;fields.after(preview);
 function updatePreview(){
   if(d.id!=='settings-appearance')return;
   const get=n=>fields.querySelector('[data-name="'+n+'"]');
   preview.hidden=!get('开启预览')?.checked;
   if(preview.hidden)return;
   for(const [key,name,unit] of [['size','按钮大小','px'],['gap','按钮间隙','px'],['radius','按钮圆角','px'],['border','边框宽度','px'],['bg','背景颜色',''],['button','动作按钮颜色',''],['blank','空白按钮颜色',''],['text','按钮文字颜色',''],['font','字体大小','px']])
     preview.style.setProperty('--sample-'+key,get(name).value+unit);
   preview.innerHTML='<div>全局动作 · 预览</div><section>'+Array.from({length:12},(_,i)=>'<span>'+(i<3?(get('设置动作图标后隐藏名称').checked?'◇':['文件夹','网页','程序'][i]):'+')+'</span>').join('')+'</section>';
 }
 function build(){
 fields.replaceChildren();
 for(const spec of controls[d.id]){
 const [name,type,value,extra,high,increment,suffix]=spec;
 const row=document.createElement('label');row.className='lab-row';
 const title=document.createElement('span');title.textContent=name;row.append(title);
 let input;
 if(type==='select'){input=document.createElement('select');for(const v of extra){const o=document.createElement('option');o.textContent=v;input.append(o)}input.value=state[name]??value}
 else {input=document.createElement('input');input.type=type==='check'?'checkbox':type;
 if(type==='check')input.checked=!!state[name];else input.value=state[name]??value??'';
 if(type==='range'||type==='number'){input.min=extra;if(high!==null)input.max=high;input.step=increment}
 }
 input.dataset.name=name;
 if(name==='触发按键'){
   for(const option of input.options)option.disabled=!!conflict(option.value);
   if(input.selectedOptions[0]?.disabled)input.value='-无-';
 }
 if(d.id==='settings-trigger' && ['长按中键','长按右键','按右键移动'].includes(name)){
   const reserved=state['启用轮盘菜单']?state['触发按键']:null;
   input.disabled=(name==='长按中键'?reserved==='中键':reserved==='右键')&&!input.checked;
 }
 const box=document.createElement('span');box.className='lab-input';box.append(input);
 if(type==='range'){const out=document.createElement('output');out.textContent=input.value+' '+suffix;box.append(out);input.addEventListener('input',()=>out.textContent=input.value+' '+suffix)}
  input.addEventListener('input',()=>{
   state[name]=type==='check'?input.checked:input.value;updatePreview();
   status.textContent='已调整：'+name;
   if(['长按中键','长按右键','按右键移动','启用轮盘菜单','触发按键'].includes(name)){
     if(conflict(state['触发按键'])){state['触发按键']='-无-';state['启用轮盘菜单']=false}
     build();status.textContent='已调整：'+name;
   }
 });
 row.append(box);fields.append(row);
 }
 }
 updatePreview();lab.querySelector('button').addEventListener('click',()=>{for(const [name] of controls[d.id])delete state[name];build();updatePreview();status.textContent='示例已重置'});
 build();
 const anchor=main.querySelector('.settings-options');if(anchor)anchor.after(lab);else main.append(lab);
}
const original=window.render;
if(typeof original==='function')window.render=function(){original.apply(this,arguments);mountControls()};
mountControls();
})();

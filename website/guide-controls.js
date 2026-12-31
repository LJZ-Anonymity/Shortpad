(function(){
const controls={
'settings-general':[['开机自动启动 Shortpad','check'],['资源管理器右键菜单','check'],['显示启动完成提示','check'],['面板标题','text','桌面动作'],['空白按钮左键菜单','check',true],['不显示 Tooltip 提示','check'],['翻页使用循环模式','check'],['启用菜单动画','check',true],['鼠标滑动触发距离','range',30,5,100,1,'px'],['鼠标长按触发时间','range',500,100,1500,50,'ms'],['记住最后页面','check'],['启用内存优化','check']],
'settings-trigger':[['按下中键','check',true],['按下 X1 键','check'],['按下 X2 键','check'],['Ctrl+中键单击','check'],['Ctrl+右键单击','check'],['长按中键','check'],['长按右键','check'],['按右键移动','check'],['单击 Ctrl 键','check'],['弹出位置','select','跟随鼠标',['系统默认','跟随鼠标','屏幕中心','当前窗口中心','上次弹出位置']]],
'settings-radial':[['启用轮盘菜单','check'],['触发按键','select','X1',['中键','X1','X2','右键']],['轮盘直径','range',320,160,640,10,'DIP'],['文字大小','range',14,8,32,1,'DIP'],['超时取消','range',3000,500,10000,100,'ms'],['场景','select','全局',['全局','通用','桌面']],['槽位动作','select','继承上级',['继承上级','未绑定','文件夹','网页']]],
'settings-blacklist':[['禁用应用示例','text','example.exe'],['开启全屏或最大化禁用','check'],['例外进程示例','text','example.exe']],
'settings-appearance':[['配色方案','select','默认设置',['默认设置','深色主题设置']],['按钮大小','range',48,24,96,1,'DIP'],['按钮间隙','range',4,0,20,1,'DIP'],['边框宽度','range',1,0,8,1,'DIP'],['按钮圆角','range',8,0,24,1,'DIP'],['背景颜色','color','#303f61'],['字体大小','range',14,8,32,1,'DIP'],['字体粗细','select','Normal',['Light','Normal','Medium','SemiBold','Bold']],['背景不透明度','range',100,0,100,1,'%'],['模糊模式','select','无',['无','毛玻璃','无（去除窗口阴影）','毛玻璃（去除窗口阴影）']],['Win11 圆角模式','select','默认',['默认','无','圆角','小圆角']],['自动缩小动作名称','check'],['悬浮放大按钮','check'],['设置图标后隐藏名称','check'],['动作图标显示阴影','check']],
'settings-plugins':[['允许使用此插件','check'],['插件示例','select','示例插件',['示例插件']]],
'settings-mcp':[['服务连接','check'],['动作权限','select','关闭',['关闭','允许']],['应用访问','select','关闭',['关闭','仅搜索','搜索并启动']],['窗口访问','select','关闭',['关闭','仅搜索','搜索并切换']],['端口','number',8765],['允许局域网访问','check'],['速率限制示例','range',60,1,120,1,'次']],
'settings-logs':[['日志级别','select','全部级别',['全部级别','信息','警告','错误']],['搜索关键词','text','']],
'settings-about':[['自动检查更新','check']]
};
function mountControls(){
 const d=window.guideDocs.find(x=>x.id===location.hash.slice(1));
 if(!d||!controls[d.id])return;
 const main=document.querySelector('#main');if(!main||main.querySelector('.control-lab'))return;
 const lab=document.createElement('section');lab.className='control-lab';
 lab.innerHTML='<h2>设置交互示例</h2><p>在网页中试调选项，观察控件状态。示例不会修改 Shortpad 的本机设置，初始值仅供演示。</p><div class="lab-fields"></div><div class="lab-footer"><button type="button">重置示例</button><span aria-live="polite">示例已就绪</span></div>';
 const fields=lab.querySelector('.lab-fields'),status=lab.querySelector('.lab-footer span');
 function build(){
 fields.replaceChildren();
 for(const spec of controls[d.id]){
 const [name,type,value,extra,high,increment,suffix]=spec;
 const row=document.createElement('label');row.className='lab-row';
 const title=document.createElement('span');title.textContent=name;row.append(title);
 let input;
 if(type==='select'){input=document.createElement('select');for(const v of extra){const o=document.createElement('option');o.textContent=v;input.append(o)}input.value=value}
 else {input=document.createElement('input');input.type=type;
 if(type==='check')input.checked=!!value;else input.value=value??'';
 if(type==='range'){input.min=extra;input.max=high;input.step=increment}
 }
 const box=document.createElement('span');box.className='lab-input';box.append(input);
 if(type==='range'){const out=document.createElement('output');out.textContent=input.value+' '+suffix;box.append(out);input.addEventListener('input',()=>out.textContent=input.value+' '+suffix)}
 input.addEventListener('input',()=>{status.textContent='已调整：'+name});
 row.append(box);fields.append(row);
 }
 }
 lab.querySelector('button').addEventListener('click',()=>{build();status.textContent='示例已重置'});
 build();
 const anchor=main.querySelector('.settings-options');if(anchor)anchor.after(lab);else main.append(lab);
}
const original=window.render;
if(typeof original==='function')window.render=function(){original.apply(this,arguments);mountControls()};
mountControls();
})();

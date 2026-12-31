(function(){
const esc=s=>String(s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const flow=(...items)=>'<div class="fig-flow">'+items.map((s,i)=>(i?'<span class="fig-arrow" aria-hidden="true">→</span>':'')+'<span class="fig-node">'+esc(s)+'</span>').join('')+'</div>';
const fields=(...pairs)=>'<div class="fig-fields">'+pairs.map(([k,v])=>'<div><span>'+esc(k)+'</span><span class="fig-value">'+esc(v)+'</span></div>').join('')+'</div>';
const menu=(...items)=>'<div class="fig-menu">'+items.map(([n,active])=>'<div class="'+(active?'fig-selected':'')+'">'+esc(n)+'</div>').join('')+'</div>';
const tree=(...items)=>'<div class="fig-tree">'+items.map(([n,level,detail])=>'<div style="--level:'+level+'"><strong>'+esc(n)+'</strong><span>'+esc(detail)+'</span></div>').join('')+'</div>';
const table=(heads,rows)=>'<div class="fig-table"><table><thead><tr>'+heads.map(s=>'<th>'+esc(s)+'</th>').join('')+'</tr></thead><tbody>'+rows.map(r=>'<tr>'+r.map(s=>'<td>'+esc(s)+'</td>').join('')+'</tr>').join('')+'</tbody></table></div>';
const keys=(...pairs)=>'<div class="fig-keys">'+pairs.map(([k,v])=>'<div><kbd>'+esc(k)+'</kbd><span>'+esc(v)+'</span></div>').join('')+'</div>';
const figures={
 panel:()=>'<div class="fig-panel"><strong>全局动作</strong><div class="fig-grid">'+Array.from({length:12},(_,i)=>'<span>'+(['文件夹','网页','程序'][i]||'·')+'</span>').join('')+'</div><strong>通用动作</strong><div class="fig-grid">'+Array.from({length:16},(_,i)=>'<span>'+(['文档','工具'][i]||'·')+'</span>').join('')+'</div></div>',
 start:()=>flow('下载发布包','完整解压','运行 Shortpad.exe','查看面板触发'),
 trigger:()=>keys(['中键','按下中键'],['X1 / X2','鼠标侧键'],['Ctrl','单击 Ctrl 键'],['右键','长按或移动']),
 action:()=>menu(['启动软件'],['打开文件'],['打开文件夹'],['打开网址',true],['执行命令'],['加载插件']),
 files:()=>fields(['目标','C:\\Work'],['管理目标与参数','目标 / 参数 / 工作目录'],['窗口状态','普通 / 最小化 / 最大化']),
 web:()=>fields(['动作名称','项目文档'],['网址','https://example.com']),
 command:()=>flow('命令或脚本','参数','执行命令动作'),
 pages:()=>tree(['动作页 1',0,'常用工具'],['动作页 2',0,'项目文件'],['打开动作页',1,'跳转到指定页']),
 scene:()=>tree(['全局',0,'所有场景可访问'],['通用',1,'共享动作'],['桌面 / 应用场景',2,'场景专用动作']),
 search:()=>keys(['关键词','搜索动作'],['# /app','搜索应用'],['@ /win','搜索窗口'],['/','选择搜索范围']),
 radial:()=>flow('按住触发键','移动鼠标','选择方向','松开执行'),
 'radial-actions':()=>tree(['全局槽位',0,'基础绑定'],['通用槽位',1,'继承或覆盖全局'],['场景槽位',2,'继承或覆盖通用']),
 sequence:()=>flow('步骤 1 · 打开文件','步骤 2 · 运行命令','步骤 3 · 显示结果'),
 text:()=>fields(['文本片段','示例文字'],['目标位置','当前输入框']),
 appearance:()=>fields(['按钮大小','调整尺寸'],['按钮间隙','调整间距'],['按钮圆角','调整边角'],['背景图片不透明度','0–1']),
 general:()=>table(['常规选项','作用'],[['开机自动启动','登录 Windows 后启动'],['循环翻页','末页继续翻回首页'],['启用菜单动画','菜单淡入淡出']]),
 explorer:()=>flow('文件右键','添加到 Shortpad','选择空槽位','确认创建'),
 blacklist:()=>table(['规则','效果'],[['禁用应用','指定进程禁用'],['全屏或最大化禁用','匹配窗口状态时禁用'],['例外进程','全屏或最大化时仍启用']]),
 plugins:()=>flow('索引安装与恢复','检查插件来源','允许使用此插件','按需启动宿主'),
 mcp:()=>flow('客户端配置','MCP 服务','权限检查','动作调用记录'),
 permissions:()=>table(['访问范围','可选权限'],[['应用','关闭 / 仅搜索 / 搜索并启动'],['窗口','关闭 / 仅搜索 / 搜索并切换'],['单动作','按动作禁用或允许']]),
 backup:()=>flow('导出配置','保存 .spbackup','导入配置','重启生效'),
 updates:()=>flow('关于 Shortpad','检查更新','查看发布页'),
 logs:()=>fields(['级别','全部级别 / 信息 / 警告 / 错误'],['关键词','筛选日志'],['记录详情','查看或复制']),
 icons:()=>flow('编辑动作','选择图标','确认','保存动作'),
 import:()=>table(['操作','结果'],[['复制','保留原动作'],['剪切','粘贴后移动动作'],['删除','移除槽位内容']]),
 troubleshoot:()=>flow('检查运行状态','检查触发设置','检查黑名单','查看日志'),
 'settings-general':()=>fields(['面板标题','自定义标题'],['鼠标滑动触发距离','像素'],['鼠标长按触发时间','毫秒']),
 'settings-trigger':()=>keys(['中键','按下中键'],['Ctrl + 右键','组合单击'],['长按右键','按住等待触发']),
 'settings-radial':()=>fields(['启用轮盘菜单','复选框'],['触发按键','中键 / 右键 / X1 / X2'],['轮盘直径','DIP'],['超时取消','毫秒']),
 'settings-blacklist':()=>table(['规则','作用范围'],[['添加应用','所选应用'],['添加目录','目录中的程序'],['例外进程','全屏或最大化禁用的例外']]),
 'settings-appearance':()=>fields(['尺寸','按钮大小 / 间隙 / 边框 / 圆角'],['颜色','背景 / 按钮 / 文字'],['字体','字体 1 / 字体 2 / 大小 / 粗细'],['背景图片','路径 / 不透明度']),
 'settings-plugins':()=>menu(['索引安装与恢复',true],['从文件安装'],['打开插件目录'],['刷新']),
 'settings-mcp':()=>tree(['连接',0,'地址、客户端配置、测试连接'],['智能体能做什么',0,'动作类型与单动作权限'],['高级设置',0,'端口、令牌、局域网、速率限制']),
 'settings-logs':()=>fields(['日志级别','全部级别 / 信息 / 警告 / 错误'],['记录详情','选中记录后查看']),
 'settings-about':()=>menu(['应用信息'],['使用情况'],['数据文件夹'],['备份数据',true],['临时文件'])
};
window.guideFigure=function(id){
 const make=figures[id];if(!make)return '';
 const example=window.guideExample?.(id);return '<figure class="guide-figure"><div class="figure-label">'+(example?'可操作示例':'操作示意')+'</div>'+(example||make())+'<figcaption>Shortpad 功能示意 · 示例内容</figcaption></figure>';
};
})();

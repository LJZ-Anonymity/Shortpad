// A diagram of the radial menu, drawn in a fixed coordinate system.
const wheel = document.querySelector('#wheel');
const ns = 'http://www.w3.org/2000/svg';
const svg = document.createElementNS(ns, 'svg');
svg.setAttribute('viewBox', '0 0 400 400');
svg.setAttribute('aria-hidden', 'true');
const icons = [
  '<path d="M3 7h7l2 3h9v10H3z"/>',
  '<rect x="3" y="4" width="18" height="15" rx="2"/><path d="M3 8h18M7 6h1"/>',
  '<path d="M8 5H5v15h14V5h-3M9 3h6v4H9z"/>',
  '<path d="m8 8-5 4 5 4m8-8 5 4-5 4m-2-12-4 16"/>',
  '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M3 9h18"/>',
  '<path d="M4 12h16M12 4v16m-6-2 12-12"/>',
  '<path d="M5 4h14v16H5zM8 8h8m-8 4h8m-8 4h5"/>',
  '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c-5 5-5 13 0 18m0-18c5 5 5 13 0 18"/>'
];
const names = ['文件夹','浏览器','剪贴板','脚本','窗口','工具','文档','网页'];
const point = (r, a) => [200 + r * Math.cos(a), 200 + r * Math.sin(a)];
const fmt = p => p.map(n => n.toFixed(2)).join(' ');
function sector(inner, outer, start, end) {
  return `M ${fmt(point(outer,start))} A ${outer} ${outer} 0 0 1 ${fmt(point(outer,end))} L ${fmt(point(inner,end))} A ${inner} ${inner} 0 0 0 ${fmt(point(inner,start))} Z`;
}
let drawing = '<circle cx="200" cy="200" r="192" fill="none" stroke="#566c58" stroke-dasharray="2 6"/>';
for (let i=0;i<8;i++) {
  const mid = -Math.PI/2 + i*Math.PI/4;
  const start = mid-Math.PI/8+.012, end = mid+Math.PI/8-.012;
  const [x,y] = point(126,mid);
  const active = i===0;
  drawing += `<path d="${sector(63,181,start,end)}" fill="${active?'#c6fa69':'#2b4033'}" stroke="${active?'#dcff9b':'#48604b'}" stroke-width="1.2"/>
    <g transform="translate(${x-13} ${y-21}) scale(1.08)" fill="none" stroke="${active?'#203125':'#d5e6d1'}" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round">${icons[i]}</g>
    <text x="${x}" y="${y+21}" fill="${active?'#203125':'#c0d2bd'}" font-size="11" text-anchor="middle" font-family="Microsoft YaHei, sans-serif">${names[i]}</text>`;
}
drawing += '<circle cx="200" cy="200" r="55" fill="#192b20" stroke="#718768"/><g transform="translate(180 180)" fill="#c6fa69"><rect width="16" height="16" rx="4"/><rect x="24" width="16" height="16" rx="4"/><rect y="24" width="16" height="16" rx="4"/><rect x="24" y="24" width="16" height="16" rx="4"/></g>';
svg.innerHTML = drawing;
wheel.append(svg);

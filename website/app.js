// Illustrative controls for the homepage preview. No application actions are executed.
const glyphs = [
  '<path d="M3 7h7l2 3h9v10H3z"/>',
  '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c-5 5-5 13 0 18m0-18c5 5 5 13 0 18"/>',
  '<path d="M8 5H5v15h14V5h-3M9 3h6v4H9z"/>',
  '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M3 9h18"/>',
  '<path d="m8 8-5 4 5 4m8-8 5 4-5 4m-2-12-4 16"/>',
  '<path d="M5 4h14v16H5zM8 8h8m-8 4h8m-8 4h5"/>',
  '<path d="M4 7h16v13H4zM8 7V4h8v3m-8 5h8"/>',
  '<path d="M4 12h16M12 4v16m-6-2 12-12"/>'
];
const labels = ['文件夹', '浏览器', '剪贴板', '窗口', '脚本', '文档', '工具', '网页'];
const ns = 'http://www.w3.org/2000/svg';
const panel = document.querySelector('#panel-keys');
if (panel) {
  panel.innerHTML = labels.map((label, i) =>
    `<div class="preview-key"><svg viewBox="0 0 24 24" aria-hidden="true">${glyphs[i]}</svg><span>${label}</span></div>`
  ).join('');
}

const wheel = document.querySelector('#wheel');
if (wheel) {
  const svg = document.createElementNS(ns, 'svg');
  svg.setAttribute('viewBox', '0 0 400 400');
  svg.setAttribute('aria-hidden', 'true');
  const point = (r, a) => [200 + r * Math.cos(a), 200 + r * Math.sin(a)];
  let drawing = '<circle cx="200" cy="200" r="190" fill="#25272b" fill-opacity=".91" stroke="#68707c"/>';
  for (const r of [52, 103, 146, 189]) {
    drawing += `<circle cx="200" cy="200" r="${r}" fill="none" stroke="#69717d" stroke-opacity=".65"/>`;
  }
  for (let i = 0; i < 8; i++) {
    const a = -Math.PI / 2 + (i + .5) * Math.PI / 4;
    const [x, y] = point(189, a);
    drawing += `<path d="M200 200 L${x} ${y}" stroke="#69717d" stroke-opacity=".55"/>`;
  }
  for (const [index, radius, angle] of [[0, 78, -Math.PI/4], [1, 125, 0], [2, 167, Math.PI/4], [3, 125, -Math.PI/2]]) {
    const [x, y] = point(radius, angle);
    drawing += `<g transform="translate(${x-10} ${y-12}) scale(.85)" fill="none" stroke="#d9e6ff" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${glyphs[index]}</g>
      <text x="${x}" y="${y+13}" text-anchor="middle" fill="#d1d7e0" font-size="9">${labels[index]}</text>`;
  }
  svg.innerHTML = drawing;
  wheel.append(svg);
}

document.querySelectorAll('[data-preview]').forEach(button => {
  button.addEventListener('click', () => {
    const radial = button.dataset.preview === 'radial';
    document.querySelector('#panel-preview').hidden = radial;
    wheel.hidden = !radial;
    document.querySelectorAll('[data-preview]').forEach(item =>
      item.setAttribute('aria-pressed', String(item === button)));
  });
});

(() => {
  const base = new URL('.', document.currentScript.src);
  const list = document.querySelector('#plugin-list');
  if (!list) return;
  const search = document.querySelector('#search');
  const platform = document.querySelector('#platform');
  const count = document.querySelector('#count');
  const limit = Number(list.dataset.limit) || Infinity;
  const icons = {
    'com.anonymity.ext.emptyrecyclebin': 'assets/recycle-bin.png',
    'com.anonymity.ext.memorycleaner': 'assets/memory-cleaner.png'
  };
  let plugins = [];
  function node(tag, className, text) {
    const el = document.createElement(tag);
    if (className) el.className = className;
    if (text) el.textContent = text;
    return el;
  }
  function githubUrl(value) {
    try {
      const u = new URL(value);
      return u.protocol === 'https:' && u.hostname === 'github.com' && !u.username && !u.password && !u.port ? u.href : null;
    } catch { return null; }
  }
  function link(label, url) {
    const a = node('a', '', label);
    a.href = url;
    a.rel = 'noopener noreferrer';
    return a;
  }
  function render() {
    const q = (search?.value || '').trim().toLowerCase();
    const selectedPlatform = platform?.value || '';
    const filtered = plugins.filter(p =>
      [p.name, p.id, p.author, p.description].join(' ').toLowerCase().includes(q) &&
      (!selectedPlatform || p.versions.some(v => (v.platforms || []).includes(selectedPlatform))));
    if (count) count.textContent = `${filtered.length} 个插件`;
    list.replaceChildren();
    if (!filtered.length) {
      list.append(node('p', '', q || selectedPlatform ? '没有匹配的插件。' : '暂无可展示的插件。'));
      return;
    }
    for (const p of filtered.slice(0, limit)) {
      const versions = selectedPlatform ? p.versions.filter(v => (v.platforms || []).includes(selectedPlatform)) : p.versions;
      const card = node('article', 'plugin-card');
      if (icons[p.id]) {
        const img = node('img');
        img.src = new URL(icons[p.id], base).href;
        img.alt = '';
        card.append(img);
      } else card.append(node('div', 'plugin-fallback', '◇'));
      const info = node('div', 'plugin-info');
      const title = node('div', 'plugin-title');
      title.append(node('h3', '', p.name));
      const version = node('span', 'tag');
      title.append(version);
      const meta = node('p');
      const links = node('div', 'plugin-links');
      const hash = node('details', 'plugin-hash');
      hash.append(node('summary', '', '校验信息'));
      const digest = node('code');
      hash.append(digest);
      const update = release => {
        version.textContent = release.version;
        meta.textContent = `${p.author} · ${(release.platforms || []).join(', ')} · API ≥ ${release.minHostApi}`;
        links.replaceChildren();
        const repo = githubUrl(p.repository), download = githubUrl(release.url);
        if (repo) links.append(link('查看源码 ↗', repo));
        if (download) links.append(link('下载 DLL ↗', download));
        digest.textContent = 'SHA-256: ' + (release.sha256 || '未提供');
      };
      info.append(title, node('p', '', p.description || ''), meta);
      if (limit === Infinity && versions.length > 1) {
        const label = node('label', 'version-select', '版本 ');
        const select = node('select');
        versions.forEach((v, i) => {
          const option = node('option', '', v.version);
          option.value = String(i);
          select.append(option);
        });
        select.addEventListener('change', () => update(versions[Number(select.value)]));
        label.append(select);
        info.append(label);
      }
      info.append(links);
      if (limit === Infinity) info.append(hash);
      update(versions[0]);
      card.append(info);
      list.append(card);
    }
  }
  search?.addEventListener('input', render);
  platform?.addEventListener('change', render);
  fetch(new URL('catalog-status.json', base)).then(r => r.ok ? r.json() : null).then(status => {
    if (!status?.cached || !list) return;
    const notice = node('p', '', '公开索引暂时不可用，当前显示仓库中保存的插件目录，版本信息可能过期。');
    list.before(notice);
  }).catch(() => {});
  fetch(new URL('index.json', base)).then(r => {
    if (!r.ok) throw new Error('index unavailable');
    return r.json();
  }).then(index => {
    if (index.schemaVersion !== 1 || !Array.isArray(index.plugins)) throw new Error('invalid index');
    const revoked = index.revocations || [];
    plugins = index.plugins.filter(p => p && typeof p.name === 'string' && Array.isArray(p.versions))
      .map(p => ({...p, versions:p.versions.filter(v => v && !revoked.some(r =>
        r.sha256 === v.sha256 || (r.id === p.id && r.version === v.version)))
        .sort((a,b) => {
          const av = String(a.version).split('-'), bv = String(b.version).split('-');
          return bv[0].localeCompare(av[0], 'en', {numeric:true}) ||
            Number(av.length > 1) - Number(bv.length > 1) ||
            String(b.version).localeCompare(String(a.version), 'en', {numeric:true});
        })}))
      .filter(p => p.versions.length);
    if (platform) {
      const platforms = new Set(plugins.flatMap(p => p.versions.flatMap(v => v.platforms || [])));
      [...platforms].sort().forEach(value => {
        const option = node('option', '', value);
        option.value = value;
        platform.append(option);
      });
    }
    render();
  }).catch(() => {
    if (count) count.textContent = '';
    list.replaceChildren(node('p', '', '插件索引暂时无法读取，请访问 GitHub 上的公开索引。'));
  });
})();

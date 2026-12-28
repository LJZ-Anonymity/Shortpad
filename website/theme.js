// Apply the saved preference before the page is painted.
(() => {
  const key = 'shortpad-theme';
  const system = window.matchMedia('(prefers-color-scheme: dark)');
  const valid = value => ['system', 'light', 'dark'].includes(value);
  const read = () => {
    try {
      const value = localStorage.getItem(key);
      return valid(value) ? value : 'system';
    } catch { return 'system'; }
  };
  let preference = read();
  function apply() {
    const theme = preference === 'system' ? (system.matches ? 'dark' : 'light') : preference;
    document.documentElement.dataset.theme = theme;
    const meta = document.querySelector('meta[name="theme-color"]');
    if (meta) meta.content = theme === 'dark' ? '#202124' : '#f5f7fb';
    const select = document.querySelector('.theme-switch');
    if (select) select.value = preference;
  }
  apply();
  document.addEventListener('DOMContentLoaded', () => {
    const select = document.querySelector('.theme-switch');
    if (select) select.addEventListener('change', () => {
      if (!valid(select.value)) return;
      preference = select.value;
      try { localStorage.setItem(key, preference); } catch { /* Storage may be unavailable. */ }
      apply();
    });
    apply();
  });
  system.addEventListener('change', () => { if (preference === 'system') apply(); });
  window.addEventListener('storage', event => {
    if (event.key === key || event.key === null) {
      preference = read();
      apply();
    }
  });
})();

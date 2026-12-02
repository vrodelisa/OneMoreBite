// One More Bite — live overlay. Polls the game's local server once a second and redraws on change.
(() => {
  const kind = document.body.dataset.kind === 'donors' ? 'donors' : 'wins';
  const rowsEl = document.getElementById('rows');
  const titleEl = document.getElementById('title');
  const board = document.querySelector('.board');
  const number = new Intl.NumberFormat('ru-RU', { useGrouping: 'always' });
  let lastVersion = null;

  const crown = '<svg viewBox="0 0 64 64" aria-hidden="true"><path d="M8 48 4 18l16 12L32 10l12 20 16-12-4 30z" fill="#ffc83a" stroke="#7a4a0a" stroke-width="4" stroke-linejoin="round"/><rect x="8" y="48" width="48" height="8" rx="3" fill="#f0a91c" stroke="#7a4a0a" stroke-width="4"/></svg>';
  const coin = '<svg viewBox="0 0 64 64" aria-hidden="true"><circle cx="32" cy="32" r="26" fill="#ffc83a" stroke="#7a4a0a" stroke-width="4"/><circle cx="32" cy="32" r="16" fill="none" stroke="#e59a12" stroke-width="4"/></svg>';
  const twig = (cls) => `<svg class="twig ${cls}" viewBox="0 0 120 70" aria-hidden="true">
      <path d="M6 62 C40 52 70 36 112 18" stroke="#6a3d1c" stroke-width="7" fill="none" stroke-linecap="round"/>
      <g class="leaf" transform="translate(60 40)"><path d="M0 0 C10 -22 34 -24 40 -14 C30 -2 12 4 0 0z" fill="#7cc24a" stroke="#3f7a22" stroke-width="2"/></g>
      <g class="leaf b" transform="translate(92 25)"><path d="M0 0 C6 -20 28 -26 36 -16 C28 -2 10 4 0 0z" fill="#8fd255" stroke="#3f7a22" stroke-width="2"/></g>
      <g class="leaf c" transform="translate(36 52) rotate(140)"><path d="M0 0 C8 -18 28 -20 34 -12 C26 -2 10 3 0 0z" fill="#7cc24a" stroke="#3f7a22" stroke-width="2"/></g>
    </svg>`;
  board.insertAdjacentHTML('beforeend', twig('tl') + twig('br'));

  function esc(s) { return String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c])); }

  function avatarHtml(row, i) {
    const initial = [...(row.nick || '?')][0] || '?';
    const fallback = `<span class="fallback">${esc(initial.toUpperCase())}</span>`;
    if (!row.avatar) return `<div class="avatar c${i % 5}">${fallback}</div>`;
    return `<div class="avatar c${i % 5}"><img src="${esc(row.avatar)}" alt="" referrerpolicy="no-referrer"
      onerror="this.parentNode.innerHTML='${fallback.replace(/'/g, "\\'")}'"></div>`;
  }

  function render(data) {
    if (data.title) titleEl.textContent = data.title;
    document.documentElement.lang = data.lang || 'ru';
    const icon = kind === 'donors' ? coin : crown;
    rowsEl.innerHTML = (data.rows || []).slice(0, 5).map((r, i) => `
      <li class="row">
        <div class="place">${r.place}.</div>
        ${avatarHtml(r, i)}
        <div class="nick" title="@${esc(r.nick)}">@${esc(r.nick)}</div>
        <div class="value">${number.format(r.value)}${icon}</div>
      </li>`).join('');
    // a nick that does not fit into two lines scrolls smoothly inside its own field
    rowsEl.querySelectorAll('.nick').forEach(el => {
      if (el.scrollHeight > el.clientHeight + 2) {
        const text = el.textContent;
        el.classList.add('marquee');
        el.innerHTML = `<span class="track"><span>${esc(text)}</span><span>${esc(text)}</span></span>`;
        el.style.setProperty('--dur', Math.max(8, text.length * 0.32) + 's');
      }
    });
  }

  async function tick() {
    try {
      const r = await fetch(`/api/${kind}`, { cache: 'no-store' });
      const data = await r.json();
      if (data.version !== lastVersion) { lastVersion = data.version; render(data); }
    } catch (e) { /* game closed: keep the last picture */ }
    setTimeout(tick, 1000);
  }
  tick();
})();

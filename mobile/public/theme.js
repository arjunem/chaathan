// Loaded before the page is drawn, so the saved theme shows from the first frame.
const THEMES = ['glass', 'ember', 'ocean', 'forest', 'aurora', 'violet', 'ruby', 'neon', 'mono', 'paper', 'sakura', 'matcha'];

function setTheme(name, save) {
  document.documentElement.dataset.theme = name;
  document.querySelector('meta[name="theme-color"]').content = getComputedStyle(document.documentElement).getPropertyValue('--bg').trim();
  if (save) try { localStorage.setItem('theme', name); } catch { /* private window: it lasts until the page closes */ }
}
{
  let saved = null;
  try { saved = localStorage.getItem('theme'); } catch { /* no storage */ }
  setTheme(THEMES.includes(saved) ? saved : 'glass');
}

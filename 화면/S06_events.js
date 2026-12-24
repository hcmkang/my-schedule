// S06 누르기와 화면 이동 - 누른 것을 알맞은 모듈에 넘긴다
import {$, toast} from './S01_base.js';
import {today, toDate, ymd} from './S02_date.js';
import {items, store, attempt} from './S03_store.js';
import {look, view, render, drawCalendar, drawSearch} from './S04_view.js';
import {openForm} from './S05_form.js';

export function setup() {
  $('add').onclick = () => openForm(null, view() === 'calendar' ? look.sel : today());
  $('addDay').onclick = () => openForm(null, look.sel);
  $('main').addEventListener('click', e => {                  // 화면을 다시 그려도 계속 동작하게 한곳에서 받는다
    const o = e.target.closest('[data-open]'), d = e.target.closest('[data-day]');
    if (o) { const x = items.find(i => i.id === o.dataset.open); if (x) openForm(x, o.dataset.date); }
    if (d) { look.sel = d.dataset.day; drawCalendar(); }
  });
  $('main').addEventListener('change', async e => {
    const {done, look:l} = e.target.dataset;
    if (l) { e.target.checked ? look.off.delete(l) : look.off.add(l); render(); }
    if (done) { const box = e.target, v = box.checked; box.disabled = true; const p = await attempt(() => store.update(done, {done:v})); box.disabled = false; if (p) { toast(p); render(); } else toast(v ? '끝낸 일로 표시했습니다.' : '다시 할 일로 바꿨습니다.'); }
  });
  const move = n => { const d = toDate(look.month+'-01'); d.setMonth(d.getMonth()+n); look.month = ymd(d).slice(0,7); look.sel = look.month === today().slice(0,7) ? today() : look.month+'-01'; drawCalendar(); };
  $('prev').onclick = () => move(-1); $('next').onclick = () => move(1);
  $('now').onclick = () => { look.sel = today(); look.month = look.sel.slice(0,7); drawCalendar(); };
  $('q').oninput = drawSearch;
  addEventListener('hashchange', () => render(true));
  let last = today(); setInterval(() => { if (today() !== last) { last = today(); render(); } }, 30000);   // 자정이 지나면 날짜를 바꾼다
}

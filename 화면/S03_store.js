// S03 저장소 연결 - 서버(N03)를 부르는 곳은 이 모듈뿐이다
import {$} from './S01_base.js';
import {clean} from './S02_date.js';

export let items = [], calendars = [], ready = false;
const watchers = [];
export const onChange = f => watchers.push(f);              // 일정이 바뀌면 부를 일
export const calendar = id => calendars.find(c => c.id === id);
export const status = (text, bad) => { $('status').hidden = !text; $('status').textContent = text; $('status').className = bad ? 'bad' : ''; };

// 서버에 한 가지 일을 부탁한다. 안 되면 {status, message}를 던진다
export async function call(method, path, body) {
  let r, data;
  try {
    r = await fetch('/api/'+path, {method, signal:AbortSignal.timeout(10000), headers:{'X-Schedule':'1', ...(body ? {'Content-Type':'application/json'} : {})}, body:body && JSON.stringify(body)});
    data = await r.json();
  } catch { throw {status:0, message:'서버의 답을 받지 못했습니다. 저장되었는지 확인되지 않으니 잠시 뒤 다시 눌러 주세요.'}; }
  if (!r.ok) throw {status:r.status, message:r.status === 401 && ready ? '로그인이 끝났습니다. 적은 내용을 복사해 두고 페이지를 새로 열어 다시 로그인해 주세요.' : data.error};
  return data;
}
// 일을 해 보고, 안 되면 고객이 읽을 안내를 돌려준다. 빈 글이면 성공
export async function attempt(work) {
  try { await work(); return ''; } catch (e) { return typeof e?.status === 'number' ? e.message : '문제가 생겼습니다. 잠시 뒤 다시 해 주세요.'; }
}

// 다른 사람이나 다른 기기에서 바꾼 것을 가져온다. 바뀐 것이 없으면 화면을 건드리지 않는다
let stamp = '', asked = 0, shown = 0;
export async function refresh() {
  const n = ++asked;
  try {
    const r = await call('GET', 'events?stamp='+stamp);
    if (n < shown) return;                                   // 늦게 도착한 옛 답은 버린다
    shown = n;
    status('');
    if (r.same) return;
    stamp = r.stamp; calendars = r.calendars; items = r.events.map(e => clean(e.id, e)); ready = true;
    watchers.forEach(f => f());
  } catch (e) { if (n >= shown) status(e.status === 401 ? '로그인이 끝났습니다. 페이지를 새로 열어 다시 로그인해 주세요.' : '서버에 연결하지 못했습니다. 보이는 일정이 최신이 아닐 수 있습니다.', true); }
}
export function watch() {
  setInterval(() => { if (!document.hidden) refresh(); }, 5000);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) refresh(); });
  return refresh();
}

// 다른 모듈이 쓰는 네 가지 명령. rev는 고치기 시작할 때의 횟수로, 그사이 남이 고쳤는지 알아보는 데 쓴다
export const store = {
  newId: () => 'e' + [...crypto.getRandomValues(new Uint8Array(12))].map(b => b.toString(16).padStart(2, '0')).join(''),
  create: async (id, d) => { await call('POST', 'events', {...d, id}); await refresh(); },
  update: async (id, d, rev) => {
    if (Object.keys(d).join() === 'done') await call('PUT', `events/${id}/done`, d);
    else await call('PATCH', 'events/'+id, {...d, rev});
    await refresh();
  },
  remove: async (id, rev) => { await call('DELETE', 'events/'+id, {rev}); await refresh(); }
};

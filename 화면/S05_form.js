// S05 일정 입력 창 - 저장은 S03에 맡긴다. 같은 검사를 서버(N04)에서도 한다
import {$, KINDS, DOW, FIELDS, esc, toast, ask} from './S01_base.js';
import {today, toDate, korean, on, isDay} from './S02_date.js';
import {items, calendars, calendar, store, attempt} from './S03_store.js';

let editing = null, rev = 0, onDate = '', newId = '', before = '', busy = false;
const kind = () => document.querySelector('[name=kind]:checked').value;
const days = () => [...document.querySelectorAll('[name=dow]:checked')].map(e => +e.value);
const draft = () => ({calendarId:$('calendarId').value, kind:kind(), days:days(), ...Object.fromEntries(FIELDS.map(k => [k,$(k).value]))});

function shape() {                                            // 종류에 맞는 칸만 보여 준다
  const task = kind() === 'task', rep = task ? 'none' : $('repeat').value;
  $('endBox').hidden = task || rep !== 'none'; $('toBox').hidden = $('repBox').hidden = task; $('weekBox').hidden = rep !== 'weekly';
  $('startName').textContent = task ? '마감 날짜 (없어도 됨)' : rep === 'weekly' ? '첫날' : '날짜';
  $('fromName').textContent = task ? '마감 시간' : '시작 시간 (비우면 종일)';
  $('calNote').hidden = !calendar($('calendarId').value)?.shared;
}
function fill(d) {
  document.querySelector(`[name=kind][value=${d.kind}]`).checked = true;
  FIELDS.forEach(k => $(k).value = d[k] || '');
  document.querySelectorAll('[name=dow]').forEach(e => e.checked = d.days.includes(+e.value));
  $('calendarId').value = d.calendarId;
  shape();
}
export function openForm(x, date) {
  editing = x ? x.id : null; rev = x ? x.rev : 0; onDate = date || ''; newId = x ? '' : store.newId();
  const start = date || today(), cal = x && calendar(x.calendarId), can = !x || cal?.write;
  const choices = calendars.filter(c => c.write || c.id === x?.calendarId);
  $('calendarId').innerHTML = choices.map(c => `<option value="${esc(c.id)}">${esc(c.shared ? `${c.org} · ${c.name}` : c.name)}</option>`).join('');
  $('calBox').hidden = choices.length < 2;
  // 새 일정은 언제나 개인 달력이 기본이다. 실수로 모두에게 보이지 않게 한다 (N04)
  fill(x ? {...x, end:x.end === x.start ? '' : x.end} : {calendarId:calendars.find(c => !c.shared).id, kind:'event', title:'', start, repeat:'none', days:[toDate(start).getDay()]});
  before = JSON.stringify(draft());
  $('dlgName').textContent = !x ? '일정 추가' : can ? '일정 고치기' : '일정 보기';
  $('info').hidden = !cal?.shared;
  if (cal?.shared) $('info').textContent = `${x.at.slice(0,16)}에 ${x.by}님이 마지막으로 고쳤습니다.${can ? '' : ' 이 달력은 볼 수만 있습니다.'}`;
  $('fields').disabled = !can; $('save').hidden = !can; $('del').hidden = !x || !can; $('err').hidden = true;
  $('skip').hidden = !(can && x && x.repeat === 'weekly' && x.kind !== 'task' && date && on(x,date));
  $('skip').textContent = date ? `${korean(date)}만 쉬기` : '';
  $('skipBox').innerHTML = x?.skips.length ? `<fieldset><legend>쉬는 날 (누르면 되살립니다)</legend><div class="chips">${[...x.skips].sort().map(s => `<button type="button" data-restore="${s}">${korean(s)}</button>`).join('')}</div></fieldset>` : '';
  $('dlg').showModal(); if (!x) $('title').focus();
}
const fail = (text, id) => { $('err').textContent = text; $('err').hidden = false; if (id) $(id).focus(); $('err').scrollIntoView({block:'nearest'}); };
function check(d) {                                           // 잘못 적은 곳을 찾는다
  const bad = id => $(id).validity.badInput;
  if (!d.title.trim()) return ['제목을 적어 주세요.','title'];
  if (bad('start') || (!d.start && d.kind !== 'task')) return ['날짜를 정해 주세요.','start'];
  if (bad('from')) return ['시간을 끝까지 적거나 비워 주세요.','from'];
  if (d.kind === 'task') return !d.start && d.from ? ['마감 시간을 쓰려면 날짜도 정해 주세요.','start'] : null;
  if (bad('to')) return ['끝 시간을 끝까지 적거나 비워 주세요.','to'];
  if (d.to && !d.from) return ['시작 시간을 적어 주세요.','from'];
  if (d.repeat === 'none' && (bad('end') || (d.end && d.end < d.start))) return ['끝나는 날은 시작 날짜와 같거나 뒤여야 합니다.','end'];
  if (d.to && d.to <= d.from && !(d.repeat === 'none' && d.end > d.start)) return ['끝 시간은 시작 시간보다 뒤여야 합니다.','to'];
  if (d.repeat === 'weekly') {
    if (!d.days.length) return ['요일을 하나 이상 골라 주세요.'];
    if (bad('until') || (d.until && d.until < d.start)) return ['마지막 날은 첫날과 같거나 뒤여야 합니다.','until'];
  }
  return null;
}
async function run(work, done) {                              // 저장하는 동안 두 번 눌리지 않게 한다
  if (busy) return; busy = true; $('save').disabled = true; $('save').textContent = '저장 중';
  const problem = await attempt(work);
  busy = false; $('save').disabled = false; $('save').textContent = '저장';
  if (problem) return fail(problem);                          // 실패해도 창을 닫지 않아 적은 내용이 남는다
  $('dlg').close(); toast(done);
}
async function closeForm() { if (busy) return; if ($('fields').disabled || JSON.stringify(draft()) === before || await ask('적은 내용을 저장하지 않고 닫을까요?','저장하지 않고 닫기')) $('dlg').close(); }

// 처음 한 번: 칸을 만들고 버튼을 잇는다
export function setup() {
  $('types').innerHTML = Object.entries(KINDS).map(([k,n]) => `<label class="${k}"><input type="radio" name="kind" value="${k}">${n}</label>`).join('');
  $('days').innerHTML = [...DOW].map((w,i) => `<label><input type="checkbox" name="dow" value="${i}">${w}</label>`).join('');
  $('form').onsubmit = e => {
    e.preventDefault();
    const d = draft(), problem = check(d); if (problem) return fail(...problem);
    d.title = d.title.trim();
    if (d.kind === 'task') Object.assign(d, {end:d.start, to:'', repeat:'none'});
    if (d.repeat !== 'none' || !d.end) d.end = d.start;
    if (d.repeat !== 'weekly') Object.assign(d, {days:[], until:''});
    const id = editing, r = rev;
    run(() => id ? store.update(id, d, r) : store.create(newId, {...d, skips:[]}), '저장했습니다.');
  };
  $('types').onchange = () => { if (!editing) $('repeat').value = kind() === 'lesson' ? 'weekly' : 'none'; shape(); };
  $('repeat').onchange = $('calendarId').onchange = shape;
  $('start').onchange = () => { if (!editing && isDay($('start').value) && days().length === 1) document.querySelectorAll('[name=dow]').forEach(e => e.checked = +e.value === toDate($('start').value).getDay()); };
  $('cancel').onclick = closeForm;
  $('dlg').oncancel = e => { if (e.target === $('dlg')) { e.preventDefault(); closeForm(); } };
  $('del').onclick = async () => { const x = items.find(i => i.id === editing), id = editing, r = rev;
    const all = x && x.kind !== 'task' && x.repeat !== 'none' ? '되풀이되는 날이 모두 지워집니다. ' : '', shared = x && calendar(x.calendarId)?.shared ? '조직의 모든 구성원에게서 사라집니다. ' : '';
    if (await ask(`"${x?.title || $('title').value}" 일정을 지울까요? ${all}${shared}되돌릴 수 없습니다.`,'지우기')) run(() => store.remove(id, r), '지웠습니다.'); };
  const skips = (change, text) => { const x = items.find(i => i.id === editing), r = rev; if (!x) return fail('이미 지워진 일정입니다.'); run(() => store.update(x.id, {skips:change(x.skips)}, r), text); };
  $('skip').onclick = () => skips(s => [...new Set([...s, onDate])], `${korean(onDate)}은 쉬는 날로 바꿨습니다.`);
  $('skipBox').onclick = e => { const day = e.target.dataset.restore; if (day) skips(s => s.filter(k => k !== day), `${korean(day)} 일정을 되살렸습니다.`); };
}

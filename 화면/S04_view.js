// S04 화면 그리기 (오늘·달력·찾기) - 일정을 읽기만 하고 고치지 않는다
import {$, KINDS, DOW, esc} from './S01_base.js';
import {today, plus, gap, korean, toDate, ymd, list, byTime} from './S02_date.js';
import {items, calendars, calendar, ready} from './S03_store.js';

export const look = {month:today().slice(0,7), sel:today(), off:new Set()};      // 보는 달, 고른 날, 숨긴 종류와 달력
const VIEWS = ['today','calendar','search','org','me'];
const drawers = {};
export const addScreen = (name, draw) => drawers[name] = draw;                   // N01, N02가 자기 화면을 더한다
export const view = () => VIEWS.includes(location.hash.slice(1)) ? location.hash.slice(1) : 'today';
const visible = x => !look.off.has(x.kind) && !look.off.has(x.calendarId);
const time = x => x.from ? x.from+(x.to ? '–'+x.to : '') : x.kind === 'task' ? '' : '종일';
const dday = n => n === 0 ? '오늘' : n > 0 ? `${n}일 남음` : `${-n}일 지남`;

function row(x, date, when, label) {
  const c = calendar(x.calendarId);
  const sub = [x.place, x.kind !== 'task' && x.repeat === 'none' && x.end > x.start ? `${korean(x.start)}부터 ${korean(x.end)}까지` : ''].filter(Boolean).join(', ');
  return `<li class="row ${x.kind}${x.done ? ' done' : ''}">${x.kind === 'task' ? `<label class="check"><input type="checkbox" data-done="${esc(x.id)}" aria-label="${esc(x.title)} 끝냄"${x.done ? ' checked' : ''}></label>` : ''}
  <button class="open" data-open="${esc(x.id)}" data-date="${date}"><span class="when">${esc(when || '시간 없음')}</span><span class="name">${esc(x.title)}${c?.shared ? `<span class="sub cal">${esc(c.org)} · ${esc(c.name)}</span>` : ''}${sub ? `<span class="sub">${esc(sub)}</span>` : ''}</span><span class="kind">${esc(label || KINDS[x.kind])}</span></button></li>`;
}
const ul = (rows, empty) => rows.length ? `<ul>${rows.join('')}</ul>` : `<p class="empty">${empty}</p>`;

function drawToday() {
  const t = today(), all = list(items, t), plans = all.filter(x => x.kind !== 'task'), due = all.filter(x => x.kind === 'task');
  const open = items.filter(x => x.kind === 'task' && !x.done);
  const late = open.filter(x => x.start && x.start < t).sort((a,b) => a.start.localeCompare(b.start));
  const soon = open.filter(x => x.start > t).sort((a,b) => a.start.localeCompare(b.start) || byTime(a,b));
  const free = open.filter(x => !x.start);
  $('sum').textContent = [`오늘 일정 ${plans.length}개`, `오늘 마감 ${due.filter(x => !x.done).length}개`, late.length ? `지난 마감 ${late.length}개` : ''].filter(Boolean).join(', ');
  const week = [];
  for (let n = 1; n <= 7; n++) { const d = plus(t,n); for (const x of list(items, d)) if (x.kind !== 'task') week.push(row(x, d, korean(d), time(x))); }
  $('todayA').innerHTML = `<h2>오늘 일정</h2>${ul(plans.map(x => row(x,t,time(x))), '오늘은 잡힌 일정이 없습니다.')}
    <h2>앞으로 7일</h2>${ul(week, '앞으로 7일 동안 잡힌 일정이 없습니다.')}`;
  $('todayB').innerHTML = `${late.length ? `<h2>지난 마감</h2>${ul(late.map(x => row(x,x.start,korean(x.start),dday(gap(t,x.start)))))}` : ''}
    <h2>오늘 할 일</h2>${ul(due.map(x => row(x,t,x.from ? x.from+'까지' : '오늘까지')), '오늘 마감인 일이 없습니다.')}
    <h2>다가오는 마감</h2>${ul(soon.slice(0,10).map(x => row(x,x.start,korean(x.start),dday(gap(t,x.start)))), '다가오는 마감이 없습니다.')}
    ${soon.length > 10 ? `<p class="sub">그 뒤로 ${soon.length-10}개가 더 있습니다. 찾기에서 볼 수 있습니다.</p>` : ''}
    ${free.length ? `<h2>날짜 없는 할 일</h2>${ul(free.map(x => row(x,'','날짜 없음')))}` : ''}`;
}
export function drawCalendar() {
  const {month, sel} = look, first = month+'-01', d = toDate(first), t = today();
  $('mname').textContent = `${d.getFullYear()}년 ${d.getMonth()+1}월`;
  const from = plus(first,-d.getDay()), last = ymd(new Date(d.getFullYear(),d.getMonth()+1,0));
  const cells = Math.ceil((gap(from,last)+1)/7)*7, some = items.filter(visible);
  let h = [...DOW].map(w => `<div class="dow">${w}</div>`).join('');
  for (let i = 0; i < cells; i++) {
    const day = plus(from,i), here = list(some, day);
    h += `<button class="day${i%7 ? '' : ' sun'}${day.slice(0,7) === month ? '' : ' out'}${day === t ? ' today' : ''}" data-day="${day}" aria-pressed="${day === sel}" aria-label="${korean(day)}, 일정 ${here.length}개"><b>${+day.slice(8)}</b>${here.slice(0,3).map(x => `<span class="${x.kind}">${esc((x.from ? x.from+' ' : '')+x.title)}</span>`).join('')}${here.length > 3 ? `<i>+${here.length-3}</i>` : ''}</button>`;
  }
  const focus = document.activeElement?.dataset?.day;
  $('grid').innerHTML = h;
  if (focus) $('grid').querySelector(`[data-day="${focus}"]`)?.focus();
  $('selname').textContent = korean(sel);
  $('dayList').innerHTML = ul(list(some, sel).map(x => row(x,sel,time(x) || '마감')), '이날은 보여 줄 일정이 없습니다.');
}
export function drawSearch() {
  const q = $('q').value.trim().toLowerCase(), t = today();
  const lastDay = x => x.kind === 'task' ? x.start || '9999' : x.repeat === 'yearly' ? '9999' : x.repeat === 'weekly' ? x.until || '9999' : x.end;
  const hit = items.filter(x => visible(x) && [x.title,x.place,x.memo].join('\n').toLowerCase().includes(q));
  const next = hit.filter(x => lastDay(x) >= t).sort((a,b) => (a.start || '9999').localeCompare(b.start || '9999') || byTime(a,b));
  const past = hit.filter(x => lastDay(x) < t).sort((a,b) => b.start.localeCompare(a.start));
  const line = x => { const every = x.kind === 'task' ? '' : x.repeat === 'weekly' ? '매주 '+[...x.days].sort().map(n => DOW[n]).join('·') : x.repeat === 'yearly' ? '매년 '+korean(x.start).replace(/ \(.*/,'') : '';
    return row(x, every ? '' : x.start, every || (x.start ? korean(x.start,true) : '날짜 없음')); };
  const part = l => `${ul(l.slice(0,200).map(line), '맞는 일정이 없습니다.')}${l.length > 200 ? '<p class="sub">200개까지만 보여 줍니다. 찾을 말을 더 적어 주세요.</p>' : ''}`;
  $('found').innerHTML = `<h2>오늘부터 ${next.length}개</h2>${part(next)}<h2 class="gap">지난 일정 ${past.length}개</h2>${part(past)}`;
}
// 종류와 달력을 골라 보는 칸. 공동 달력이 있을 때만 달력 칸이 나온다
let chipKey = '';
function drawChips() {
  const key = calendars.map(c => c.id+c.name+c.org).join() + [...look.off].join();
  if (key === chipKey) return;
  chipKey = key;
  const chip = (id, name, cls) => `<label class="${cls}"><input type="checkbox" data-look="${esc(id)}"${look.off.has(id) ? '' : ' checked'}>${esc(name)}</label>`;
  for (const id of ['chips1','chips2']) $(id).innerHTML = Object.entries(KINDS).map(([k,n]) => chip(k,n,k)).join('') + (calendars.length > 1 ? calendars.map(c => chip(c.id, c.shared ? `${c.org} · ${c.name}` : c.name, '')).join('') : '');
}
export function render(moved) {
  const v = view();
  for (const n of VIEWS) $('v-'+n).hidden = n !== v;
  document.querySelectorAll('nav a').forEach(a => a.hash === '#'+v ? a.setAttribute('aria-current','page') : a.removeAttribute('aria-current'));
  const d = new Date(); $('date').textContent = `${d.getMonth()+1}월 ${d.getDate()}일 ${DOW[d.getDay()]}요일`;
  if (moved && drawers[v]) drawers[v]();                     // 조직과 내 정보에는 입력칸이 있어, 들어올 때만 그린다
  if (!ready) return;
  drawChips(); drawToday(); if (v === 'calendar') drawCalendar(); if (v === 'search') drawSearch();
}

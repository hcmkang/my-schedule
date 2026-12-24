// S02 날짜와 되풀이 계산 - 화면과 저장소를 건드리지 않는다
// 날짜는 '2026-12-25' 같은 글자로 다룬다
import {DOW, KINDS} from './S01_base.js';
const pad = n => String(n).padStart(2, '0');
export const ymd = d => `${d.getFullYear()}-${pad(d.getMonth()+1)}-${pad(d.getDate())}`;
export const toDate = s => { const [y,m,d] = s.split('-').map(Number); return new Date(y, m-1, d); };
export const plus = (s, n) => { const d = toDate(s); d.setDate(d.getDate()+n); return ymd(d); };
export const gap = (a, b) => Math.round((toDate(b)-toDate(a))/864e5);
export const today = () => ymd(new Date());
export const korean = (s, year) => { const d = toDate(s); return `${year ? d.getFullYear()+'년 ' : ''}${d.getMonth()+1}월 ${d.getDate()}일 (${DOW[d.getDay()]})`; };
export const isDay = s => typeof s === 'string' && /^\d{4}-\d\d-\d\d$/.test(s) && ymd(toDate(s)) === s;
const isTime = s => typeof s === 'string' && /^([01]\d|2[0-3]):[0-5]\d$/.test(s);

// 저장된 자료를 정해진 모양으로 맞춘다
export function clean(id, r) {
  const t = v => typeof v === 'string' ? v : '', day = v => isDay(v) ? v : '';
  const x = {id, kind:Object.hasOwn(KINDS, r.kind) ? r.kind : 'event', title:t(r.title) || '(제목 없음)', start:day(r.start), end:day(r.end), from:isTime(r.from) ? r.from : '', to:isTime(r.to) ? r.to : '',
    repeat:['weekly','yearly'].includes(r.repeat) ? r.repeat : 'none', until:day(r.until), place:t(r.place), memo:t(r.memo), done:r.done === true,
    days:Array.isArray(r.days) ? r.days.filter(n => Number.isInteger(n) && n >= 0 && n < 7) : [], skips:Array.isArray(r.skips) ? r.skips.filter(isDay) : [],
    calendarId:t(r.calendarId), rev:r.rev, by:t(r.by), at:t(r.at)};
  if (!x.end || x.end < x.start) x.end = x.start;
  return x;
}
// 이 일정이 그날에 있는가?
export function on(x, date) {
  if (!x.start || date < x.start) return false;
  if (x.kind === 'task') return x.start === date;
  if (x.repeat === 'weekly') return (!x.until || date <= x.until) && x.days.includes(toDate(date).getDay()) && !x.skips.includes(date);
  if (x.repeat === 'yearly') {
    if (x.start.slice(5) === '02-29' && date.slice(5) === '02-28') return toDate(date.slice(0,4)+'-02-29').getMonth() !== 1;   // 윤년이 아니면 28일
    return x.start.slice(5) === date.slice(5);
  }
  return date <= x.end;
}
export const byTime = (a, b) => a.from.localeCompare(b.from) || a.title.localeCompare(b.title);
export const list = (items, date) => items.filter(x => on(x, date)).sort(byTime);

// S01 기본값과 공통 도구 - 모든 화면 모듈이 함께 쓴다
export const $ = id => document.getElementById(id);
export const KINDS = {lesson:'강의', event:'약속·행사', task:'할 일', personal:'개인'};
export const DOW = '일월화수목금토';
export const FIELDS = ['title','start','end','from','to','repeat','until','place','memo'];
export const ROLES = {owner:'소유자', admin:'관리자', member:'구성원'};
// 입력한 글을 화면 코드로 읽지 않게 한다. 남이 적은 글도 보이므로 절대로 빼지 않는다
export const esc = s => String(s ?? '').replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);

// 아래쪽에 짧은 안내를 보여 준다
let timer;
export function toast(text) { $('toast').textContent = text; $('toast').hidden = false; clearTimeout(timer); timer = setTimeout(() => $('toast').hidden = true, 4000); }

// 되돌리기 어려운 일을 하기 전에 묻는다. 누른 답을 참/거짓으로 돌려준다
let answer = null;
export function ask(text, yes) { $('askText').textContent = text; $('askYes').textContent = yes; $('ask').showModal(); return new Promise(r => answer = r); }
if ($('ask')) {
  $('askYes').onclick = () => { answer?.(true); answer = null; $('ask').close(); };
  $('askNo').onclick = () => $('ask').close();
  $('ask').onclose = () => { answer?.(false); answer = null; };
}

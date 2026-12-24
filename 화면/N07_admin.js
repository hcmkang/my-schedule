// N07 관리자 화면 - 고객의 일정 내용은 서버가 주지 않으므로 여기서도 볼 수 없다
import {$, esc, toast, ask} from './S01_base.js';
async function call(method, path, body) {
  let r, d;
  try { r = await fetch('/api/'+path, {method, headers:{'X-Schedule':'1', ...(body ? {'Content-Type':'application/json'} : {})}, body:body && JSON.stringify(body)}); d = await r.json(); }
  catch { throw {message:'서버에 연결하지 못했습니다.'}; }
  if (!r.ok) throw {status:r.status, message:d.error};
  return d;
}
const table = (heads, rows) => `<table><thead><tr>${heads.map(h => `<th>${h}</th>`).join('')}</tr></thead><tbody>${rows.map(r => `<tr>${r.map(c => `<td>${c}</td>`).join('')}</tr>`).join('')}</tbody></table>`;

async function desk() {
  const [s, orgs, asks, audit] = await Promise.all(['status','orgs','inquiries','audit'].map(p => call('GET', p)));
  $('login').hidden = true; $('desk').hidden = $('out').hidden = false;
  $('state').innerHTML = `<p>켠 때 ${esc(s.started)}, 회원 ${s.users}명, 지난 하루 오류 <b>${s.errors}건</b><br>마지막 백업 ${esc(s.backup) || '없음'}, 보관 중인 백업 ${s.backups}개</p><button id="backup">지금 백업하고 되살려 보기</button><p id="backupSay" role="status"></p>`;
  $('backup').onclick = async e => { e.target.disabled = true; try { const r = await call('POST','backup',{}); $('backupSay').textContent = `되살린 백업의 건수: ${r.restored}`; } catch (x) { toast(x.message); } e.target.disabled = false; };
  $('orgs').innerHTML = table(['이름','요금제','구성원','공동 일정','만든 때',''], orgs.map(o => [esc(o.name), esc(o.plan), o.members, o.events+'건', esc(o.created.slice(0,10)), `<button data-org="${esc(o.id)}" data-name="${esc(o.name)}" data-to="${o.suspended ? '' : 1}">${o.suspended ? '정지 풀기' : '이용 정지'}</button>`]));
  $('asks').innerHTML = asks.map(i => `<form class="box" data-ask="${i.id}"><p class="note">${esc(i.at.slice(0,16))}, ${esc(i.name)} (${esc(i.email)})</p><p class="pre">${esc(i.body)}</p>${i.reply ? `<p class="pre"><b>답변</b> ${esc(i.reply)}</p>` : '<label class="f"><span>답변</span><textarea name="reply" maxlength="2000"></textarea></label><button>답변 보내기</button>'}</form>`).join('') || '<p>문의가 없습니다.</p>';
  $('audit').innerHTML = table(['때','구분','한 사람','한 일','대상'], audit.map(a => [a.at,a.kind,a.who,a.what,a.target].map(esc)));
}
$('orgs').onclick = async e => { const {org, name, to} = e.target.dataset; if (!org || !await ask(`"${name}"의 ${to ? '이용을 정지할까요? 구성원은 공동 일정을 볼 수만 있게 됩니다.' : '정지를 풀까요?'}`, to ? '이용 정지' : '정지 풀기')) return; try { await call('PATCH','orgs/'+org,{suspended:!!to}); await desk(); } catch (x) { toast(x.message); } };
$('asks').onsubmit = async e => { e.preventDefault(); try { await call('PATCH','inquiries/'+e.target.dataset.ask,{reply:e.target.reply.value}); toast('답변을 보냈습니다.'); await desk(); } catch (x) { toast(x.message); } };
$('out').onclick = async () => { try { await call('POST','logout',{}); } catch {} location.reload(); };

async function start() {
  try { return await desk(); } catch (e) { if (e.status !== 401) { $('loginErr').textContent = e.message; } }
  const {setup} = await call('GET','hello');
  let step = setup ? 'code' : 'login';
  const draw = () => { $('login').hidden = false; $('codeBox').hidden = step !== 'code'; $('rest').hidden = step === 'code'; $('keyBox').hidden = step !== 'setup'; $('loginName').textContent = setup ? '첫 직원 만들기' : '직원 로그인'; $('go').textContent = step === 'code' ? '다음' : setup ? '만들기' : '로그인'; };
  draw();
  $('login').onsubmit = async e => {
    e.preventDefault(); $('loginErr').textContent = ''; $('go').disabled = true;
    try {
      const body = {code:$('code').value, email:$('mail').value, password:$('pw').value, otp:$('otp').value};
      if (step === 'code') { $('key').value = (await call('POST','key',body)).key; step = 'setup'; draw(); }
      else { await call('POST', step, body); location.reload(); }
    } catch (x) { $('loginErr').textContent = x.message; }
    $('go').disabled = false;
  };
}
start();

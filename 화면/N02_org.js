// N02 조직과 권한 - 조직 화면. 버튼을 숨기는 것은 편의일 뿐이고, 막는 일은 서버가 한다
import {$, esc, toast, ask, ROLES} from './S01_base.js';
import {call, attempt, refresh} from './S03_store.js';
import {addScreen} from './S04_view.js';

let me, current = '';
export function setupOrg(who) { me = who; addScreen('org', draw); $('v-org').addEventListener('click', click); $('v-org').addEventListener('change', change); $('v-org').addEventListener('submit', submit); }
const select = (value, list, attr) => `<select ${attr}>${list.map(r => `<option value="${r}"${r === value ? ' selected' : ''}>${ROLES[r]}</option>`).join('')}</select>`;

async function draw() {
  const box = $('v-org');
  let o = null;
  const p = await attempt(async () => { me = await call('GET','me'); if (!me.orgs.some(x => x.id === current)) current = me.orgs[0]?.id || ''; if (current) o = await call('GET','orgs/'+current); });
  if (p) { box.innerHTML = `<p class="err">${esc(p)}</p>`; return; }
  const manage = o && o.role !== 'member', owner = o?.role === 'owner';
  box.innerHTML = `${me.orgs.length > 1 ? `<label class="f narrow"><span>조직 고르기</span><select data-do="pick">${me.orgs.map(x => `<option value="${esc(x.id)}"${x.id === current ? ' selected' : ''}>${esc(x.name)}</option>`).join('')}</select></label>` : ''}
  <div class="cols"><div>${!o ? '<h2>조직</h2><p>아직 들어 있는 조직이 없습니다. 조직을 만들거나, 받은 초대 주소를 열어 주세요.</p>' : `
    <h2>${esc(o.name)}</h2><p class="note">내 권한: ${ROLES[o.role]}, 요금제: ${esc(o.plan)}${o.suspended ? '. <b>이용이 정지되어 볼 수만 있습니다.</b>' : ''}</p>
    <h2>구성원 ${o.members.length}명</h2>${o.members.map(m => `<div class="line"><div><b>${esc(m.name)}</b>${m.id === me.id ? ' (나)' : ''}${m.email ? `<div class="note">${esc(m.email)}</div>` : ''}</div><div>${owner ? select(m.role,['owner','admin','member'],`data-do="role" data-id="${esc(m.id)}" aria-label="${esc(m.name)}의 권한"`) : ROLES[m.role]} ${m.id !== me.id && (owner || (manage && m.role === 'member')) ? `<button data-act="kick" data-id="${esc(m.id)}" data-name="${esc(m.name)}">내보내기</button>` : ''}</div></div>`).join('')}
    <h2>공동 달력</h2>${o.calendars.map(c => `<div class="box"><div class="line"><b>${esc(c.name)}</b>${manage ? `<button class="danger" data-act="dropcal" data-id="${esc(c.id)}" data-name="${esc(c.name)}">달력 삭제</button>` : ''}</div>
      <p class="note">소유자와 관리자는 언제나 고칠 수 있습니다. ${manage ? '고칠 수 있는 구성원을 고르세요.' : ''}</p>
      <div class="chips">${o.members.filter(m => m.role === 'member').map(m => manage ? `<label><input type="checkbox" data-do="writer" data-cal="${esc(c.id)}" data-id="${esc(m.id)}"${c.writers.includes(m.id) ? ' checked' : ''}>${esc(m.name)}</label>` : c.writers.includes(m.id) ? `<span>${esc(m.name)}</span>` : '').join('')}</div></div>`).join('')}
    ${manage ? '<form class="line" data-form="calendar"><input name="name" maxlength="40" placeholder="새 달력 이름" aria-label="새 달력 이름"><button>달력 만들기</button></form>' : ''}`}</div>
  <div>${manage ? `<h2>초대하기</h2><form class="box" data-form="invite"><label class="f"><span>권한</span>${select('member',owner ? ['member','admin'] : ['member'],'name="role"')}</label><button>초대 주소 만들기</button><div id="invite" role="status"></div></form>` : ''}
    <h2>새 조직 만들기</h2><form class="box" data-form="org"><label class="f"><span>조직 이름</span><input name="name" maxlength="60"></label><button>만들기</button></form>
    ${o ? `<h2>나가기</h2><div class="box"><button data-act="kick" data-id="${esc(me.id)}" data-name="">이 조직에서 나가기</button></div>` : ''}
    ${owner ? `<h2>조직 삭제</h2><form class="box" data-form="drop"><p>공동 달력과 일정이 모두 지워지고 되돌릴 수 없습니다.</p><label class="f"><span>확인을 위해 조직 이름을 적어 주세요</span><input name="name" maxlength="60" autocomplete="off"></label><button class="danger">조직 삭제</button></form>` : ''}</div></div>`;
}
// 서버에 부탁하고 결과를 알린 뒤 화면을 새로 그린다
async function act(work, done) { const p = await attempt(work); toast(p || done); await draw(); refresh(); }

async function click(e) {
  const b = e.target.closest('[data-act]'); if (!b) return;
  const {id, name} = b.dataset;
  if (b.dataset.act === 'kick' && await ask(name ? `${name}님을 내보낼까요? 바로 공동 일정을 볼 수 없게 됩니다.` : '이 조직에서 나갈까요? 공동 일정을 볼 수 없게 됩니다.', name ? '내보내기' : '나가기')) act(() => call('DELETE',`orgs/${current}/members/${id}`,{}), name ? '내보냈습니다.' : '조직에서 나왔습니다.');
  if (b.dataset.act === 'dropcal' && await ask(`"${name}" 달력을 삭제할까요? 안에 든 일정도 모두 지워지고 되돌릴 수 없습니다.`,'달력 삭제')) act(() => call('DELETE',`orgs/${current}/calendars/${id}`,{}),'달력을 삭제했습니다.');
}
function change(e) {
  const t = e.target, {id, cal} = t.dataset;
  if (t.dataset.do === 'pick') { current = t.value; draw(); }
  if (t.dataset.do === 'role') act(() => call('PATCH',`orgs/${current}/members/${id}`,{role:t.value}),'권한을 바꿨습니다.');
  if (t.dataset.do === 'writer') act(() => call('PUT',`orgs/${current}/writers/${cal}`,{user:id,write:t.checked}), t.checked ? '이제 고칠 수 있습니다.' : '이제 볼 수만 있습니다.');
}
async function submit(e) {
  e.preventDefault();
  const kind = e.target.dataset.form, v = Object.fromEntries(new FormData(e.target));
  if (kind === 'org') { let r; const p = await attempt(async () => r = await call('POST','orgs',{name:v.name})); if (p) return toast(p); current = r.id; toast('조직을 만들었습니다.'); await draw(); refresh(); }
  if (kind === 'calendar') { const p = await attempt(() => call('POST',`orgs/${current}/calendars`,{name:v.name})); if (p) return toast(p); toast('달력을 만들었습니다.'); await draw(); refresh(); }
  if (kind === 'invite') { let r; const p = await attempt(async () => r = await call('POST',`orgs/${current}/invites`,{role:v.role})); if (p) return toast(p); $('invite').innerHTML = `<p class="note">이 주소를 초대할 사람에게 보내세요. 한 사람이 한 번, 7일 안에 쓸 수 있습니다.</p><input readonly aria-label="초대 주소" value="${esc(location.origin)}/#join-${esc(r.code)}">`; $('invite').querySelector('input').select(); }
  if (kind === 'drop') { if (!await ask('조직과 공동 일정을 모두 삭제할까요? 되돌릴 수 없습니다.','조직 삭제')) return; const p = await attempt(() => call('DELETE','orgs/'+current,{name:v.name})); toast(p || '조직을 삭제했습니다.'); if (!p) { await draw(); refresh(); } }
}
// 초대 주소로 들어왔으면 어느 조직인지 보여 주고 묻는다
export async function joinFromLink() {
  const code = location.hash.match(/^#join-([0-9a-f]{32})$/)?.[1]; if (!code) return;
  history.replaceState(null,'','/#org');
  let r; const p = await attempt(async () => r = await call('POST','join',{code}));
  if (p) return toast(p);
  if (!await ask(`"${r.name}"에 ${ROLES[r.role]}(으)로 들어갈까요? 조직의 구성원에게 내 이름이, 관리자에게는 이메일도 보입니다. 개인 일정은 보이지 않습니다.`,'들어가기')) return;
  toast(await attempt(async () => current = (await call('POST','join',{code,yes:true})).id) || '조직에 들어왔습니다.');
}

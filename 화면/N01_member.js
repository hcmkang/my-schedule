// N01 회원과 로그인 - 로그인 화면과 내 정보 화면
import {$, esc, toast, ask} from './S01_base.js';
import {call, attempt} from './S03_store.js';
import {addScreen} from './S04_view.js';

// ───── 로그인과 가입 ─────
export function showDoor(note) {
  let joining = false;
  $('door').hidden = false;
  const invited = location.hash.startsWith('#join-');
  $('doorNote').textContent = note || (invited ? '초대를 받으셨습니다. 로그인하거나 가입하면 조직에 들어갈 수 있습니다.' : ''); $('doorNote').hidden = !$('doorNote').textContent;
  const draw = () => {
    $('doorName').textContent = $('doorGo').textContent = joining ? '가입하기' : '로그인';
    $('doorSwap').textContent = joining ? '이미 가입했으면 로그인' : '처음이면 가입하기';
    $('nameBox').hidden = $('agreeBox').hidden = !joining;
    $('pwName').textContent = joining ? '비밀번호 (10자 이상)' : '비밀번호';
    $('dPw').autocomplete = joining ? 'new-password' : 'current-password';
    $('doorErr').textContent = '';
  };
  $('doorSwap').onclick = () => { joining = !joining; draw(); };
  $('doorForm').onsubmit = async e => {
    e.preventDefault(); $('doorGo').disabled = true; $('doorErr').textContent = '';
    const body = {email:$('dMail').value, password:$('dPw').value, ...(joining ? {name:$('dName').value, agree:$('dAgree').checked, over14:$('dOver').checked} : {})};
    const problem = await attempt(() => call('POST', joining ? 'signup' : 'login', body));
    $('doorGo').disabled = false;
    if (problem) $('doorErr').textContent = problem; else location.reload();
  };
  draw();
}

// ───── 내 정보 ─────
export function setupMe(me) {
  const box = $('v-me');
  addScreen('me', async () => {
    box.innerHTML = `<div class="cols"><div>
      <h2>내 정보</h2><div class="box"><p>${esc(me.name)}<br>${esc(me.email)}</p><button data-me="logout">로그아웃</button></div>
      <h2>비밀번호 바꾸기</h2><form class="box" id="pwForm"><label class="f"><span>지금 비밀번호</span><input id="pwNow" type="password" maxlength="200" autocomplete="current-password"></label>
        <label class="f"><span>새 비밀번호 (10자 이상)</span><input id="pwNext" type="password" maxlength="200" autocomplete="new-password"></label><p class="note">바꾸면 다른 기기는 모두 로그아웃됩니다.</p><button>바꾸기</button></form>
      <h2>내 자료</h2><div class="box"><p>내 정보와 개인 일정을 파일로 받습니다.</p><button data-me="export">내 자료 내려받기</button></div>
      <h2>탈퇴</h2><form class="box" id="leaveForm"><p>개인 일정과 이메일이 바로 지워지고 되돌릴 수 없습니다. 조직의 공동 일정은 남습니다.</p><label class="f"><span>지금 비밀번호</span><input id="leavePw" type="password" maxlength="200" autocomplete="current-password"></label><button class="danger">탈퇴하기</button></form>
    </div><div><h2>문의하기</h2><form class="box" id="askForm"><label class="f"><span>궁금한 점이나 문제</span><textarea id="askBody" maxlength="2000"></textarea></label><p class="note">직원은 고객의 일정을 볼 수 없습니다. 필요한 내용은 직접 적어 주세요.</p><button>보내기</button></form><div id="asks"></div>
      <p><a href="/terms.html" target="_blank">이용약관</a> · <a href="/privacy.html" target="_blank">개인정보 안내</a></p></div></div>`;
    drawAsks();
    $('pwForm').onsubmit = async e => { e.preventDefault(); const p = await attempt(() => call('POST','password',{password:$('pwNow').value,next:$('pwNext').value})); if (!p) e.target.reset(); toast(p || '비밀번호를 바꿨습니다.'); };
    $('askForm').onsubmit = async e => { e.preventDefault(); const p = await attempt(() => call('POST','inquiries',{body:$('askBody').value})); if (!p) { e.target.reset(); drawAsks(); } toast(p || '문의를 보냈습니다.'); };
    $('leaveForm').onsubmit = async e => { e.preventDefault(); const password = $('leavePw').value; if (!await ask('정말 탈퇴할까요? 개인 일정이 모두 지워지고 되돌릴 수 없습니다.','탈퇴하기')) return; const p = await attempt(() => call('POST','leave',{password})); if (p) toast(p); else location.replace('/'); };
  });
  async function drawAsks() {
    let list = []; if (await attempt(async () => list = await call('GET','inquiries'))) return;
    if ($('asks')) $('asks').innerHTML = list.map(i => `<div class="box"><p class="note">${esc(i.at.slice(0,16))}</p><p class="pre">${esc(i.body)}</p>${i.reply ? `<p class="pre"><b>답변</b> ${esc(i.reply)}</p>` : '<p class="note">답변을 기다리는 중입니다.</p>'}</div>`).join('');
  }
  box.addEventListener('click', async e => {
    const act = e.target.dataset.me;
    if (act === 'logout') { const p = await attempt(() => call('POST','logout',{})); if (p) toast(p); else location.replace('/'); }
    if (act === 'export') { let d; const p = await attempt(async () => d = await call('GET','export')); if (p) return toast(p); const a = document.createElement('a'); a.href = URL.createObjectURL(new Blob([JSON.stringify(d,null,2)],{type:'application/json'})); a.download = '내_스케줄_자료.json'; a.click(); setTimeout(() => URL.revokeObjectURL(a.href),10000); }
  });
}

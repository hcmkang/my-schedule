// S07 시작 - 로그인했는지 먼저 확인하고 첫 화면을 그린다
import {$} from './S01_base.js';
import {call, onChange, watch, status} from './S03_store.js';
import {render} from './S04_view.js';
import * as form from './S05_form.js';
import * as events from './S06_events.js';
import {showDoor, setupMe} from './N01_member.js';
import {setupOrg, joinFromLink} from './N02_org.js';

addEventListener('pageshow', e => { if (e.persisted) location.reload(); });   // 로그아웃한 뒤 뒤로 가기로 옛 화면이 보이지 않게
async function start() {
  let me;
  try { me = await call('GET', 'me'); }
  catch (e) { return showDoor(e.status === 401 ? '' : '서버에 연결하지 못했습니다. 서버가 켜져 있는지 확인해 주세요.'); }
  $('app').hidden = false;
  form.setup(); events.setup(); setupMe(me); setupOrg(me);
  onChange(() => { $('add').disabled = false; render(); });
  await joinFromLink();
  render(true);
  status('불러오는 중입니다.');
  watch();
}
start();

# 모듈 문서의 완료 기준을 자동으로 시험한다. 임시 폴더의 지어낸 자료만 쓰고, 실제 자료는 건드리지 않는다.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -Path (Get-ChildItem (Join-Path $PSScriptRoot '서버\*.cs')).FullName -ReferencedAssemblies System.Web.Extensions, System.Core
$자료 = Join-Path ([IO.Path]::GetTempPath()) ("스케줄시험_" + [guid]::NewGuid().ToString('N'))
$고객 = 'http://localhost:8190'; $직원 = 'http://localhost:8191'
$script:성공 = 0; $script:실패 = 0

function New-Person { @{ s = New-Object Microsoft.PowerShell.Commands.WebRequestSession } }
# 요청을 보내고 @{code; data}로 돌려준다
function Send($사람, $방법, $주소, $내용, $머리 = @{ 'X-Schedule' = '1' }, $곳 = $고객) {
    $사람.s.Headers.Clear()
    $p = @{ Uri = "$곳/api/$주소"; Method = $방법; WebSession = $사람.s; UseBasicParsing = $true; Headers = $머리 }
    if ($null -ne $내용) { $p.Body = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json $내용 -Compress -Depth 5)); $p.ContentType = 'application/json' }
    try { $r = Invoke-WebRequest @p; $code = [int]$r.StatusCode; $text = [Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray()) }
    catch [Net.WebException] {
        if (-not $_.Exception.Response) { throw }
        $code = [int]$_.Exception.Response.StatusCode
        $흐름 = $_.Exception.Response.GetResponseStream(); $흐름.Position = 0
        $text = (New-Object IO.StreamReader($흐름, [Text.Encoding]::UTF8)).ReadToEnd()
    }
    @{ code = $code; data = $(try { ConvertFrom-Json $text } catch { $text }); text = $text }
}
function Check($모듈, $이름, $맞음, $실제 = '') {
    if ($맞음) { $script:성공++; Write-Host "  통과  $모듈 $이름" } else { $script:실패++; Write-Host "  실패  $모듈 $이름  [$실제]" -ForegroundColor Red }
}
function New-Id { 'e' + [guid]::NewGuid().ToString('N').Substring(0, 24) }
function Join-Site($이름) {
    $x = New-Person; $x.mail = "$이름@example.com"
    $r = Send $x POST signup @{ email = $x.mail; name = $이름; password = '시험용-비밀번호-1'; agree = $true; over14 = $true }
    if ($r.code -ne 200) { throw "가입 실패: $($r.text)" }
    $x.me = (Send $x GET me).data; $x.cal = (Send $x GET events).data.calendars[0].id; $x
}
function New-Event($달력, $제목, $더 = @{}) { $e = @{ id = New-Id; calendarId = $달력; kind = 'event'; title = $제목; start = '2026-12-28'; end = ''; from = '10:00'; to = '11:00'; repeat = 'none'; until = ''; place = ''; memo = ''; days = @(); skips = @() }; foreach ($k in $더.Keys) { $e[$k] = $더[$k] }; $e }

[Sched.Server]::Start($PSScriptRoot, $자료, 8190, 8191)
try {
    $손님 = New-Person
    Check N01 '로그인 없이 일정을 볼 수 없다' ((Send $손님 GET events).code -eq 401)
    Check N01 '짧은 비밀번호를 막는다' ((Send $손님 POST signup @{ email = 'z@example.com'; name = 'z'; password = 'short'; agree = $true; over14 = $true }).code -eq 400)
    Check N09 '동의 없이 가입할 수 없다' ((Send $손님 POST signup @{ email = 'z@example.com'; name = 'z'; password = 'long-enough-pw'; over14 = $true }).code -eq 400)
    $가 = Join-Site ga; $나 = Join-Site na; $다 = Join-Site da
    Check N01 '같은 이메일로 두 번 가입할 수 없다' ((Send $손님 POST signup @{ email = 'GA@example.com'; name = 'z'; password = 'long-enough-pw'; agree = $true; over14 = $true }).code -eq 409)

    # N03 일정 넣기와 검사
    $e = New-Event $가.cal '개인 <b>상담</b> ''; DROP TABLE users;--' @{ memo = "비밀메모`n둘째 줄" }
    Check N03 '일정을 넣는다' ((Send $가 POST events $e).code -eq 200)
    Check N03 '같은 번호로 다시 보내도 한 건이다' ((Send $가 POST events $e).code -eq 200 -and @((Send $가 GET events).data.events).Count -eq 1)
    $본 = (Send $가 GET events).data
    Check N03 '적은 글이 그대로 돌아온다' ($본.events[0].title -ceq $e.title -and $본.events[0].memo -ceq $e.memo) $본.events[0].title
    Check N03 '바뀐 것이 없으면 같다고 답한다' ((Send $가 GET "events?stamp=$($본.stamp)").data.same -eq $true)
    $잘못 = @(@{ title = ' ' }, @{ start = '2026-02-30' }, @{ start = '' }, @{ from = '11:00'; to = '10:00' }, @{ from = '25:00' }, @{ end = '2026-12-01' }, @{ kind = 'x' }, @{ repeat = 'weekly' }, @{ repeat = 'weekly'; days = @(7) }, @{ memo = 5 }, @{ title = 'x' * 101 })
    $통과 = @($잘못 | Where-Object { (Send $가 POST events (New-Event $가.cal 'x' $_)).code -ne 400 })
    Check N03 '잘못된 자료 11가지를 서버가 막는다' ($통과.Count -eq 0) (ConvertTo-Json $통과 -Compress)
    Check N03 '다른 사이트가 보낸 요청을 막는다' ((Send $가 POST events (New-Event $가.cal 'x') @{}).code -eq 403)
    Check N03 '서버의 다른 파일을 꺼낼 수 없다' ((& { try { (Invoke-WebRequest "$고객/..%2f시작.ps1" -UseBasicParsing).StatusCode } catch { 404 } }) -eq 404)

    # N02 권한
    $조직 = (Send $가 POST orgs @{ name = '보건의료정보관리학과' }).data.id
    $공동 = @((Send $가 GET events).data.calendars | Where-Object shared)[0].id
    $초대 = (Send $가 POST "orgs/$조직/invites" @{ role = 'member' }).data.code
    Check N02 '초대를 받아 들어온다' ((Send $나 POST join @{ code = $초대 }).data.name -eq '보건의료정보관리학과' -and (Send $나 POST join @{ code = $초대; yes = $true }).code -eq 200)
    Check N02 '한 번 쓴 초대는 다시 쓸 수 없다' ((Send $다 POST join @{ code = $초대; yes = $true }).code -eq 404)
    $회의 = New-Event $공동 '학과 회의'; [void](Send $가 POST events $회의)
    $남 = @((Send $다 GET "orgs/$조직").code, (Send $다 PATCH "events/$($회의.id)" @{ title = 'x'; rev = 1 }).code, (Send $다 DELETE "events/$($회의.id)" @{ rev = 1 }).code, (Send $다 POST events (New-Event $공동 'x')).code, (Send $다 PUT "events/$($회의.id)/done" @{ done = $true }).code, (Send $다 POST "orgs/$조직/invites" @{ role = 'member' }).code)
    Check N02 '다른 조직은 번호를 알아도 보거나 고칠 수 없다' (@($남 | Where-Object { $_ -ne 404 }).Count -eq 0) "$남"
    Check N02 '관리자가 아니면 초대할 수 없다' ((Send $나 POST "orgs/$조직/invites" @{ role = 'member' }).code -eq 403)
    Check N02 '스스로 소유자가 될 수 없다' ((Send $나 PATCH "orgs/$조직/members/$($나.me.id)" @{ role = 'owner' }).code -eq 403)
    Check N02 '구성원에게는 남의 이메일을 보여 주지 않는다' (-not (Send $나 GET "orgs/$조직").text.Contains('ga@example.com'))
    Check N02 '소유자가 없어질 수 없다' ((Send $가 DELETE "orgs/$조직/members/$($가.me.id)").code -eq 409)

    # N04 공동 일정
    $나본 = (Send $나 GET events)
    Check N04 '구성원에게 공동 일정이 보인다' (@($나본.data.events.title) -contains '학과 회의')
    Check N04 '남의 개인 일정은 보이지 않는다' (-not $나본.text.Contains('비밀메모') -and -not (Send $다 GET events).text.Contains('비밀메모'))
    Check N04 '남의 개인 일정은 번호를 알아도 고칠 수 없다' ((Send $나 PATCH "events/$($e.id)" @{ title = 'x'; rev = 1 }).code -eq 404)
    Check N04 '쓰기 권한이 없으면 고칠 수 없다' ((Send $나 PATCH "events/$($회의.id)" @{ title = 'x'; rev = 1 }).code -eq 403)
    [void](Send $가 PUT "orgs/$조직/writers/$공동" @{ user = $나.me.id; write = $true })
    Check N04 '허락받으면 고칠 수 있고 상대에게 보인다' ((Send $나 PATCH "events/$($회의.id)" @{ title = '학과 회의 (변경)'; rev = 1 }).code -eq 200 -and @((Send $가 GET events).data.events.title) -contains '학과 회의 (변경)')
    $충돌 = Send $가 PATCH "events/$($회의.id)" @{ title = '덮어쓰기'; rev = 1 }
    Check N03 '두 사람이 함께 고치면 나중 사람에게 알려 준다' ($충돌.code -eq 409 -and $충돌.data.error.Contains('na')) $충돌.text
    $일 = New-Event $공동 '성적 입력' @{ kind = 'task'; from = ''; to = '' }; [void](Send $가 POST events $일); [void](Send $나 PUT "events/$($일.id)/done" @{ done = $true })
    $끝 = { param($x) @((Send $x GET events).data.events | Where-Object id -eq $일.id)[0].done }
    Check N04 '할 일의 끝냄은 사람마다 따로다' ((& $끝 $나) -eq $true -and (& $끝 $가) -eq $false)

    # N07 관리자 화면
    $사 = New-Person; $코드 = [Sched.Admin]::SetupCode()
    Check N07 '설치 번호 없이 직원을 만들 수 없다' ((Send $사 POST key @{ code = 'x' } -곳 $직원).code -eq 403)
    $열쇠 = (Send $사 POST key @{ code = $코드 } -곳 $직원).data.key
    $번호 = [Sched.Admin]::Otp($열쇠, [long][math]::Floor([Sched.Server]::Unix() / 30))
    Check N07 '두 단계 인증 계산이 표준과 같다' ([Sched.Admin]::Otp('GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ', 1) -eq '287082')
    Check N07 '직원을 만든다' ((Send $사 POST setup @{ code = $코드; email = 'staff@example.com'; password = '직원용-비밀번호-1'; otp = $번호 } -곳 $직원).code -eq 200)
    Check N07 '같은 인증 번호로 다시 로그인할 수 없다' ((Send (New-Person) POST login @{ email = 'staff@example.com'; password = '직원용-비밀번호-1'; otp = $번호 } -곳 $직원).code -eq 401)
    Check N07 '고객 계정으로 직원 화면에 들어갈 수 없다' ((Send $가 GET orgs $null -곳 $직원).code -eq 401)
    $모두 = 'status', 'orgs', 'inquiries', 'audit' | ForEach-Object { (Send $사 GET $_ -곳 $직원).text }
    Check N07 '직원 화면 어디에도 일정 내용이 없다' (-not ("$모두" -match '학과 회의|비밀메모|상담|성적 입력'))
    Check N07 '직원이 본 것이 기록에 남는다' ("$모두".Contains('조직 목록 보기'))
    [void](Send $사 PATCH "orgs/$조직" @{ suspended = $true } -곳 $직원)
    Check N07 '정지한 조직은 볼 수만 있다' ((Send $가 POST events (New-Event $공동 'x')).code -eq 403 -and (Send $가 GET events).text.Contains('학과 회의'))
    [void](Send $사 PATCH "orgs/$조직" @{ suspended = $false } -곳 $직원)

    # N08 기록과 백업
    $백업 = (Send $사 POST backup @{} -곳 $직원).data
    $수 = { param($t) ($t -split ', ' | Where-Object { $_ -notlike 'audit*' }) -join ', ' }
    Check N08 '백업을 되살리면 건수가 같다' ((& $수 $백업.now) -eq (& $수 $백업.restored) -and $백업.restored -like 'users 3,*') "$($백업.now) / $($백업.restored)"
    $파일 = [Sched.Ops]::List()[0]
    Check N08 '백업 파일은 열어도 읽을 수 없다' (-not [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes($파일)).Contains('학과') -and -not [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($파일)).Contains('학과'))
    $기록 = Get-ChildItem (Join-Path $자료 '기록') | Get-Content -Encoding UTF8 -Raw
    Check N08 '기록에 일정 내용과 비밀번호가 없다' (-not ($기록 -match '학과 회의|비밀메모|시험용-비밀번호|직원용-비밀번호'))
    Check N08 '접속 기록은 지울 수 없다' ((& { try { [void][Sched.Server]::Db.X('DELETE FROM audit'); $false } catch { $true } }))
    Check N01 '비밀번호가 원래 글자로 저장되지 않는다' ([Sched.Server]::Db.One('SELECT pw FROM users WHERE email=?', @('ga@example.com')).S('pw') -like 'pbkdf2-sha512$210000$*')

    # 내보내기, 탈퇴, 잠금
    [void](Send $가 DELETE "orgs/$조직/members/$($나.me.id)")
    Check N02 '내보낸 구성원은 바로 볼 수 없다' (-not (Send $나 GET events).text.Contains('학과 회의') -and (Send $나 PATCH "events/$($회의.id)" @{ title = 'x'; rev = 2 }).code -eq 404)
    Check N09 '내 자료를 내려받는다' ((Send $가 GET export).text.Contains('비밀메모'))
    Check N01 '하나뿐인 소유자는 탈퇴 전에 안내를 받는다' ((Send $가 POST leave @{ password = '시험용-비밀번호-1' }).code -eq 409)
    [void](Send $가 DELETE "orgs/$조직" @{ name = '보건의료정보관리학과' })
    $옛 = $가.s.Cookies.GetCookies($고객)['schedule'].Value
    Check N01 '탈퇴하면 개인정보와 일정이 지워진다' ((Send $가 POST leave @{ password = '시험용-비밀번호-1' }).code -eq 200 -and $null -eq [Sched.Server]::Db.One('SELECT 1 AS n FROM users WHERE email=?', @('ga@example.com')) -and [Sched.Server]::Db.One('SELECT count(*) AS n FROM events', @()).N('n') -eq 0)
    $훔침 = New-Person; $훔침.s.Cookies.Add((New-Object Net.Cookie('schedule', $옛, '/', 'localhost')))
    Check N01 '탈퇴한 뒤 옛 로그인 표를 쓸 수 없다' ((Send $훔침 GET events).code -eq 401)
    $답 = 1..6 | ForEach-Object { (Send (New-Person) POST login @{ email = 'na@example.com'; password = "틀림$_" }).code }
    Check N01 '다섯 번 틀리면 잠시 막는다' (($답 -join ',') -eq '401,401,401,401,401,429') ($답 -join ',')
    [void](Send $다 POST logout @{})
    Check N01 '로그아웃하면 볼 수 없다' ((Send $다 GET events).code -eq 401)
    Check N08 '시험하는 동안 서버 오류가 없었다' ([Sched.Server]::Db.One("SELECT count(*) AS n FROM audit WHERE kind='오류'", @()).N('n') -eq 0)
}
finally {
    [Sched.Server]::Stop()
    Remove-Item -LiteralPath $자료 -Recurse -Force -ErrorAction SilentlyContinue     # 이 시험이 만든 임시 폴더만 지운다
}
Write-Host "`n통과 $($script:성공)개, 실패 $($script:실패)개"
if ($script:실패) { exit 1 }

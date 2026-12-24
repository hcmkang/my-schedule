# 스케줄 상용판 서버를 켠다. 이 창을 닫으면 서버도 꺼진다.
#   백업에서 되살리기: .\시작.ps1 -되살리기 "자료\백업\백업_날짜.bak"
param([int]$포트 = 8090, [int]$직원포트 = 8091, [string]$자료 = (Join-Path $PSScriptRoot '자료'), [string]$되살리기 = '', [switch]$조용히)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8

# 1. 서버 코드를 번역한다 (윈도우에 들어 있는 C# 번역기)
Add-Type -Path (Get-ChildItem (Join-Path $PSScriptRoot '서버\*.cs')).FullName -ReferencedAssemblies System.Web.Extensions, System.Core

# 2. 백업에서 되살리기: 지금 자료는 지우지 않고 이름을 바꿔 남긴다
if ($되살리기) {
    $백업 = (Resolve-Path -LiteralPath $되살리기).Path
    $db = Join-Path $자료 'schedule.db'
    $새것 = "$db.new"
    [Sched.Ops]::Restore($백업, $자료, $새것)
    $때 = Get-Date -Format 'yyyyMMdd_HHmmss'
    foreach ($끝 in '', '-wal', '-shm') { if (Test-Path -LiteralPath "$db$끝") { Move-Item -LiteralPath "$db$끝" "$db.되살리기전_$때$끝" } }
    Move-Item -LiteralPath $새것 $db
    Write-Host "되살렸습니다. 이전 자료는 'schedule.db.되살리기전_$때' 이름으로 남겨 두었습니다."
}

# 3. 켜기
try { [Sched.Server]::Start($PSScriptRoot, $자료, $포트, $직원포트) }
catch { Write-Host "서버를 켜지 못했습니다. 이미 켜져 있는지 확인하세요.`n$($_.Exception.Message)" -ForegroundColor Red; exit 1 }
try {
    Write-Host "`n스케줄 서버가 켜졌습니다. 쓰는 동안 이 창을 닫지 마세요.`n"
    Write-Host "  고객 화면: http://localhost:$포트"
    Write-Host "  직원 화면: http://localhost:$직원포트"
    $번호 = [Sched.Admin]::SetupCode()
    if ($번호) { Write-Host "  직원 설치 번호: $번호  (직원 화면을 처음 열 때 한 번 적습니다)" }
    Write-Host "`n끄려면 Ctrl+C를 누르거나 이 창을 닫으세요."
    if (-not $조용히) { Start-Process "http://localhost:$포트" }
    while ($true) { Start-Sleep -Seconds 1 }
}
finally { [Sched.Server]::Stop() }

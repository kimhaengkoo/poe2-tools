PoE2 시세 오버레이 (Alt+D)
================================

팝콘(PoBCon)의 "아이템 시세 오버레이" 기능만 따로 떼어 만든 개인용 도구입니다.
게임에서 아이템에 마우스를 올리고 Alt+D → 옵션 자동 체크 → 거래소 최저가 10개 표시.


1. 실행
-------
- PoE2Price.exe 실행 → 작업 표시줄 오른쪽 트레이에 주황색 아이콘이 생깁니다.
- 게임은 "창 모드 전체화면(Windowed Fullscreen)" 또는 창 모드여야 오버레이가 위에 뜹니다.
- 게임에서 아이템 위에 마우스 → Alt+D
  · 시세창이 마우스 옆에 뜨고 바로 검색합니다.
  · 체크/최솟값을 바꾸고 [검색] 또는 Enter로 다시 검색.
  · Esc 또는 창 밖 클릭 → 숨김. 제목 줄을 드래그하면 이동.
  · [웹에서 열기] → 같은 조건으로 거래소 웹페이지 열기.
- 트레이 아이콘 더블클릭(또는 메뉴 "클립보드의 아이템으로 검색"):
  게임에서 Ctrl+C로 복사해 둔 아이템으로 검색 (게임 밖 테스트용).

※ Alt+D는 PoE 창이 앞에 있을 때만 가로챕니다. 다른 프로그램의 Alt+D(브라우저 주소창 등)는 그대로 동작합니다.


2. 서버 / 리그
--------------
- 트레이 아이콘 우클릭 → "서버: 카카오" / "서버: GGG (국제)"
- 리그 → 목록에서 선택 (선택값은 settings.ini에 저장)
- League를 비워 두면 새 리그를 자동 선택. 리그 목록은 30분이 지나면 다음 검색 때 다시 받음
  (새 리그 시작·정식 출시 때 프로그램을 켜 둔 채여도 새 리그로 바뀜)
- 카카오: poe.kakaogames.com / GGG: www.pathofexile.com
- 한글 클라이언트로 GGG 거래소를 써도 베이스·고유 이름은 영문으로 바꿔서 검색합니다.


3. 기본 검색 규칙
-----------------
- 희귀/마법: 일반 속성(분열·훼손 포함) 자동 체크, 최솟값 = 내 수치의 90%
  · "감소"처럼 불리한 옵션, 고정(implicit)·룬·인챈트 옵션은 기본 체크 안 함
  · "물리 피해 7~12 추가"처럼 숫자 두 개는 평균값(9.5) 기준
- 고유: 이름 + 베이스로 검색 (옵션은 필요하면 직접 체크)
- 일반/화폐/기타: 베이스 유형으로 검색
- 회색 줄 = 거래소 스탯과 매칭 안 된 옵션 (체크 불가)
- 같은 문구가 국지/전역 등 여러 스탯 ID에 해당하면 "하나라도 일치(count)"로 검색


4. settings.ini (처음 실행 시 자동 생성, 트레이 메뉴에서 열기)
-------------------------------------------------------------
Server=kakao            kakao | ggg
League=                 리그 ID (트레이에서 고르면 자동 저장)
Status=available        available=즉시구매+온라인, securable=즉시구매만, online=직거래, any=오프라인 포함
MinPercent=90           옵션 최솟값 비율
HideOnFocusLoss=true    창 밖 클릭 시 숨김
RestoreClipboard=true   Alt+D 후 원래 클립보드 복원
AnyWindow=false         true면 PoE가 아니어도 Alt+D 동작 (테스트용)
TimeoutSec=8            거래소 응답 대기 시간
Cookie=                 거래소가 로그인을 요구할 때만: POESESSID=값
                        (브라우저에서 거래소 로그인 후 개발자도구 → 쿠키에서 복사.
                         비밀번호와 같으니 남에게 공유 금지)


5. 문제 해결
------------
- "아이템 정보를 복사하지 못했습니다": 아이템 위에 정확히 마우스를 올렸는지, 게임 창이 앞에 있는지 확인.
- "요청 제한": 거래소 검색 횟수 제한. 표시된 초만큼 기다린 뒤 다시 시도.
  (로그인 Cookie를 넣으면 IP 대신 계정 기준으로 제한이 적용됩니다.)
- "403 / 로그인 필요": settings.ini의 Cookie 설정.
- 리그 목록이 안 뜸: 트레이 → "리그 목록 새로고침", 또는 settings.ini의 League에 직접 입력.
- 새 시즌에 옵션 매칭이 많이 회색으로 나오면 → 6번의 데이터 갱신.


6. 데이터 갱신 (스탯·아이템 이름)
---------------------------------
data\ko, data\en 의 stats.ndjson / items.ndjson 는 Exiled Exchange 2(MIT 라이선스)의 데이터입니다.
(포함된 버전: 2026-09-06 커밋 cca30662)
새 패치 후 매칭이 안 되면 트레이 → "게임 데이터 업데이트 확인"을 누르면 최신 파일을 받아 바꿉니다.
(받은 버전은 data\version.txt에 기록, 예전 파일은 .bak으로 남김)
직접 받을 때는 아래에서 같은 이름으로 덮어쓰면 됩니다.
  https://github.com/Kvan7/Exiled-Exchange-2/tree/master/renderer/public/data/ko
  https://github.com/Kvan7/Exiled-Exchange-2/tree/master/renderer/public/data/en
라이선스 원문: data\LICENSE-ExiledExchange2.txt


7. 소스 수정 / 다시 빌드하기
----------------------------
방법 A) Visual Studio 2022 Community (무료) — 디버깅까지 하려면 추천
  - 설치 시 ".NET 데스크톱 개발" 워크로드 선택
  - PoE2Price.sln 더블클릭 → F5 실행(디버그) / Ctrl+Shift+B 빌드
  - 결과: bin\Debug\PoE2Price.exe (data 폴더는 빌드 때 자동 복사)
  - 화면은 코드로 그리는 방식이라 폼 디자이너(끌어다 놓기)는 쓰지 않습니다.
    배치·크기는 OverlayForm.cs 의 BuildUi() 에서 숫자로 조정.

방법 B) 메모장++ / VS Code 등 아무 편집기
  - src\*.cs 수정 → build.bat 더블클릭 → 같은 폴더에 PoE2Price.exe 생성
  - Windows 기본 .NET Framework 컴파일러(csc.exe)를 쓰므로 설치할 것 없음
  - 주의: 기본 csc는 C# 5 문법까지만 지원 ($"..." 문자열 보간, ?. 연산자 사용 불가)
  - 파일은 UTF-8로 저장 (한글 깨짐 방지)

파일 구성 (src\)
  TrayApp.cs       프로그램 시작, 트레이 메뉴, Alt+D 키보드 훅, 클립보드 캡처
  ItemParser.cs    아이템 텍스트 분석 (일반 복사·상세 복사 둘 다)
  GameData.cs      EE2 데이터 로드, 문구→스탯 ID 매핑
  QueryBuilder.cs  거래소 검색 JSON 생성, 기본 체크/최솟값 규칙
  TradeApi.cs      거래소 API (search/fetch, 요청 제한 처리), 화폐 한글 이름
  OverlayForm.cs   시세창 UI
  Settings.cs      settings.ini 읽기/쓰기
  Native.cs        Win32 API (키 입력, 전면 창 확인)

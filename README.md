# PoE2 도구 모음 (패스 오브 엑자일 2)

게임 중에 쓰는 윈도우용 개인 도구 2개입니다. 카카오 서버(한글 클라이언트)와 GGG 국제 서버를 모두 지원합니다.

| 프로그램 | 단축키 | 하는 일 |
|---|---|---|
| **PoE2Price** (시세 오버레이) | `Alt+D` | 아이템에 마우스를 올리고 누르면 거래소 시세를 바로 보여 줌 |
| **PoE2BuildGuide** (빌드 가이드) | `Alt+B` | 빌드(스킬 젬·패시브 트리·장비·운영·레벨링)를 게임 위에 띄우고, 필수 고유 아이템 시세 합계를 계산 |

## 다운로드

오른쪽 **Releases**에서 zip을 받아 압축을 풀고 `.exe`를 실행하면 됩니다.

- 윈도우 10/11 (기본으로 들어 있는 .NET Framework 4.x 사용, 따로 설치할 것 없음)
- `Program Files` 같은 보호된 폴더 말고, 바탕화면이나 `D:\Games` 같은 곳에 풀어 주세요 (설정·데이터를 프로그램 폴더에 저장합니다)
- 처음 실행하면 윈도우 SmartScreen 경고가 뜰 수 있습니다 → "추가 정보" → "실행"

## PoE2Price — 시세 오버레이

1. 게임에서 아이템에 마우스를 올리고 `Alt+D`
2. 아이템 옵션이 체크박스로 나오고, 거래소 매물 가격이 가격순으로 표시됩니다
3. 체크를 바꾸거나 최솟값을 고치고 다시 검색할 수 있습니다

- 트레이 아이콘 우클릭: 서버(카카오/GGG), 리그 선택, 게임 데이터 업데이트 확인
- 자세한 설명: [PoE2Price/README.txt](PoE2Price/README.txt)

## PoE2BuildGuide — 빌드 가이드

- 탭: 개요 · 스킬 젬(필요 레벨) · 패시브·전직(트리 그림) · 장비·시세 · 운영 · 레벨링 · 액트 진행 · 엔드게임 · 최적화
- **PoB 가져오기**: pobb.in / poe.ninja 링크나 PoB 코드를 넣으면 빌드가 자동으로 만들어집니다 (패시브 노드 이름·효과 한글 변환)
- 운영·레벨링은 탭에서 직접 적고 저장할 수 있습니다
- **게임에 보내기**: 빌드를 게임 안 빌드 플래너(.build)로 저장 → 게임에서 패시브 트리(P) 왼쪽 위 파란 아이콘으로 불러와 트리 경로·젬·장비를 따라갈 수 있습니다
- **게임 위 액트 오버레이**: 게임 로그(KakaoClient.txt / Client.txt)로 지금 지역을 알아채서, 작은 반투명 창에 **길찾기 도식(미니맵)**·힌트·할 일·영구 보상·다음 단계를 보여 줍니다 (액트 진행 탭 [게임 위 오버레이 켜기])
- **데이터 갱신** 버튼: 게임 데이터·젬 정보·캠페인 지역 정보를 최신으로 받습니다
- 자세한 설명: [PoE2BuildGuide/README.txt](PoE2BuildGuide/README.txt)

## 1.0 정식 출시(2026-12-12) 관련

- 프로그램은 그대로 동작하고, 리그는 새 리그로 자동으로 바뀝니다
- 1.0에서 새로 생긴 옵션·아이템 이름은 데이터 제공처(Exiled Exchange 2, Path of Building)가 갱신된 뒤 각 프로그램의 데이터 업데이트 버튼을 누르면 반영됩니다
- 액트 진행·엔드게임 설명과 예시 빌드(돌개바람 잼링 0.5.5)는 0.5 기준입니다

## 직접 빌드하기

각 폴더의 `build.bat`을 실행하면 윈도우에 들어 있는 C# 컴파일러로 `.exe`를 만듭니다 (Visual Studio 필요 없음). Visual Studio로 `.sln`을 열어도 됩니다.

## 게임 규칙 관련

- 게임 메모리를 읽거나 게임 파일을 고치지 않습니다 (액트 오버레이는 게임이 남기는 로그 파일만 읽습니다)
- PoE2Price는 단축키를 누를 때 게임의 아이템 복사(`Ctrl+C`)를 한 번 보내고 클립보드를 읽습니다 (Exiled Exchange 2 같은 기존 시세 도구와 같은 방식)
- 거래소 검색은 공식 거래 사이트에 사람이 검색하는 것과 같은 요청을 보내며, 요청 제한(Rate Limit)을 지킵니다

## 데이터 출처와 라이선스

- 이 저장소의 코드: [MIT](LICENSE)
- 옵션·아이템 이름 데이터: [Exiled Exchange 2](https://github.com/Kvan7/Exiled-Exchange-2) (MIT) — `data/LICENSE-ExiledExchange2.txt`
- 패시브 트리·젬·캠페인 지역 데이터: [Path of Building Community (PoE2)](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2) (MIT) — `PoE2BuildGuide/data/LICENSE-PathOfBuilding.md`
- `PoE2BuildGuide/data/tree/ko_extra.tsv`의 일부 패시브 한글 이름·효과는 공식 번역이 아닌 비공식 번역입니다

이 프로젝트는 Grinding Gear Games 및 카카오게임즈와 관련이 없습니다. Path of Exile은 Grinding Gear Games의 상표입니다.

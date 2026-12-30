# Steam 한글 가상 키보드 (v2.1)

<p align="center"><img src="docs/icon.png" width="120" alt="Steam Korean Virtual Keyboard"></p>

<p align="center">Steam 가상 키보드(OSK) 자판에 <b>한글 자모를 표시</b>하고
<b>한/영 전환(R1)</b>을 도와줍니다. SIX 사용자와 순정 Steam 사용자 모두 지원합니다.</p>

## 이게 뭔가요?

Steam 가상 키보드는 영문 자판만 표시합니다. 이 프로그램은:

- 가상 키보드 페이지에 **한글 자모 표시**(`ㅂㅈㄷㄱ…`, Shift 시 `ㄲㄸㅃㅆ`)를 입힙니다.
- **R1 = 한/영 전환**, **L1 = 표시만 전환**을 추가합니다.
- 스페이스바에 `L1 표시 전환 · R1 한/영 · 한/영` 표시를 붙입니다.

글자를 **어떻게** 넣을지는 환경에 따라 자동으로 고릅니다:

| 환경 | 입력 방식 (자동 선택) | 동작 |
|---|---|---|
| **SIX(Steam Input eXtended)** 사용 중, System Keyboard & Mouse의 Desktop 조건(keyboard) 켜짐 | **SIX** | 글자 입력을 **가로채지 않음**. OSK가 원래 하던 출력 그대로 Steam Input → SIX → VIIPER 가상 USB 키보드의 실제 HID 스캔코드로 나가 한글 IME가 조합됩니다 (쌍자음 포함). |
| **순정 Steam** (SIX 없음/꺼짐) | **순정** | 가상 키보드가 보내는 영문자만 가로채 실제 키 이벤트(`SendInput`)로 다시 보내 한글 IME가 조합되게 합니다. 숫자·기호·특수키는 Steam 원래 경로. |

자동 판별은 SIX의 로컬 API(`api_port`, 기본 5118; `SteamInputExtended.toml` 값 사용)를 읽어
`SystemKeyboardMouse`가 Desktop(`Desktop` / appid `413080` / `*`) 키보드를 리다이렉트하는지 확인합니다.
SIX 파일은 있는데 API에 일시적으로 응답이 없으면 순정으로 잘못 전환하지 않도록 SIX 모드를 유지합니다.

## 시작하기 전에

- Steam CEF 디버그 포트가 필요합니다. 설치 시 Steam 폴더에 **표시 파일 하나**(`.cef-enable-remote-debugging`)를
  만듭니다. Steam은 켤 때만 이 파일을 읽으므로, 설치 후 Steam이 켜져 있었다면 **한 번은 완전히 종료했다가 다시 실행**해야 합니다.
- 이 파일은 Steam 프로그램 자체를 수정하지 않습니다. 지우면 원래대로 돌아갑니다.

## 설치

1. `SteamKoreanKeyboard-2.1.1.zip`을 풀고 `install.cmd` 실행 (필요할 때만 관리자 권한 1회)
2. Steam이 켜져 있었다면 완전히 종료 후 바탕화면의 **`Steam (Korean)`** 실행
3. 설치 위치: `<Steam 폴더>\steam-osk-korean`

## 사용법

### 트레이 메뉴

| 항목 | 설명 |
|---|---|
| **자동 / 수동 / Off** | 한/영 **표시 상태** 관리 방식. 자동 = 창마다 따라감 (TSF 앱은 초기 표시가 틀릴 수 있어 L1로 보정), 수동 = 전역 1개, Off = 주입 해제 |
| **입력 방식 → 자동 (권장)** | SIX면 SIX 방식, 아니면 순정 방식 (기본값) |
| **입력 방식 → SIX** | 글자를 가로채지 않음 (SIX System Keyboard 사용 시) |
| **입력 방식 → 순정** | 영문자만 실제 키 이벤트로 보냄 (SIX 없이 쓰는 일반 Steam) |
| **Windows 시작 시 실행** | 컴퓨터를 켤 때 자동으로 실행 |
| **연결 상태 확인** | Steam 연결, 디버그 포트, SIX 상태, **입력 방식(선택→실제)** 표시 |
| **로그 열기** | 로그 파일을 엽니다 |
| **종료** | 프로그램 종료 |

입력 방식 선택은 `%LOCALAPPDATA%\SteamKoreanKeyboard\settings.ini`에 저장됩니다.

### 키

| 키 | 동작 |
|---|---|
| **R1** | 실제 한/영 전환 (Windows 한/영 키 전송) + 표시 |
| **L1** | 표시만 전환 (입력 상태는 그대로) |
| **L2** | Shift (쌍자음·쌍모음) |
| **CapsLock** | 한글: 쌍자음 잠금 · 영문: 대문자 |

### 게임에서 쓸 때

- 자모 표시는 데스크톱·게임 중 OSK 모두 동일하게 적용됩니다(같은 SP Keyboard 페이지).
- 게임에서도 한글이 조합되게 하려면 SIX 설정의 `systemkeyboardmouse.options`에 그 게임을 추가하세요:
  ```toml
  [[steaminput.systemkeyboardmouse.options]]
  appname = "게임 이름"
  follows_config_appid = true
  type = "keyboard"
  ```
  게임이 Windows IME 입력을 지원해야 조합된 한글이 게임 채팅창에 들어갑니다.
- SIX 없이 게임에서 OSK를 쓴다면 자동/순정 모드 그대로 동작합니다.

## 안 되나요?

### 가상 키보드에 한글이 안 보여요

1. Steam을 완전히 종료했다가 다시 실행했나요? (표시 파일은 Steam이 켤 때만 읽습니다)
2. 트레이 → **연결 상태 확인**에서 `디버그 포트: 연결됨` 확인
3. **가상 키보드가 실제로 열려 있을 때만** 바뀝니다. (OSK를 연 상태에서 확인)
4. Steam 업데이트로 OSK DOM이 바뀌면 라벨만 안 보일 수 있습니다 → `payload.js`의 `[data-key]` 구조 확인

### 한글 자모는 보이는데 글자가 영문으로만 써져요

- 트레이 → **연결 상태 확인**에서 `입력 방식: 자동 → 실제 SIX` 이고
  `SIX System Keyboard: 켜짐 (Desktop 키보드 리다이렉트)` 인지 확인
- SIX 설정 → System Keyboard & Mouse → Desktop 조건(`keyboard`)이 켜져 있어야 합니다
- 또는 트레이 **입력 방식 → 순정**으로 바꿔 보세요 (SIX가 없거나 구조가 다를 때)
- R1으로 한/영 상태를 바꿔 보세요

### 로그

```
%LOCALAPPDATA%\SteamKoreanKeyboard\SteamKoreanKeyboard.log
```

## 삭제

`<Steam 폴더>\steam-osk-korean\uninstall.cmd` 실행
(설치 폴더, 바로가기, 시작 프로그램, `.cef-enable-remote-debugging` 표시 파일 제거. Steam 프로그램 자체는 건드리지 않음)

## 만든 방식

```
Steam 가상 키보드 CEF 페이지 (OSK 전용)
  ├─ payload.js: 자모 CSS/라벨, 스페이스바 표시, L1/R1 (vgp 이벤트) — 모든 모드 공통
  └─ 로컬 HTTP(127.0.0.1:8793, 토큰): /state /flip /hangul (+순정 모드에서만 /key)
        ▲
SteamKoreanKeyboard.exe (.NET Framework 4.8)
  ├─ Steam CEF 타깃 목록에서 '진짜 OSK'만 판별 (Steam UI 번들의 SP_WindowTitle_Keyboard 번역 문자열 + DOM 확인)
  ├─ SIX Desktop Overlay / virtualmenus_uid* / SharedJSContext / Steam UI 페이지는 라벨 주입 대상에서 제외
  ├─ SIX 모드: 글자 출력을 전혀 건드리지 않음. SendInput 은 VK_HANGUL(한/영)뿐
  ├─ 순정 모드: SharedJSContext 한 곳에만 영문자 키 훅 설치 → /key → SendInput(VK+스캔코드)
  └─ 자동 판별: SIX API(기본 5118, TOML api_port)로 Desktop keyboard 리다이렉트 확인
```

- Steam 파일 수정 없음. 드라이버·후킹 없음(순정 모드의 SharedJSContext JS 훅 제외).
- 빌드: `build.cmd` (.NET Framework 4.x `csc.exe`만 사용, 외부 패키지 없음)
- 자체 점검: `SteamKoreanKeyboard.exe --selftest <출력파일>`

## 라이선스

MIT License — `LICENSE`

이 프로젝트는 Valve Corporation 및 SIX와 무관하며, Valve의 공식 소프트웨어가 아닙니다.

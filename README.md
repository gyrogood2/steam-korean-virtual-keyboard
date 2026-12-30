# Steam 한글 가상 키보드 (v2)

<p align="center"><img src="docs/icon.png" width="120" alt="Steam Korean Virtual Keyboard"></p>

<p align="center">Steam 가상 키보드(OSK) 자판에 <b>한글 자모를 표시</b>하고
<b>한/영 전환(R1)</b>을 도와줍니다.</p>

## 이게 뭔가요?

Steam 가상 키보드는 영문 자판만 표시합니다. 이 프로그램은:

- 가상 키보드 페이지에 **한글 자모 표시**(`ㅂㅈㄷㄱ…`, Shift 시 `ㄲㄸㅃㅆ`)를 입힙니다.
- **R1 = 한/영 전환**, **L1 = 표시만 전환**을 추가합니다.
- 스페이스바에 `L1 표시 전환 · R1 한/영 · 한/영` 표시를 붙입니다.

**글자 입력은 가로채지 않습니다.** OSK가 원래 하던 출력 그대로 Steam Input을 타고 나갑니다.
[SIX(Steam Input eXtended)](https://six.steaminputdb.com)의 **System Keyboard & Mouse**가
Desktop에 켜져 있으면, OSK가 보낸 글자는 VIIPER 가상 USB 키보드의 **실제 HID 스캔코드**로
나가서 Windows 한글 IME가 **쌍자음까지 정상 조합**합니다. (이 PC에서 실측 확인)

> ⚠️ SIX System Keyboard가 꺼져 있으면 Steam 기본 OSK 출력은 한글 IME 조합이 제대로
> 되지 않을 수 있습니다. 트레이 → **연결 상태 확인**에서 SIX 상태를 확인하세요.

v1.x와의 차이: v1은 글자를 가로채 헬퍼의 `SendInput`으로 보내서 SIX의 VIIPER 키보드 경로와
충돌했습니다. v2는 그 경로를 **전혀 건드리지 않고**, SIX 데스크톱 가상메뉴/오버레이 페이지도
절대 건드리지 않습니다.

## 시작하기 전에

- Steam CEF 디버그 포트가 필요합니다. 설치 시 Steam 폴더에 **표시 파일 하나**(`.cef-enable-remote-debugging`)를
  만듭니다. Steam은 켤 때만 이 파일을 읽으므로, 설치 후 Steam이 켜져 있었다면 **한 번은 완전히 종료했다가 다시 실행**해야 합니다.
- 이 파일은 Steam 프로그램 자체를 수정하지 않습니다. 지우면 원래대로 돌아갑니다.

## 설치

1. `SteamKoreanKeyboard-2.0.0.zip`을 풀고 `install.cmd` 실행 (필요할 때만 관리자 권한 1회 요청)
2. Steam이 켜져 있었다면 완전히 종료 후 바탕화면의 **`Steam (Korean)`** 실행
3. 설치 위치: `<Steam 폴더>\steam-osk-korean`

## 사용법

### 키

| 키 | 동작 |
|---|---|
| **R1** | 실제 한/영 전환 (Windows 한/영 키 전송) + 표시 |
| **L1** | 표시만 전환 (입력 상태는 그대로) |
| **L2** | Shift (쌍자음·쌍모음) |
| **CapsLock** | 한글: 쌍자음 잠금 · 영문: 대문자 |

### 트레이 메뉴

| 항목 | 설명 |
|---|---|
| **자동** | 창마다 한/영 상태를 따라갑니다 (메모장·탐색기 등 TSF 앱은 초기 표시가 틀릴 수 있음 → L1로 보정) |
| **수동** | 상태를 추적하지 않고 전역 1개로 동작합니다 |
| **Off** | 주입을 해제하고 원래 키보드로 돌아갑니다 |
| **Windows 시작 시 실행** | 컴퓨터를 켤 때 자동으로 실행 |
| **연결 상태 확인** | Steam 연결, 디버그 포트, **SIX System Keyboard 상태** 표시 |
| **로그 열기** | 로그 파일을 엽니다 |
| **종료** | 프로그램 종료 |

## 안 되나요?

### 가상 키보드에 한글이 안 보여요

1. Steam을 완전히 종료했다가 다시 실행했나요? (표시 파일은 Steam이 켤 때만 읽습니다)
2. 트레이 → **연결 상태 확인**에서 `디버그 포트: 연결됨` 확인
3. **가상 키보드가 실제로 열려 있을 때만** 바뀝니다. (OSK를 연 상태에서 확인)
4. Steam 업데이트로 OSK DOM이 바뀌면 라벨만 안 보일 수 있습니다 → `payload.js`의 `[data-key]` 구조 확인

### 한글 자모는 보이는데 글자가 영문으로만 써져요

- 트레이 → **연결 상태 확인** → `SIX System Keyboard: 켜짐 (Desktop 키보드 리다이렉트)` 인지 확인
- SIX 설정 → System Keyboard & Mouse → Desktop 조건(`keyboard`)이 켜져 있어야 합니다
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
  ├─ payload.js: 자모 CSS/라벨, 스페이스바 표시, L1/R1 (vgp 이벤트)
  └─ 로컬 HTTP(127.0.0.1:8793, 토큰): /state /flip /hangul
        ▲
SteamKoreanKeyboard.exe (.NET Framework 4.8)
  ├─ Steam CEF 타깃 목록에서 '진짜 OSK'만 판별 (Steam UI 번들의 SP_WindowTitle_Keyboard 번역 문자열 + DOM 확인)
  ├─ SIX Desktop Overlay / virtualmenus_uid* / SharedJSContext / Steam UI 페이지는 연결조차 하지 않음
  └─ SendInput(VK_HANGUL)만 전송 (한/영 토글), 글자 이벤트는 전혀 보내지 않음
```

- Steam 파일 수정 없음. 드라이버·후킹 없음.
- `ControllerKeyboardSendText` 같은 출력 훅 없음. SharedJSContext를 건드리지 않음.
- 빌드: `build.cmd` (.NET Framework 4.x `csc.exe`만 사용, 외부 패키지 없음)
- 자체 점검: `SteamKoreanKeyboard.exe --selftest <출력파일>`

## 라이선스

MIT License — `LICENSE`

이 프로젝트는 Valve Corporation 및 SIX와 무관하며, Valve의 공식 소프트웨어가 아닙니다.

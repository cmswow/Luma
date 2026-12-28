<div align="center">

# Luma

**고래가 헤엄치는 하늘과 음악이 흐르는 작은 정거장을 Windows 바탕화면에 담았습니다.**

[Windows x64 다운로드](https://github.com/cmswow/Luma/releases/download/v0.6.0/Luma-0.6.0-win-x64.zip) · [설치 방법](#설치하기) · [사용 설명서](docs/guide.md) · [릴리스 노트](https://github.com/cmswow/Luma/releases/tag/v0.6.0)

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="./docs/desktop.png">
  <img src="./docs/desktop.gif" width="864" alt="하늘고래역 C에서 고래가 구름 사이를 헤엄치고 바다와 풀밭이 움직입니다. 왼쪽에는 시계와 날씨, 오른쪽에는 음악 표지판, 아래에는 앱 독이 있습니다.">
</picture>

<sub>하늘고래역 · C &nbsp; / &nbsp; 15 FPS · 24초 반복 &nbsp; / &nbsp; <a href="./docs/desktop.png">고해상도 정지 화면</a> · <a href="./docs/desktop.gif">GIF 보기</a></sub>

<sub>Luma의 기본 장면을 실제 재생 속도로 캡처했습니다. 날씨와 음악 표지판, 앱 독에는 예시 데이터를 사용했습니다.</sub>

</div>

Luma는 사진의 일부에 움직임을 주고 기본 모니터에 적용하는 Windows 앱입니다. 내장 장면에서는 구름이 흘러가고 바다에 노을이 일렁입니다. 마우스를 움직이면 가까운 풀과 먼 하늘이 서로 다른 속도로 따라옵니다.

> **v0.6.0 · 비상업적 연구·평가용**<br>
> 사진 분석에 쓰는 [SegFormer의 이용 조건](Notices/SegFormer-LICENSE.txt)은 비상업적 연구 또는 평가로 한정됩니다. 이 배포본은 해당 용도로 제공합니다.<br>
> 사진 분석은 PC에서 처리합니다. 날씨를 표시할 때는 선택한 도시의 중심 좌표를 [Open-Meteo](https://open-meteo.com/)에 전송합니다.

## 설치하기

**Windows 11 x64 권장** · Windows 10 버전 2004 이상 x64 대상 · WebGL 2 그래픽 가속 필요

1. [릴리스 페이지](https://github.com/cmswow/Luma/releases/tag/v0.6.0)에서 **`Luma-0.6.0-win-x64.zip`**을 받습니다. `Source code`는 직접 빌드할 때 사용합니다.
2. ZIP을 우클릭하고 **모두 압축 풀기**를 선택합니다. `Web`, `Models`, `Audio` 폴더와 DLL은 실행 파일 옆에 그대로 둡니다.
3. 풀어 놓은 폴더에서 **`Luma.exe`**를 실행합니다. 첫 화면에서 **하늘고래역 · C**가 열립니다.
4. 오른쪽 위 **바탕화면에 적용**을 누릅니다. 편집기가 최소화되고 기본 모니터에서 배경이 움직입니다.

실행 파일에는 코드 서명이 없습니다. SmartScreen 경고가 표시되면 보안 설정을 유지하고 [다운로드 출처와 SHA-256 확인 방법](SECURITY.md)을 먼저 확인하세요.

처음 실행할 때 구성 요소가 없다는 메시지가 나오면 아래 항목을 설치한 뒤 다시 실행합니다.

| 필요한 구성 요소 | 다운로드할 항목 |
| --- | --- |
| [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/ko-kr/download/dotnet/10.0) | **.NET 데스크톱 런타임**의 Windows **x64** |
| [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) | **Evergreen Bootstrapper** 또는 **Evergreen Standalone Installer x64** |

**배경을 해제하려면** 작업 표시줄 알림 영역의 Luma 아이콘을 우클릭하고 **배경 해제**를 선택합니다. 아이콘이 보이지 않으면 알림 영역의 **숨겨진 아이콘 표시(∧)**를 엽니다. 기존 Windows 배경은 유지됩니다. 앱을 완전히 닫으려면 **Luma 종료**를 선택합니다. 하늘고래역 C를 적용한 채 종료하면 다음 실행 때 배경과 위젯이 복원됩니다. Windows 시작 프로그램에 자동 등록하지 않습니다.

## 내 사진에 움직임 주기

![Luma 편집기에서 하늘과 구름, 물결, 식물, 머리카락, 고래와 반딧불이 효과를 조절하는 화면](docs/studio.png)

**열기**에서 JPG, PNG 또는 BMP를 선택합니다. Luma가 PC에서 영역과 거리를 분석하면 **영역 편집**으로 움직일 곳을 칠하거나 지울 수 있습니다. **원본 비교**를 누르고 있으면 정지 화면으로 차이를 확인할 수 있습니다. **저장**을 누르면 편집 내용이 `.luma` 프로젝트로 저장됩니다.

| 모드 | 프레임 상한 | 렌더링 해상도 상한 · 긴 변 |
| --- | ---: | ---: |
| 저전력 · 기본 | 15 FPS | 1,280 px |
| 균형 | 24 FPS | 1,920 px |
| 고화질 | 30 FPS | 2,560 px |

기본 모니터가 최대화한 창에 가려지거나 PC가 잠기면 배경 그리기를 쉽니다. 고래의 움직임과 아래의 음악·날씨 위젯은 레이어를 분리한 **하늘고래역 C** 전용입니다.

## 음악과 날씨, 앱 독

- **음악** — 역 표지판의 재생 버튼으로 기본곡 *Afterglow*를 듣거나 앨범 표지를 눌러 내 음악을 선택합니다. Windows 미디어 세션을 지원하는 앱의 재생도 제어할 수 있습니다.
- **날씨** — 시계 아래 도시 이름을 눌러 국내 20개 도시 중 하나를 선택합니다. 기본 도시는 서울입니다. 조회에 실패하면 연결을 확인하고 메뉴에서 **날씨 새로고침**을 선택합니다. 편집기의 **위젯**에서 음악과 날씨를 각각 숨길 수 있습니다.
- **앱 독** — 자주 쓰는 앱을 고정하고 실행 중인 창으로 전환합니다. 아이콘을 우클릭하면 고정 메뉴가 열립니다. Windows 작업 표시줄 설정은 그대로 유지됩니다.

![하늘고래역, 아침 유리, 차콜, 오로라 테마에서 날씨와 표지판, 앱 독이 각각 어떻게 보이는지 비교한 화면](docs/themes.png)

**독 편집 · 테마**에서 고정 앱의 순서, 강조색, 크기와 불투명도를 조절합니다. **저장**을 누르면 독과 위젯에 함께 반영됩니다.

<details>
<summary>고정 앱과 테마 편집 화면 보기</summary>

![독 편집 및 테마 창의 고정 앱 목록, 테마와 강조색, 크기, 불투명도 조절기](docs/dock.png)

</details>

## 자주 묻는 질문

**배경이 보이지 않거나 멈춰 있어요.**<br>
기본 모니터를 가린 창을 최소화하고 트레이에서 배경 재생 상태를 확인합니다. 다른 배경 앱이 같은 모니터를 사용한다면 그 모니터에서 기존 배경을 해제하고 다시 적용합니다.

**편집기부터 다시 열고 싶어요.**<br>
트레이의 **편집기 열기**를 선택합니다. 앱을 완전히 종료한 상태라면 실행 폴더에서 PowerShell로 `.\Luma.exe --editor`를 실행합니다.

**어떻게 업데이트하거나 삭제하나요?**<br>
Luma를 종료한 뒤 새 ZIP을 별도 폴더에 풉니다. 제거할 때는 저장한 프로젝트를 백업하고 기존 실행 폴더를 삭제합니다. 개인 설정과 캐시는 `%LOCALAPPDATA%\LumaMotion`에 남습니다. 이 설정까지 초기화하려는 경우에만 해당 폴더를 삭제합니다.

## 데이터와 이용 조건

사진은 이 PC의 ONNX 모델로 분석합니다. 날씨를 표시하면 선택한 도시의 중심 좌표로 [Open-Meteo](https://open-meteo.com/)에 요청합니다. 날씨 데이터는 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)을 따릅니다. 화면을 공유할 때에는 곡명과 앨범 표지, 실행 중인 앱이 보일 수 있습니다. 개인 사진을 넣은 `.luma` 파일에는 편집용 이미지가 포함됩니다.

[상세 사용법과 단축키](docs/guide.md) · [소스 빌드와 테스트](BUILD.md) · [구성 요소와 라이선스](Notices/Components.md) · [보안 제보](SECURITY.md)
# Luma 소스 빌드

Windows x64, .NET SDK 10 이상, .NET 10 Windows Desktop 대상 팩과 WebView2 런타임을 사용했습니다. 첫 빌드에서 Windows SDK 참조 팩을 NuGet으로 복원합니다. 대상은 net10.0-windows10.0.19041.0입니다. Lib와 Models에 실행에 필요한 라이브러리 및 모델을 동봉했습니다. 모델 이용 조건은 [설치 안내](README.md) 및 [구성 요소 고지](Notices/Components.md)를 참고하세요.

PowerShell에서 소스 폴더를 열고 다음 명령으로 빌드합니다.

    dotnet publish .\Luma.csproj -c Release -o .\bin\Luma-07-Windows -p:DebugType=None
    .\bin\Luma-07-Windows\Luma.exe

## 테스트 전용 빌드

    dotnet publish .\Luma.csproj -c Release -p:DefineConstants=TEST -o .\bin\Luma-QA
    .\bin\Luma-QA\Luma.exe quick
    .\bin\Luma-QA\Luma.exe poses
    .\bin\Luma-QA\Luma.exe migrate
    .\bin\Luma-QA\Luma.exe dock
    .\bin\Luma-QA\Luma.exe perf
    .\bin\Luma-QA\Luma.exe recover
    .\bin\Luma-QA\Luma.exe boards

일반 실행 파일을 닫고 각 테스트가 끝난 뒤 다음 테스트를 시작하세요. quick은 예제 화면을 기록하고 poses는 고래의 동작을 다섯 시점에서 캡처합니다. migrate는 예제 전환과 저장 호환성을 시험합니다. dock은 15 FPS 재생, 앱 독과 상태 영역, 미리보기 해제 및 복귀를 점검합니다. perf는 실제 바탕화면에 연결하지 않는 별도 재생 창을 시험합니다. recover는 출력 폴더의 recover.png(아무 사진)를 사용하며, 실제 바탕화면에 연결한 뒤 바탕화면 연결 끊김과 WebView2 프로세스 종료에서 복구되는지 시험합니다. 화면 꺼짐과 두 번째 실행도 함께 확인합니다. boards는 달빛 바다역의 시계, 날씨와 음악 칸이 그림 속 게시판에 들어가는지 네 가지 테마와 화면 비율별로 캡처합니다. Test.cs는 TEST 빌드에만 포함됩니다. 테스트 출력 폴더에 캡처와 시험 로그, 전용 임시 프로필이 남습니다. Windows 성능 카운터 측정은 별도입니다. 테스트 빌드를 일반 배포용으로 사용하지 마세요.

## 독 통합 시험

    .\bin\Luma-QA\Luma.exe launcher

기존 설정 읽기, 두 독의 드래그 및 취소, 검색과 추가, 순서 보존, 자동 숨김, 트레이 하위 메뉴와 로컬 앱 목록을 검사합니다. 테스트 폴더에는 예시 화면 및 별도의 설정 파일이 생성됩니다. 테스트 결과를 공개할 때에는 캡처를 개별 확인하세요. Windows의 숨겨진 아이콘은 실제 Windows 탐색기에서 따로 확인합니다.

## 위젯 시험

테스트 빌드에 widgets 인수를 주면 실제 날씨 조회와 도시 전환, 음소거된 기본곡 재생, 일시정지, 목록 전환을 확인합니다. session 인수는 별도의 Windows 테스트 미디어 세션을 만듭니다. 이미 다른 미디어 세션이 있으면 제어 시험을 건너뜁니다. 소리를 낼 장치가 없으면 재생 시험을 건너뛰고 로그에 SKIPPED로 남깁니다. 모두 테스트 프로필에서 실행됩니다.

테스트 빌드의 tasks 인수는 실제 창 목록과 별도 시험 창을 사용해 독 편집, 저장, 취소, 그룹, 넘침 메뉴, 복원, 테마와 작은 화면을 확인합니다. 테스트 결과에는 개인 앱 아이콘, 경로, 도시 또는 미디어 정보가 표시될 수 있습니다. 캡처와 로그는 공개 전에 별도로 확인하세요.

## 화질 및 속도 시험

TEST 빌드에서 quality 인수를 전달하면 15 FPS 모드로 처음부터 적용합니다. 0, 4, 8, 12, 16, 20초에 같은 입력으로 그린 RGBA 픽셀의 검사값 두 개와 바이트 합계를 기록합니다. 이어서 그리기 호출 사이의 시간으로 렌더링 속도를 확인하고 일시정지와 복귀를 검사합니다. 브라우저의 그리기 호출 횟수이며 모니터에 실제 표시된 주사 횟수는 별도입니다.

## 기본 장면 사전 계산

기본 원화, 분리 경계, 렌더링 해상도 또는 부동소수점 샘플링 방식이 달라지면 파일을 다시 생성하세요. 일회용 TEST 출력 폴더에서만 Web 폴더의 station15.bin을 제외하고 Luma.exe bake를 실행합니다. 루트에 만들어진 station15.bin을 원본의 Web 폴더에 복사한 후 다시 빌드합니다. 파일이 있을 때와 없을 때 quality 시험 결과를 비교합니다. RGBA 텍스처의 원래 해상도와 정밀도를 유지합니다. 단일 채널로만 읽는 머리카락 마스크에는 R8을 사용합니다. 색을 양자화하지 않으며 바이트 차분과 GZip으로 저장합니다.

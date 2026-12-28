# 보안 및 개인정보 안내

## 배포 파일 확인

[공식 릴리스](https://github.com/cmswow/Luma/releases)에서 Windows ZIP과 `SHA256SUMS.txt`를 함께 받습니다. 다운로드 폴더에서 PowerShell로 다음 명령을 실행해 출력된 SHA-256 값이 목록의 값과 같은지 확인합니다.

```powershell
Get-FileHash .\Luma-0.6.0-win-x64.zip -Algorithm SHA256
Get-Content .\SHA256SUMS.txt
```

값이 다르면 실행하지 마세요. 체크섬은 다운로드한 파일의 일치 여부를 확인하는 수단입니다. 이 버전의 Luma 실행 파일은 코드 서명이 없습니다. Windows 보안 기능을 끄거나 관리자 권한으로 실행할 필요가 없습니다. 출처를 확인할 수 없는 파일은 열지 마세요.

## 개인정보 보호

- `.luma` 프로젝트에는 개인 사진이 들어갈 수 있습니다. `%LOCALAPPDATA%\LumaMotion`에는 편집 세션, WebView2 프로필, 도시 설정 및 고정한 프로그램의 경로가 남을 수 있습니다.
- 음악 표지판에는 Windows에서 재생 중인 미디어 정보가 나타날 수 있습니다. 화면을 공유하기 전에 표지판과 앱 독을 숨기고 알림이나 창 제목을 확인하세요.
- 날씨 기능은 선택한 도시의 중심 좌표로 Open-Meteo에 접속합니다. 날씨 표시를 끄면 이후 자동 조회가 중단됩니다.
- 버그를 신고할 때 전체 로그, 프로젝트 파일, 브라우저 프로필, 사용자 폴더, 인증 정보는 첨부하지 마세요. Windows 버전과 Luma 버전, 재현 단계만으로 시작하세요.

## 보안 문제 제보

보안 문제는 [저장소의 Security 탭](https://github.com/cmswow/Luma/security)에서 **Report a vulnerability**를 사용해 비공개로 제보하세요. 해당 메뉴가 보이지 않는 경우에는 공개 이슈에 민감한 내용을 올리지 말고 비공개 연락 방법을 먼저 요청하세요. 실제 비밀키나 개인 자료는 제보에 사용하지 마세요.
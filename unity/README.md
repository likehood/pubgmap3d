# pubgmap3d — Unity 버전 (보관)

주력 개발은 [`../web`](../web) three.js 버전으로 옮겼습니다. 이 폴더는 NDI 직접 송출이나 고급 그래픽이 필요해질 때를 위해 남겨 둔 초기 구조입니다.

- **Unity**: 2022.3 LTS 이상. Unity 6 LTS도 될 것으로 보이지만 확인하지 않았습니다.
- **열기**: Unity Hub → Add → 이 `unity/` 폴더를 선택합니다. 패키지(Newtonsoft JSON, KlakNDI 2.1.6)는 자동으로 설치됩니다.
- **씬 구성**: 빈 오브젝트에 `ReplayLoader`, `TerrainBuilder`, `ReplayPlayback`을 붙입니다. 카메라에는 `BroadcastCamera`를 붙이고 Far Clip을 20000으로 둡니다. 그다음 Play를 누르면 `Assets/StreamingAssets/sample`의 샘플이 재생됩니다.
- **NDI**: 카메라에 KlakNDI `NdiSender`를 붙입니다.
- **Core 테스트**: Unity와 무관한 C# 코드라 .NET 8로 돌립니다.

  ```bash
  cd tests/Core.Tests && dotnet test
  ```

  테스트 데이터는 저장소 루트의 `fixtures/`를 씁니다.
- **입력 오류**: Unity 6에서 키 입력 관련 오류가 나면 Project Settings → Player → Active Input Handling을 `Both`로 바꿉니다.

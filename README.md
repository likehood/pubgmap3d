# pubgmap3d

PUBG 대회 경기를 3차원 지형 위에 다시 그리는 **방송용 전용 렌더러**입니다.
Unity로 렌더링하고, [KlakNDI](https://github.com/keijiro/KlakNDI)로 화면을 NDI로 보내 OBS·vMix에서 소스로 받습니다.

데이터는 [pubg-Api](https://github.com/mbccni-pubg-project/pubg-api)가 만듭니다. 이 저장소에는 데이터를 **읽고 그리는** 코드만 둡니다.

```
pubg-Api                                       pubgmap3d (Unity)                 방송
──────────────────────────────                 ───────────────────────           ──────────
matchReplay (schemaVersion 2, z 포함) ──HTTP──▶ ReplayLoader ─▶ ReplayPlayback ─▶ Camera ─NDI─▶ OBS / vMix
build-terrain-heightmap.js ──PNG+JSON 파일──▶ StreamingAssets ─▶ TerrainBuilder
```

## 빠르게 돌려 보기

1. **Unity 2022.3 LTS**로 이 폴더를 엽니다. `Packages/manifest.json`에 따라 Newtonsoft JSON과 KlakNDI 2.1.6이 자동으로 설치됩니다.
2. 빈 씬에 GameObject 하나를 만들고 아래 세 컴포넌트를 붙입니다.
   - `ReplayLoader`
   - `TerrainBuilder`
   - `ReplayPlayback`
3. Main Camera에 `BroadcastCamera`를 붙이고 `playback` 칸에 2번 오브젝트를 연결합니다. Far Clip Plane은 20000 정도로 키웁니다.
4. Play를 누르면 내장 샘플이 재생됩니다. 샘플은 Miramar 1매치이고 선수 이름은 가명으로 바꿨습니다. 위치는 `Assets/StreamingAssets/sample/`입니다.

### 조작

| 키 | 동작 |
|---|---|
| Space | 재생 / 일시정지 |
| ← / → | 10초 이동 |
| ↑ / ↓ | 배속 ×2 / ÷2 |
| Home | 처음으로 |
| F1 | 전체 맵 |
| F2 | 자기장 중심 |
| 1~9 | n위 팀 따라가기 |
| 마우스 오른쪽 드래그 / 휠 | 회전 / 확대 |

## 실제 경기 연결

`ReplayLoader`에서 아래처럼 설정합니다.

- `source`를 `Api`로 바꿉니다.
- `apiBase`에 `https://<host>/api/pubg`를 넣습니다.
- `matchId`에 match uuid 또는 GameSessionID를 넣습니다.
- 필요하면 `apiKey`를 넣습니다. `Authorization: ApiKey …` 헤더로 보냅니다.

높이(z)는 pubg-Api v5.106.0부터 저장됩니다. 그 전에 만든 리플레이는 pubg-Api에서 다시 만들어야 합니다.

```bash
node scripts/build-match-replay.js --rebuild --tournament <id>
```

높이가 없는 리플레이도 재생은 됩니다. 이때 선수 위치는 지형에 붙여서 그립니다.

## 지형 (높이맵)

공식 지형 데이터는 아직 없습니다. 지금은 pubg-Api가 텔레메트리에서 만든 임시 높이맵을 씁니다.

```bash
# pubg-Api 저장소에서
node scripts/build-terrain-heightmap.js --tournament <id> --out ./terrain-out
```

1. 출력된 `<mapName>.height.png`와 `<mapName>.meta.json`을 `Assets/StreamingAssets/terrain/`에 넣습니다.
2. `ReplayLoader.terrainFolder`를 `terrain`으로 바꿉니다.
3. 지형 위에 2D 맵 이미지를 입히려면 `TerrainBuilder.mapTexture`에 넣습니다. 북쪽이 위인 이미지여야 합니다.

**참고:**
- 매치가 많을수록 빈칸이 줄어듭니다. 매치 하나로는 맵의 1~3%만 채워집니다.
- 바다와 아무도 안 간 곳은 `noDataHeightCm`(기본 해수면 0)으로 채웁니다.
- 높이 과장은 `TerrainBuilder.verticalExaggeration`으로 조절합니다. 선수 위치에도 같은 배율이 적용됩니다.

공식 DEM을 받으면 같은 형식(16비트 PNG + meta.json)으로 바꿔서 넣으면 됩니다. 형식은 [docs/data-contract.md](docs/data-contract.md)에 정리했습니다.

## NDI로 OBS / vMix에 보내기

1. `BroadcastCamera`가 붙은 카메라에 **NdiSender** 컴포넌트를 추가합니다. KlakNDI가 제공합니다.
   - Capture Method: `Camera`, Source Camera는 이 카메라
   - NDI Name: 예) `pubgmap3d`
   - 배경을 투명하게 보내려면 Keep Alpha를 켜고, 카메라 Clear Flags를 Solid Color로, 알파를 0으로 둡니다.
2. 받는 쪽을 설정합니다.
   - **OBS**: [DistroAV](https://github.com/DistroAV/DistroAV) 플러그인(옛 obs-ndi)을 설치한 뒤 소스 추가 → NDI Source → `pubgmap3d`
   - **vMix**: Add Input → NDI / Desktop Capture → `pubgmap3d`
3. 렌더 PC와 송출 PC는 같은 네트워크면 됩니다. 1080p60 기준 기가비트 유선을 권장합니다.

NDI 런타임은 KlakNDI 패키지에 들어 있습니다. NDI 로고와 상표 사용 조건은 [NDI 라이선스](https://ndi.video/)를 따릅니다.

## 구조

```
Assets/Pubgmap3d/
  Core/      엔진과 무관한 순수 C#. 데이터 해석·좌표 변환·높이맵. 유니티 밖에서 테스트한다
  Runtime/   유니티 컴포넌트. 불러오기·지형·재생·카메라
tests/
  Core.Tests/   xUnit (dotnet test)
  fixtures/     pubg-Api가 만든 샘플 리플레이·높이맵과 기대값
docs/
  data-contract.md   pubg-Api와 주고받는 형식
```

### 좌표계

| | 단위 | 원점 | 축 |
|---|---|---|---|
| 텔레메트리 | cm | 좌상단 | x 오른쪽, y 아래, z 위 |
| 이 프로젝트 (Unity) | m | 좌하단(남서) | X 동쪽, Y 위, Z 북쪽 |

변환식은 `X = x/100`, `Y = z/100`, `Z = (맵 크기 − y)/100`입니다. 구현은 `Core/WorldMap.cs`에 있습니다.

## 테스트

```bash
cd tests/Core.Tests && dotnet test
```

Core는 .NET 8에서 컴파일하고 테스트합니다. Runtime(유니티 컴포넌트)은 에디터에서 확인합니다.

## 다음 할 일

- [ ] 유니티 씬과 프리팹 정리 (지금은 컴포넌트를 손으로 붙여야 함)
- [ ] 팀 태그와 이름 라벨, 킬피드 UI
- [ ] 라이브 연동: pubg-Api WebSocket으로 진행 중인 경기 따라가기
- [ ] 카메라 연출 프리셋, 게임패드 조작
- [ ] 공식 지형 데이터 교체, 건물 표현

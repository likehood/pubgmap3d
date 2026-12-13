# pubgmap3d

PUBG 대회 경기를 3차원 지형 위에 다시 그리는 방송용 리플레이 뷰어입니다.

| 폴더 | 내용 | 상태 |
|---|---|---|
| [`web/`](web/) | **three.js 카툰 렌더링** — 브라우저 하나로 돌고, OBS·vMix에 브라우저 소스로 바로 연결 | 주력 프로토타입 |
| [`unity/`](unity/) | Unity + KlakNDI(NDI 송출) 버전 | 보관 (초기 구조만) |
| [`fixtures/`](fixtures/) | pubg-Api가 만든 샘플 리플레이·높이맵과 기대값. 두 버전의 테스트가 같이 쓴다 | |
| [`docs/data-contract.md`](docs/data-contract.md) | pubg-Api와 주고받는 데이터 형식 | |

데이터는 [pubg-Api](https://github.com/mbccni-pubg-project/pubg-api)가 만듭니다. 이 저장소에는 데이터를 읽고 그리는 코드만 둡니다.

![전체 맵](docs/screenshots/overview.png)
![팀 따라가기](docs/screenshots/follow-team.png)

## web — 실행 방법

[Node.js](https://nodejs.org/) 20 이상이 필요합니다.

```bash
cd web
npm install
npm run dev
```

브라우저에서 `http://localhost:5173`을 열면 내장 샘플이 재생됩니다. 샘플은 Miramar 1매치이고 선수 이름은 가명입니다.

### 조작

| 키 | 동작 |
|---|---|
| Space | 재생 / 일시정지 |
| ← / → | 10초 이동 |
| ↑ / ↓ | 배속 ×2 / ÷2 |
| Home | 처음으로 |
| F1 (또는 0) | 전체 맵 |
| F2 (또는 Z) | 자기장 따라가기 |
| 1~9 | n위 팀 따라가기 |
| H | 화면 UI 숨김 |
| 마우스 드래그 / 휠 | 회전 / 확대 |

### 주소창 옵션

| 옵션 | 뜻 | 예 |
|---|---|---|
| `api`, `match`, `key`, `scope` | pubg-Api에서 경기를 직접 불러옴 | `?api=https://host/api/pubg&match=<id>` |
| `replay` | 리플레이 JSON 주소 | `?replay=/data/m1.json` |
| `terrain` | 높이맵 폴더. 그 안의 `{mapName}.height.png`, `.meta.json`을 찾음 | `?terrain=/terrain/` |
| `ex` | 높이 과장 배율 (기본 2) | `?ex=3` |
| `speed`, `t` | 배속, 시작 시각(초) | `?speed=16&t=600` |
| `transparent=1` | 배경 투명 (OBS 합성용) | |
| `ui=0` | 화면 UI 숨김 | |
| `autoplay=0` | 멈춘 채로 시작 | |

### OBS / vMix에 띄우기

1. 배포 파일을 만듭니다.

   ```bash
   npm run build
   ```

2. 생성된 `web/dist/` 폴더를 사내 웹 서버에 올립니다. 테스트만 하려면 `npm run preview`로 띄워도 됩니다.
3. 받는 쪽을 설정합니다.
   - **OBS**: 소스 추가 → 브라우저 → URL에 주소 입력, 1920×1080
     - 배경을 투명하게 하려면 주소에 `?transparent=1&ui=0`을 붙입니다.
     - 키 조작이 필요하면 소스 우클릭 → 상호작용을 씁니다.
   - **vMix**: Add Input → Web Browser → URL 입력
4. NDI가 꼭 필요하면 OBS의 [DistroAV](https://github.com/DistroAV/DistroAV) 플러그인으로 OBS 출력을 NDI로 다시 내보냅니다.

### 지형

내장 샘플 지형은 1매치로 만든 것이라 실제 Miramar와 다릅니다. 선수가 다닌 곳 외에는 주변 값으로 메워 넣은 그럴듯한 지형입니다. 대회 단위로 만들면 훨씬 정확해집니다.

```bash
# pubg-Api 저장소에서
node scripts/build-terrain-heightmap.js --tournament <id> --out ./terrain-out
```

출력 파일을 `web/public/terrain/`에 넣고 `?terrain=terrain/`로 엽니다. 공식 지형 데이터를 받으면 같은 형식(16비트 PNG + meta.json)으로 바꿔 넣으면 됩니다.

### 테스트

```bash
cd web && npm test
```

## 구조 (web)

```
web/src/
  replay.js     pubg-Api 리플레이 해석 (base64 Int16 / 정수 배열, z 포함)
  heightmap.js  16비트 PNG 디코더(의존성 없음), 빈칸 메우기, 흐림
  world.js      좌표 변환 (텔레메트리 cm → three.js m), 프레임 보간, 자기장·항로
  terrain.js    카툰 지형: 높이 띠 색 + 등고선(셰이더), 계단 명암, 바다
  main.js       씬·선수 마커·꼬리·팀 태그·킬 이펙트·킬피드·카메라·HUD
```

**좌표계:** 텔레메트리 cm(원점 좌상단, y는 남쪽)를 three.js m로 바꿉니다. 변환식은 `X = x/100`, `Y = z/100`, `Z = y/100`이고 북쪽이 −Z입니다.

## 다음 할 일

- [ ] 하이라이트 자동 추출 + 버드뷰 자동 연출 (연속 킬, 팀 전멸, 장거리 킬, 막판 교전)
- [ ] 라이브 연동: pubg-Api WebSocket으로 진행 중인 경기 따라가기
- [ ] 2D 맵 이미지를 카툰 톤으로 입히기 (선택)
- [ ] 공식 지형 데이터 교체

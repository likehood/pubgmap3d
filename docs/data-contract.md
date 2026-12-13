# pubg-Api ↔ pubgmap3d 데이터 형식

이 문서에 적힌 형식만 지키면 양쪽을 따로 바꿀 수 있다. 원본 정의는 pubg-Api 쪽 문서다.

- `pubg-Api/docs/match-replay-proposal.md`
- `pubg-Api/lib/match-replay-build.js`
- `pubg-Api/lib/terrain-heightmap.js`

## 1. 리플레이 — `GET /api/pubg/v3/matchReplay/{match_id}`

| 쿼리 | 값 |
|---|---|
| `scope` | `all`(기본) · `top4` · `winner` |
| `enc` | `b64`(기본, base64 Int16 LE) · `json`(정수 배열, 디버깅용) |
| `events` | `0`이면 이벤트를 뺀다 |

응답은 `{code, message, data}` 봉투에 싸여 온다. `data`의 내용은 아래와 같다.

| 필드 | 뜻 |
|---|---|
| `schemaVersion` | 2부터 높이(z)가 있다 |
| `mapName` | 텔레메트리 맵 이름. 예: `Desert_Main` |
| `step`, `t0`, `frameCount` | 프레임 i의 경과초 = `t0 + i × step` |
| `quant` | 좌표 양자화. 텔레메트리 cm = `값 / quant × 816000` (**맵과 관계없이 816000**) |
| `zUnitCm` | 높이 단위. 10이면 높이 cm = `값 × 10` |
| `players[].x / y / z / st` | `from..to` 프레임 트랙. z가 `-32768`이면 높이를 모름. 선수에 z 필드 자체가 없으면 높이 데이터가 없음 |
| `players[].st` | 비트별 상태. 1 생존, 2 기절, 4 탈것, 8 자기장 밖 |
| `players[].diedAt` | 최종 사망 프레임. 이후로는 그리지 않는다 |
| `zones.bx/by/br` | 프레임별 안전지대 중심과 반경. 양자화 좌표 |
| `zones.wx/wy/wr` | 프레임별 다음 자기장 예고 |
| `events[]` | `i`(프레임), `type`, `a`/`v`(가해자·피해자 `{p, x, y, z}`) 또는 `p`/`x`/`y`/`z` |
| `events[].p == -1` | scope 밖 인물. 이름과 팀은 `nm`/`tm`으로 실려 온다 |
| `plane` | 비행기 항로 양 끝(`x1,y1`–`x2,y2`), 고도 `z`, 표시 구간 `fromT..toT` |

## 2. 지형 높이맵 — `<mapName>.height.png` + `<mapName>.meta.json`

- **PNG**: 16비트 회색조, 한 변 `res` 픽셀.
  - 높이 cm = `(값 − pngEncoding.offset) × zUnitCm`
  - 값 0은 빈칸(nodata)
- **픽셀 위치**: 픽셀 (col, row)는 텔레메트리 (x, y) = (col, row) × `cellCm`인 셀이다. 원점은 좌상단이고 row가 커질수록 남쪽이다.
- **맵 크기**: `worldCm`은 맵마다 다르다. 예: Sanhok 408000. 리플레이 좌표의 816000과 혼동하지 말 것.
- **출처 구분**: `source`가 `telemetry`면 임시 높이맵이다. 공식 데이터로 바꿀 때는 `source`만 다르게 하고 나머지 형식을 맞춘다.

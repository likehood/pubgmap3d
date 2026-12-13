import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { parseReplay, Z_NONE } from '../src/replay.js';
import { loadHeightmap, inpaint } from '../src/heightmap.js';
import { playerAt, planeLine, zoneAt, qToCm, frameAt } from '../src/world.js';

const fx = (n) => new URL(`../../fixtures/${n}`, import.meta.url);
const exp = JSON.parse(readFileSync(fx('expected.json'), 'utf8'));
const replay = () => parseReplay(readFileSync(fx('replay-sample.json'), 'utf8'));

test('base64 리플레이를 pubg-Api 값 그대로 푼다', () => {
  const r = replay();
  assert.equal(r.frameCount, exp.frameCount);
  assert.equal(r.players.length, exp.players);
  assert.equal(r.events.length, exp.events);
  const p0 = r.players[0];
  assert.equal(p0.name, exp.p0.name);
  assert.deepEqual([...p0.x.slice(0, 3)], exp.p0.x);
  assert.deepEqual([...p0.y.slice(0, 3)], exp.p0.y);
  assert.deepEqual([...p0.z.slice(0, 3)], exp.p0.z);
  assert.equal(p0.x.length, exp.p0.to - exp.p0.from + 1);
  assert.ok(r.hasZ);
});

test('정수 배열(enc=json) · scope=winner 도 읽는다', () => {
  const r = parseReplay(readFileSync(fx('replay-sample-winner.json'), 'utf8'));
  assert.equal(r.players.length, exp.winnerPlayers);
  for (const p of r.players) assert.equal(p.x.length, p.to - p.from + 1);
});

test('API 오류 봉투는 예외', () => {
  assert.throws(() => parseReplay({ code: 404, message: 'nf', data: null }), /404/);
});

test('선수 위치: 프레임 사이 보간, 첫 프레임은 비행기 고도, 사망 뒤엔 없음', () => {
  const r = replay();
  const p0 = r.players[0];
  const a = playerAt(r, p0, p0.from), b = playerAt(r, p0, p0.from + 1), m = playerAt(r, p0, p0.from + 0.5);
  assert.ok(Math.abs(m.x - (a.x + b.x) / 2) < 1e-6);
  assert.ok(Math.abs(a.y - 1502.1) < 0.05);
  assert.equal(playerAt(r, p0, p0.to + 3), null);
  const dead = r.players.find(p => p.diedAt != null && p.diedAt <= p.to);
  assert.equal(playerAt(r, dead, dead.diedAt), null);
});

test('z 가 없으면 지면 함수로 높이를 붙인다', () => {
  const r = replay();
  const p0 = r.players[0];
  p0.z = null;
  assert.equal(playerAt(r, p0, p0.from, () => 777).y, 7.77);
  assert.equal(playerAt(r, p0, p0.from).heightKnown, false);
});

test('좌표: 텔레메트리 y 가 three.js Z 와 같은 방향, 항로 고도', () => {
  const r = replay();
  assert.equal(qToCm(5000, 10000), 408000);
  const pl = planeLine(r);
  assert.equal(pl.a.z, 0);              // y1=0 → 북쪽 끝 (Z=0)
  assert.equal(pl.b.z, 8160);           // y2=10000 → 남쪽 끝
  assert.ok(Math.abs(pl.a.y - 1502.1) < 0.05);
  assert.ok(zoneAt(r, r.frameCount - 1, 'safe').radius > 0);
  assert.equal(frameAt(r, 1e9), r.frameCount - 1);
});

test('높이맵 16비트 PNG 를 풀고 셀 값이 맞다', async () => {
  const meta = JSON.parse(readFileSync(fx('Desert_Main.meta.json'), 'utf8'));
  const hm = await loadHeightmap(readFileSync(fx('Desert_Main.height.png')), meta);
  assert.equal(hm.width, 256);
  const { col, row, zCm } = exp.heightProbe;
  assert.equal(hm.cm[row * 256 + col], zCm);
  assert.ok(Number.isNaN(hm.cm[0]));
  assert.ok(hm.known.reduce((s, v) => s + v, 0) >= exp.heightMeasured);
  // 메운 지형은 빈칸이 없고 실측 값은 그대로
  assert.ok(hm.filled.every(v => !Number.isNaN(v)));
  // 렌더링용 지형은 흐려져 있다. 실측 값은 sampleKnownCm 으로 그대로 읽는다
  const c = hm.cellCm;
  assert.equal(hm.sampleKnownCm((col + 0.5) * c, (row + 0.5) * c), zCm);
  assert.ok(hm.sampleCm((col + 0.5) * c, (row + 0.5) * c) != null);
});

test('inpaint: 빈칸만 메우고 값이 없으면 fallback', () => {
  const src = Float32Array.from([NaN, NaN, NaN, 100]);
  const out = inpaint(src, 2, 2, 0);
  assert.equal(out[3], 100);
  assert.ok(out.slice(0, 3).every(v => v === 100));
  assert.deepEqual([...inpaint(Float32Array.from([NaN, NaN]), 2, 1, 5)], [5, 5]);
  assert.equal(Z_NONE, -32768);
});

test('blur: 평균은 보존하고 뾰족한 점을 낮춘다', async () => {
  const { blur } = await import('../src/heightmap.js');
  const a = new Float32Array(25); a[12] = 900;
  const b = blur(a, 5, 5, 1);
  assert.equal(b[12], 100);
  assert.equal(a[12], 900, '원본은 건드리지 않는다');
});

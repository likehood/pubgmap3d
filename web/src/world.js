// 좌표와 시간.
//
// 텔레메트리: cm, 원점 좌상단, x 동쪽, y 남쪽(아래), z 위.
// three.js 월드: m, Y 위. X = x/100, Z = y/100 → 북쪽이 -Z (카메라 기본 시선 방향).
// 텔레메트리 y 와 three.js Z 가 같은 방향이라 뒤집을 필요가 없다.

import { Z_NONE, ST } from './replay.js';

// pubg-Api lib/terrain-heightmap.js 와 같은 표
export const MAP_WORLD_CM = {
  Baltic_Main: 816000, Erangel_Main: 816000, Desert_Main: 816000, Tiger_Main: 816000,
  Kiki_Main: 816000, Neon_Main: 816000, DihorOtok_Main: 612000, Savage_Main: 408000,
  Chimera_Main: 306000, Summerland_Main: 204000, Heaven_Main: 102000, Range_Main: 204000
};
export const worldCmOf = (mapName) => MAP_WORLD_CM[mapName] || 816000;

// 리플레이 양자화는 맵과 무관하게 816000 기준 (pubg-Api TELEMETRY_WORLD_SIZE)
export const REPLAY_WORLD_CM = 816000;
export const qToCm = (q, quant) => (q / quant) * REPLAY_WORLD_CM;

/** 경과초 → 실수 프레임 */
export function frameAt(r, sec) {
  const f = sec / r.step;
  return Math.max(0, Math.min(f, Math.max(0, r.frameCount - 1)));
}

/**
 * 선수 위치를 실수 프레임에서 구한다.
 * groundCm(xCm, yCm) 가 있으면 z 를 모르는 점을 지면에 붙인다.
 * @returns {null | {x, y, z, state, heightKnown}}  (m, three.js 좌표)
 */
export function playerAt(r, p, frame, groundCm) {
  const f0 = Math.floor(frame);
  if (p.x.length === 0 || f0 < p.from || f0 > p.to) return null;
  if (p.diedAt != null && f0 >= p.diedAt) return null;
  const state = p.st[f0 - p.from];
  if (!(state & ST.ALIVE)) return null;
  const f1 = Math.min(f0 + 1, p.to);
  const t = frame - f0;
  const a = pointAt(r, p, f0, groundCm);
  const b = pointAt(r, p, f1, groundCm);
  return {
    x: a.x + (b.x - a.x) * t,
    y: a.y + (b.y - a.y) * t,
    z: a.z + (b.z - a.z) * t,
    state,
    heightKnown: a.known && b.known
  };
}

function pointAt(r, p, f, groundCm) {
  const k = f - p.from;
  const xCm = qToCm(p.x[k], r.quant);
  const yCm = qToCm(p.y[k], r.quant);
  let zCm = null;
  if (p.z && p.z[k] !== Z_NONE) zCm = p.z[k] * r.zUnitCm;
  else if (groundCm) zCm = groundCm(xCm, yCm);
  return { x: xCm / 100, y: (zCm || 0) / 100, z: yCm / 100, known: zCm != null };
}

/** 이벤트 인물/지점 좌표 → m. 좌표가 없으면 null */
export function eventPoint(r, o, groundCm) {
  if (!o || o.x == null || o.y == null) return null;
  const xCm = qToCm(o.x, r.quant), yCm = qToCm(o.y, r.quant);
  const zCm = o.z != null ? o.z * r.zUnitCm : (groundCm ? groundCm(xCm, yCm) : 0);
  return { x: xCm / 100, y: (zCm || 0) / 100, z: yCm / 100 };
}

/** 자기장 (중심 m, 반경 m). 없으면 null */
export function zoneAt(r, frame, kind) {
  const z = r.zones;
  const [xs, ys, rs] = kind === 'warn' ? [z.wx, z.wy, z.wr] : [z.bx, z.by, z.br];
  if (!xs.length) return null;
  const i = Math.max(0, Math.min(Math.floor(frame), xs.length - 1));
  if (rs[i] <= 0) return null;
  return {
    x: qToCm(xs[i], r.quant) / 100,
    z: qToCm(ys[i], r.quant) / 100,
    radius: qToCm(rs[i], r.quant) / 100
  };
}

/** 비행기 항로 양 끝 (m). 고도는 plane.z, 없으면 1500m */
export function planeLine(r) {
  const pl = r.plane;
  if (!pl) return null;
  const y = pl.z != null ? (pl.z * r.zUnitCm) / 100 : 1500;
  return {
    a: { x: qToCm(pl.x1, r.quant) / 100, y, z: qToCm(pl.y1, r.quant) / 100 },
    b: { x: qToCm(pl.x2, r.quant) / 100, y, z: qToCm(pl.y2, r.quant) / 100 },
    fromT: pl.fromT, toT: pl.toT
  };
}

export function fmtTime(sec) {
  const s = Math.max(0, Math.floor(sec));
  return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
}

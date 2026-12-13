// pubg-Api 리플레이(GET /api/pubg/v3/matchReplay/{id}) 해석.
// 형식: ../../docs/data-contract.md. unity/Assets/Pubgmap3d/Core/Replay.cs 와 같은 일을 한다.

export const Z_NONE = -32768;
export const ST = { ALIVE: 1, GROGGY: 2, VEHICLE: 4, BLUEZONE: 8 };

function b64ToBytes(s) {
  if (typeof atob === 'function') {
    const bin = atob(s);
    const out = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
    return out;
  }
  return new Uint8Array(Buffer.from(s, 'base64'));
}

/** base64(Int16 LE) 문자열 또는 정수 배열 → Int16Array */
export function int16(v) {
  if (v == null) return new Int16Array(0);
  if (Array.isArray(v)) return Int16Array.from(v);
  const b = b64ToBytes(v);
  const out = new Int16Array(b.length >> 1);
  for (let i = 0; i < out.length; i++) {
    const u = b[i * 2] | (b[i * 2 + 1] << 8);
    out[i] = u >= 0x8000 ? u - 0x10000 : u;
  }
  return out;
}

export function uint8(v) {
  if (v == null) return new Uint8Array(0);
  if (Array.isArray(v)) return Uint8Array.from(v);
  return b64ToBytes(v);
}

/** 봉투({code,message,data}) 또는 data 만 있는 객체를 받는다. */
export function parseReplay(body) {
  const root = typeof body === 'string' ? JSON.parse(body) : body;
  if (root && root.code != null && root.code !== 200) {
    throw new Error(`replay API error ${root.code}: ${root.message}`);
  }
  const w = root && root.code != null ? root.data : root;
  if (!w) throw new Error('replay: data 가 없다');

  const players = (w.players || []).map((p, i) => ({
    index: i,
    accountId: p.accountId,
    name: p.name,
    teamId: p.teamId,
    from: p.from,
    to: p.to,
    diedAt: p.diedAt == null ? null : p.diedAt,
    x: int16(p.x),
    y: int16(p.y),
    z: p.z == null ? null : int16(p.z),
    st: uint8(p.st)
  }));
  const zones = w.zones || {};
  const r = {
    matchId: w._id,
    mapName: w.mapName,
    mapId: w.mapId,
    schemaVersion: w.schemaVersion || 1,
    step: w.step > 0 ? w.step : 1,
    t0: w.t0 || 0,
    frameCount: w.frameCount || 0,
    quant: w.quant || 10000,
    zUnitCm: w.zUnitCm || 10,
    teams: w.teams || [],
    players,
    events: (w.events || []).slice().sort((a, b) => a.i - b.i),
    plane: w.plane || null,
    zones: {
      bx: int16(zones.bx), by: int16(zones.by), br: int16(zones.br),
      wx: int16(zones.wx), wy: int16(zones.wy), wr: int16(zones.wr)
    },
    aliveTeams: int16(w.aliveTeams),
    alivePlayers: int16(w.alivePlayers)
  };
  r.durationSec = r.frameCount > 0 ? (r.frameCount - 1) * r.step : 0;
  r.hasZ = players.some(p => p.z);
  r.teamById = new Map(r.teams.map(t => [t.teamId, t]));
  return r;
}

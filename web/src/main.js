// pubgmap3d web — three.js 카툰 렌더링 3D 리플레이 프로토타입.
//
// URL 파라미터
//   replay=URL            리플레이 JSON (기본: sample/replay-sample.json)
//   api=URL&match=ID      pubg-Api 에서 직접 (api=https://host/api/pubg)
//   key=KEY scope=all|top4|winner
//   terrain=URL           높이맵 폴더 (기본: sample/) — {mapName}.height.png / .meta.json
//   ex=2                  높이 과장 배율
//   speed=8 t=초          재생 배속 / 시작 시각
//   transparent=1         배경 투명 (OBS 브라우저 소스용)
//   ui=0                  화면 UI 숨김
//   autoplay=0            멈춘 채로 시작
import * as THREE from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { OutlineEffect } from 'three/examples/jsm/effects/OutlineEffect.js';
import { CSS2DRenderer, CSS2DObject } from 'three/examples/jsm/renderers/CSS2DRenderer.js';
import { parseReplay, ST } from './replay.js';
import { loadHeightmap } from './heightmap.js';
import { buildTerrain, toonGradient } from './terrain.js';
import { worldCmOf, frameAt, playerAt, eventPoint, zoneAt, planeLine, fmtTime } from './world.js';

const q = new URLSearchParams(location.search);
const opt = {
  replay: q.get('replay') || 'sample/replay-sample.json',
  api: q.get('api'), match: q.get('match'), key: q.get('key'), scope: q.get('scope') || 'all',
  terrain: (q.get('terrain') || 'sample/').replace(/\/?$/, '/'),
  ex: parseFloat(q.get('ex') || '2'),
  speed: parseFloat(q.get('speed') || '8'),
  t: parseFloat(q.get('t') || '0'),
  transparent: q.get('transparent') === '1',
  ui: q.get('ui') !== '0',
  autoplay: q.get('autoplay') !== '0'
};

const TEAM_COLORS = ['#ff4d4d', '#3d8bff', '#ffd23d', '#38d17a', '#c561ff', '#ff8f2e', '#2ee6e6', '#ff5fb0',
  '#a3e635', '#8b5cf6', '#f97316', '#14b8a6', '#e11d48', '#0ea5e9', '#eab308', '#22c55e'];

// ── 렌더러 · 씬 ─────────────────────────────────────────────
const app = document.getElementById('app');
const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: opt.transparent, preserveDrawingBuffer: true });
renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
renderer.setSize(innerWidth, innerHeight);
renderer.outputColorSpace = THREE.SRGBColorSpace;
app.appendChild(renderer.domElement);
const outline = new OutlineEffect(renderer, { defaultThickness: 0.006, defaultColor: [0.08, 0.08, 0.1] });

const labels = new CSS2DRenderer();
labels.setSize(innerWidth, innerHeight);
labels.domElement.className = 'labels';
app.appendChild(labels.domElement);

const scene = new THREE.Scene();
if (!opt.transparent) {
  scene.background = new THREE.Color('#9fd8f0');
  scene.fog = new THREE.Fog('#9fd8f0', 14000, 30000);
}
const camera = new THREE.PerspectiveCamera(38, innerWidth / innerHeight, 5, 60000);
const controls = new OrbitControls(camera, renderer.domElement);
controls.enableDamping = true;
controls.maxPolarAngle = Math.PI * 0.47;
controls.minDistance = 120;
controls.maxDistance = 16000;

scene.add(new THREE.HemisphereLight('#ffffff', '#8a7a66', 1.6));
const sun = new THREE.DirectionalLight('#ffffff', 2.2);
sun.position.set(-3000, 6000, -2000);
scene.add(sun);
const gradient = toonGradient();

// ── 상태 ─────────────────────────────────────────────────
let R = null;             // 리플레이
let T = null;             // 지형
let worldM = 8160;
let elapsed = opt.t;
let playing = opt.autoplay;
let speed = opt.speed;
let lastFrame = -1;
let follow = null;        // { teamId } | 'zone' | null
const actors = [];        // 선수별 { group, head, pin, stem, trail, color }
const teamLabels = new Map();
const fx = [];            // 킬 이펙트 { obj, until }
const ground = (xCm, yCm) => (T ? T.groundM(xCm / 100, yCm / 100) * 100 : 0);

// ── 불러오기 ─────────────────────────────────────────────
async function load() {
  setStatus('불러오는 중…');
  let url = opt.replay, headers = {};
  if (opt.api && opt.match) {
    url = `${opt.api.replace(/\/$/, '')}/v3/matchReplay/${encodeURIComponent(opt.match)}?scope=${opt.scope}`;
    if (opt.key) headers.Authorization = `ApiKey ${opt.key}`;
  }
  const res = await fetch(url, { headers });
  if (!res.ok) throw new Error(`${url}: HTTP ${res.status}`);
  // 지형까지 다 만든 뒤에 R 을 연다. 루프가 반쯤 만든 상태를 보지 않게.
  const replay = parseReplay(await res.json());
  worldM = worldCmOf(replay.mapName) / 100;

  let hm = null;
  try {
    const [png, meta] = await Promise.all([
      fetch(`${opt.terrain}${replay.mapName}.height.png`).then(r => (r.ok ? r.arrayBuffer() : null)),
      fetch(`${opt.terrain}${replay.mapName}.meta.json`).then(r => (r.ok ? r.json() : null))
    ]);
    if (png && meta) hm = await loadHeightmap(new Uint8Array(png), meta);
  } catch (e) { console.warn('지형 없음', e); }

  T = buildTerrain(hm, { worldM, exaggeration: opt.ex, mapName: replay.mapName, gradient, segments: 256 });
  scene.add(T.group);
  // 투명 배경(OBS 합성)에서는 바다가 화면을 덮으므로 끈다. 지형만 떠 있게
  if (opt.transparent) T.group.getObjectByName('water').visible = false;
  R = replay;
  buildActors();
  buildZonesAndPlane();
  overview(true);
  setStatus('');
  document.getElementById('map').textContent =
    `${R.mapName}${hm ? '' : ' (지형 없음)'}${R.hasZ ? '' : ' · 높이 없음'}`;
  const slider = document.getElementById('seek');
  slider.max = String(Math.floor(R.durationSec));
  slider.addEventListener('input', () => seek(parseFloat(slider.value)));
}

function teamColor(teamId) {
  const i = R.teams.findIndex(t => t.teamId === teamId);
  return TEAM_COLORS[(i < 0 ? teamId : i) % TEAM_COLORS.length];
}

function toonMat(color) {
  return new THREE.MeshToonMaterial({ color, gradientMap: gradient });
}

// ── 선수 · 팀 라벨 ────────────────────────────────────────
const TRAIL = 24;
const TRAIL_SEC = 60;
function buildActors() {
  const pinGeo = new THREE.ConeGeometry(0.55, 1.6, 12).rotateX(Math.PI).translate(0, 0.8, 0);
  const headGeo = new THREE.SphereGeometry(0.62, 18, 12).translate(0, 1.9, 0);
  for (const p of R.players) {
    const color = teamColor(p.teamId);
    const group = new THREE.Group();
    const pin = new THREE.Mesh(pinGeo, toonMat(color));
    const head = new THREE.Mesh(headGeo, toonMat(color));
    group.add(pin, head);
    group.visible = false;
    scene.add(group);

    const stem = new THREE.Line(new THREE.BufferGeometry().setFromPoints([new THREE.Vector3(), new THREE.Vector3()]),
      new THREE.LineBasicMaterial({ color, transparent: true, opacity: 0.55 }));
    stem.visible = false;
    scene.add(stem);

    const tg = new THREE.BufferGeometry();
    tg.setAttribute('position', new THREE.BufferAttribute(new Float32Array(TRAIL * 3), 3));
    const trail = new THREE.Line(tg, new THREE.LineBasicMaterial({ color, transparent: true, opacity: 0.85 }));
    trail.frustumCulled = false;
    trail.visible = false;
    scene.add(trail);
    actors.push({ p, group, pin, head, stem, trail, color });
  }
  for (const t of R.teams) {
    const el = document.createElement('div');
    el.className = 'team-tag';
    el.textContent = t.tag || `T${t.teamId}`;
    el.style.background = teamColor(t.teamId);
    const obj = new CSS2DObject(el);
    obj.center.set(0.5, 1.4);
    scene.add(obj);
    teamLabels.set(t.teamId, obj);
  }
}

let safeWall, safeRing, warnRing, planeObj;
function buildZonesAndPlane() {
  safeWall = new THREE.Mesh(new THREE.CylinderGeometry(1, 1, 1, 160, 1, true).translate(0, 0.5, 0),
    new THREE.MeshBasicMaterial({ color: '#ffffff', transparent: true, opacity: 0.16, side: THREE.DoubleSide, depthWrite: false }));
  safeRing = ring('#ffffff', 1);
  warnRing = ring('#2f7bff', 0.9);
  scene.add(safeWall, safeRing, warnRing);

  const pl = planeLine(R);
  if (pl) {
    const g = new THREE.BufferGeometry().setFromPoints([v3(pl.a, opt.ex), v3(pl.b, opt.ex)]);
    planeObj = new THREE.Line(g, new THREE.LineDashedMaterial({ color: '#ffffff', dashSize: 120, gapSize: 80 }));
    planeObj.computeLineDistances();
    planeObj.userData = pl;
    scene.add(planeObj);
  }
}

function ring(color, opacity) {
  const pts = [];
  for (let i = 0; i <= 160; i++) { const a = (i / 160) * Math.PI * 2; pts.push(new THREE.Vector3(Math.cos(a), 0, Math.sin(a))); }
  return new THREE.Line(new THREE.BufferGeometry().setFromPoints(pts),
    new THREE.LineBasicMaterial({ color, transparent: true, opacity }));
}

const v3 = (o, ex) => new THREE.Vector3(o.x, o.y * ex, o.z);

// ── 갱신 ─────────────────────────────────────────────────
const tmp = new THREE.Vector3();
function update(dt) {
  if (playing) elapsed = Math.min(R.durationSec, elapsed + dt * speed);
  const frame = frameAt(R, elapsed);
  const camDist = camera.position.distanceTo(controls.target);
  const s = THREE.MathUtils.clamp(camDist * 0.011, 6, 90);   // 화면에서 비슷한 크기로 보이게

  const teamSum = new Map();
  const aliveTeams = new Set();
  for (const a of actors) {
    const at = playerAt(R, a.p, frame, ground);
    if (!at) { a.group.visible = a.stem.visible = a.trail.visible = false; continue; }
    const y = at.y * opt.ex;
    a.group.visible = true;
    aliveTeams.add(a.p.teamId);
    a.group.position.set(at.x, y, at.z);
    const groggy = (at.state & ST.GROGGY) !== 0;
    a.group.scale.setScalar(s * (groggy ? 0.6 : 1));
    a.head.material.color.set(groggy ? '#9a9a9a' : a.color);

    // 공중(비행기·낙하산)이면 지면까지 줄을 내린다 → 위치를 읽기 쉽다
    const gy = T.groundM(at.x, at.z) * opt.ex;
    const air = y - gy > 15 * opt.ex;
    a.stem.visible = air;
    if (air) {
      const sp = a.stem.geometry.attributes.position;
      sp.setXYZ(0, at.x, y, at.z); sp.setXYZ(1, at.x, gy, at.z); sp.needsUpdate = true;
    }

    // 꼬리: 지난 TRAIL_SEC 초(경기 시간)를 거꾸로 샘플링. 공중 구간(비행기·낙하산)에서 끊는다
    const tp = a.trail.geometry.attributes.position;
    let n = 0;
    const df = TRAIL_SEC / TRAIL / R.step;
    for (let k = 0; k < TRAIL && !air; k++) {
      const pk = playerAt(R, a.p, Math.max(a.p.from, frame - k * df), ground);
      if (!pk || pk.y - T.groundM(pk.x, pk.z) > 30) break;
      tp.setXYZ(n++, pk.x, pk.y * opt.ex + 1, pk.z);
    }
    a.trail.geometry.setDrawRange(0, n);
    tp.needsUpdate = true;
    a.trail.visible = n > 1;

    if (!air) {
      const t = teamSum.get(a.p.teamId) || { x: 0, y: 0, z: 0, n: 0 };
      t.x += at.x; t.y += y; t.z += at.z; t.n++;
      teamSum.set(a.p.teamId, t);
    }
  }
  for (const [teamId, obj] of teamLabels) {
    const t = teamSum.get(teamId);
    obj.visible = !!t;
    if (t) obj.position.set(t.x / t.n, t.y / t.n + s * 2.6, t.z / t.n);
  }

  // 자기장
  const sz = zoneAt(R, frame, 'safe'), wz = zoneAt(R, frame, 'warn');
  const top = (T.hi + 60) * opt.ex;
  safeWall.visible = safeRing.visible = !!sz;
  if (sz) {
    safeWall.position.set(sz.x, T.lo * opt.ex - 5, sz.z);
    safeWall.scale.set(sz.radius, top - T.lo * opt.ex, sz.radius);
    safeRing.position.set(sz.x, top, sz.z);
    safeRing.scale.set(sz.radius, 1, sz.radius);
  }
  warnRing.visible = !!wz;
  if (wz) { warnRing.position.set(wz.x, top, wz.z); warnRing.scale.set(wz.radius, 1, wz.radius); }
  if (planeObj) planeObj.visible = elapsed <= planeObj.userData.toT + 5;

  fireEvents(Math.floor(frame));
  for (let i = fx.length - 1; i >= 0; i--) {
    const f = fx[i];
    const left = (f.until - performance.now()) / 1000;
    if (left <= 0) { scene.remove(f.obj); fx.splice(i, 1); continue; }
    f.obj.traverse(o => { if (o.material) o.material.opacity = Math.min(1, left); });
    if (f.scaleWith) f.obj.scale.setScalar(s * 1.2);
  }

  followCamera(teamSum, sz);
  updateHud(frame, aliveTeams.size);
}

function fireEvents(frame) {
  if (frame <= lastFrame) return;
  for (const e of R.events) {
    if (e.i <= lastFrame) continue;
    if (e.i > frame) break;
    if (e.type !== 'kill' && e.type !== 'groggy') continue;
    const a = eventPoint(R, e.a, ground), v = eventPoint(R, e.v, ground);
    const color = e.type === 'kill' ? '#ff2b2b' : '#ff9a1f';
    if (v) {
      const group = new THREE.Group();
      if (a) {
        group.add(new THREE.Line(new THREE.BufferGeometry().setFromPoints([v3(a, opt.ex), v3(v, opt.ex)]),
          new THREE.LineBasicMaterial({ color, transparent: true, linewidth: 2 })));
      }
      scene.add(group);
      fx.push({ obj: group, until: performance.now() + 2500 });
      const burst = new THREE.Mesh(new THREE.OctahedronGeometry(1.1), new THREE.MeshToonMaterial({ color, gradientMap: gradient, transparent: true }));
      burst.position.copy(v3(v, opt.ex)).add(tmp.set(0, 3, 0));
      scene.add(burst);
      fx.push({ obj: burst, until: performance.now() + 2500, scaleWith: true });
    }
    if (e.type === 'kill') feed(e);
  }
  lastFrame = frame;
}

function nameOf(o) {
  if (!o) return '자기장';
  if (o.p >= 0 && R.players[o.p]) return R.players[o.p].name;
  return o.nm || '?';
}
function teamOfActor(o) {
  if (!o) return null;
  if (o.p >= 0 && R.players[o.p]) return R.players[o.p].teamId;
  return o.tm != null ? o.tm : null;
}
function feed(e) {
  const box = document.getElementById('feed');
  const row = document.createElement('div');
  row.className = 'kill';
  const ta = teamOfActor(e.a), tv = teamOfActor(e.v);
  row.innerHTML = `<b style="color:${ta != null ? teamColor(ta) : '#ccc'}">${esc(nameOf(e.a))}</b>`
    + ` <span class="w">${esc(weapon(e.w))}</span> `
    + `<b style="color:${tv != null ? teamColor(tv) : '#ccc'}">${esc(nameOf(e.v))}</b>`;
  box.prepend(row);
  while (box.children.length > 6) box.lastChild.remove();
  setTimeout(() => row.classList.add('old'), 6000);
}
const weapon = (w) => {
  if (!w) return '·';
  if (/^Player(Male|Female)/.test(w)) return '주먹';
  if (/BlueZone/.test(w)) return '자기장';
  return w.replace(/^Weap/, '').replace(/_C$/, '').replace(/^(Item|Proj)/, '').replace(/_Projectile.*$/, '') || '·';
};
const esc = (s) => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

// ── 카메라 ───────────────────────────────────────────────
// goal 쪽으로 매 프레임 조금씩 다가간다. 사용자가 휠로 거리를 바꾸면 그 거리를 유지한다.
let goal = null;          // { target: Vector3, dist: number|null }
let userZoomed = false;
function overview(snap) {
  follow = null;
  userZoomed = false;
  const c = new THREE.Vector3(worldM / 2, 0, worldM / 2);
  const off = new THREE.Vector3(0, worldM * 0.95, worldM * 0.72);
  if (snap) { controls.target.copy(c); camera.position.copy(c).add(off); goal = null; }
  else goal = { target: c, dist: off.length(), once: true };
}
function followCamera(teamSum, sz) {
  if (follow && follow.teamId != null) {
    const t = teamSum.get(follow.teamId);
    if (t) goal = { target: new THREE.Vector3(t.x / t.n, t.y / t.n, t.z / t.n), dist: 1600 };
  } else if (follow === 'zone' && sz) {
    goal = { target: new THREE.Vector3(sz.x, T.groundM(sz.x, sz.z) * opt.ex, sz.z), dist: Math.max(900, sz.radius * 3.2) };
  }
  if (!goal) return;
  const k = 0.07;
  const off = camera.position.clone().sub(controls.target);
  const delta = goal.target.clone().sub(controls.target).multiplyScalar(k);
  controls.target.add(delta);
  if (goal.dist && !userZoomed) {
    const cur = off.length();
    off.setLength(cur + (goal.dist - cur) * k);
  }
  // 너무 내려다보면(수직) 지형 굴곡이 안 보인다. 따라가기에서는 50° 정도로 눕힌다
  if (follow) {
    const len = off.length();
    const flat = Math.hypot(off.x, off.z) || 1;
    const want = Math.tan(THREE.MathUtils.degToRad(50));
    const curTan = off.y / flat;
    const nt = curTan + (want - curTan) * k;
    const dirX = off.x / flat || 0, dirZ = off.z / flat || 1;
    const h = len / Math.sqrt(1 + nt * nt);
    off.set(dirX * h, nt * h, dirZ * h);
  }
  camera.position.copy(controls.target).add(off);
  if (goal.once && delta.length() < 0.5 && Math.abs(off.length() - goal.dist) < 5) goal = null;
}
renderer.domElement.addEventListener('wheel', () => { if (follow) userZoomed = true; }, { passive: true });

// ── 조작 ─────────────────────────────────────────────────
function seek(sec) {
  elapsed = Math.max(0, Math.min(R.durationSec, sec));
  lastFrame = Math.floor(frameAt(R, elapsed));
}
addEventListener('keydown', (e) => {
  if (!R) return;
  if (e.code === 'Space') { playing = !playing; e.preventDefault(); }
  else if (e.code === 'ArrowRight') seek(elapsed + 10);
  else if (e.code === 'ArrowLeft') seek(elapsed - 10);
  else if (e.code === 'ArrowUp') speed = Math.min(64, speed * 2);
  else if (e.code === 'ArrowDown') speed = Math.max(0.25, speed / 2);
  else if (e.code === 'Home') seek(0);
  else if (e.code === 'F1' || e.key === '0') { e.preventDefault(); overview(false); }
  else if (e.code === 'F2' || e.key === 'z') { e.preventDefault(); follow = 'zone'; userZoomed = false; }
  else if (/^[1-9]$/.test(e.key)) {
    const ranked = R.teams.filter(t => t.rank != null).sort((a, b) => a.rank - b.rank);
    const t = ranked[parseInt(e.key, 10) - 1];
    if (t) { follow = { teamId: t.teamId }; userZoomed = false; }
  } else if (e.key === 'h') document.body.classList.toggle('noui');
});

// ── HUD ──────────────────────────────────────────────────
function updateHud(frame, teamsNow) {
  if (!opt.ui) return;
  const f = Math.floor(frame);
  document.getElementById('time').textContent = `${fmtTime(elapsed)} / ${fmtTime(R.durationSec)}`;
  // aliveTeams 가 비어 오는 매치가 있어 팀 수는 화면에 보이는 선수로 센다
  const ap = R.alivePlayers[f];
  document.getElementById('alive').textContent = ap ? `생존 ${ap}명 · ${teamsNow}팀` : '';
  document.getElementById('speed').textContent = `${playing ? '▶' : '❚❚'} ×${speed}`;
  const slider = document.getElementById('seek');
  if (document.activeElement !== slider) slider.value = String(Math.floor(elapsed));
  let mode = '전체 맵';
  if (follow === 'zone') mode = '자기장';
  else if (follow && follow.teamId != null) {
    const t = R.teamById.get(follow.teamId);
    mode = `팀 ${t ? t.tag || t.name : follow.teamId} 따라가기`;
  }
  document.getElementById('mode').textContent = mode;
}
function setStatus(s) {
  const el = document.getElementById('status');
  el.textContent = s; el.style.display = s ? 'block' : 'none';
}

// ── 루프 ─────────────────────────────────────────────────
let last = performance.now();
function loop() {
  requestAnimationFrame(loop);          // 먼저 예약한다. 한 프레임이 실패해도 루프는 산다
  const now = performance.now();
  const dt = Math.min(0.1, (now - last) / 1000);
  last = now;
  if (R && T) update(dt);
  controls.update();
  outline.render(scene, camera);
  labels.render(scene, camera);
}
addEventListener('resize', () => {
  camera.aspect = innerWidth / innerHeight;
  camera.updateProjectionMatrix();
  renderer.setSize(innerWidth, innerHeight);
  labels.setSize(innerWidth, innerHeight);
});

if (!opt.ui) document.body.classList.add('noui');
if (opt.transparent) document.documentElement.classList.add('transparent');
camera.position.set(4000, 8000, 10000);
load().then(() => { window.__ready = true; }).catch((e) => { console.error(e); setStatus(`오류: ${e.message}`); window.__error = String(e); });
loop();

// 자동 확인(스크린샷)용
window.__pubgmap3d = {
  seek: (s) => seek(s), pause: () => { playing = false; }, play: () => { playing = true; },
  follow: (rank) => window.dispatchEvent(new KeyboardEvent('keydown', { key: String(rank) })),
  zone: () => { follow = 'zone'; userZoomed = false; }, overview: () => overview(true),
  state: () => ({ elapsed, speed, playing, frame: R ? frameAt(R, elapsed) : 0,
    cam: camera.position.toArray().map(Math.round), target: controls.target.toArray().map(Math.round),
    dist: Math.round(camera.position.distanceTo(controls.target)) })
};

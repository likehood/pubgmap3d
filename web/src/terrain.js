// 카툰 지형: 로우폴리 면 + 높이 띠 색 + 계단식 명암(MeshToonMaterial).
import * as THREE from 'three';

// 맵별 높이 띠 팔레트 (낮은 곳 → 높은 곳)
const PALETTES = {
  desert: ['#e8c98f', '#dcb574', '#cf9f5e', '#bd8a4c', '#a8763f', '#8f6236', '#f2e6d0'],
  green: ['#e9dca4', '#9ccf6a', '#7fbf57', '#63a648', '#4f8a3c', '#8a8f7a', '#f4f4ef'],
  snow: ['#d9e2e8', '#c7d6df', '#b2c6d2', '#9fb4c2', '#8aa1b0', '#76909f', '#ffffff'],
  jungle: ['#e6d79c', '#6fc26b', '#4fae55', '#3b9449', '#2e7a3d', '#6f7d64', '#eef2e6']
};
const MAP_STYLE = {
  Desert_Main: 'desert', Summerland_Main: 'desert', Chimera_Main: 'desert',
  DihorOtok_Main: 'snow', Savage_Main: 'jungle', Neon_Main: 'jungle'
};

export function paletteOf(mapName) {
  return PALETTES[MAP_STYLE[mapName] || 'green'];
}

/** 3단 명암 그라디언트 (카툰 특유의 끊어진 그림자) */
export function toonGradient(steps = [90, 170, 255]) {
  const data = new Uint8Array(steps.length * 4);
  steps.forEach((v, i) => data.set([v, v, v, 255], i * 4));
  const tex = new THREE.DataTexture(data, steps.length, 1, THREE.RGBAFormat);
  tex.minFilter = tex.magFilter = THREE.NearestFilter;
  tex.generateMipmaps = false;
  tex.needsUpdate = true;
  return tex;
}

const noOutline = { visible: false };

/**
 * @param hm      loadHeightmap 결과 (없으면 평지)
 * @param opts    { worldM, exaggeration, mapName, segments, gradient }
 */
export function buildTerrain(hm, opts) {
  const worldM = opts.worldM;
  const ex = opts.exaggeration;
  const seg = Math.min(opts.segments || 256, hm ? hm.width : 64);
  const geo = new THREE.PlaneGeometry(worldM, worldM, seg, seg);
  geo.rotateX(-Math.PI / 2);
  geo.translate(worldM / 2, 0, worldM / 2);     // 원점 = 북서 모서리, +Z = 남쪽

  const pos = geo.attributes.position;
  const hCm = (xM, zM) => (hm ? hm.sampleCm(xM * 100, zM * 100) || 0 : 0);
  let lo = Infinity, hi = -Infinity;
  for (let i = 0; i < pos.count; i++) {
    const h = hCm(pos.getX(i), pos.getZ(i)) / 100;
    pos.setY(i, h * ex);
    lo = Math.min(lo, h); hi = Math.max(hi, h);
  }

  geo.computeVertexNormals();

  // 높이 띠 색과 등고선은 셰이더에서 칠한다. 꼭짓점 색으로 칠하면 띠 경계가
  // 삼각형 모양으로 톱니처럼 깨진다. 픽셀마다 높이를 보고 고르면 경계가 매끈하다.
  // 팔레트 hex 를 그대로 바이트로 넣고 sRGB 텍스처로 표시한다
  // (THREE.Color 를 거치면 선형으로 바뀐 값이 한 번 더 변환돼 어두워진다)
  const pal = paletteOf(opts.mapName);
  const span = Math.max(1, hi - lo);
  const palTex = new THREE.DataTexture(
    Uint8Array.from(pal.flatMap(h => [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16)).concat(255))),
    pal.length, 1, THREE.RGBAFormat);
  palTex.colorSpace = THREE.SRGBColorSpace;
  palTex.minFilter = palTex.magFilter = THREE.NearestFilter;
  palTex.needsUpdate = true;

  const mat = new THREE.MeshToonMaterial({ color: '#ffffff', gradientMap: opts.gradient });
  mat.userData.outlineParameters = noOutline;
  const uniforms = {
    uPal: { value: palTex },
    uPalN: { value: pal.length },
    uLo: { value: lo * ex },
    uSpan: { value: span * ex },
    uContour: { value: (opts.contourM || 10) * ex },   // 등고선 간격(실제 m)
    uLineColor: { value: new THREE.Color('#5b4636') }
  };
  mat.onBeforeCompile = (sh) => {
    Object.assign(sh.uniforms, uniforms);
    sh.vertexShader = sh.vertexShader
      .replace('#include <common>', '#include <common>\nvarying float vWorldY;')
      .replace('#include <worldpos_vertex>', '#include <worldpos_vertex>\nvWorldY = (modelMatrix * vec4(transformed, 1.0)).y;');
    sh.fragmentShader = sh.fragmentShader
      .replace('#include <common>', `#include <common>
varying float vWorldY;
uniform sampler2D uPal; uniform float uPalN, uLo, uSpan, uContour; uniform vec3 uLineColor;`)
      .replace('#include <color_fragment>', `#include <color_fragment>
{
  float t = clamp((vWorldY - uLo) / uSpan, 0.0, 0.999);
  float band = t > 0.93 ? uPalN - 1.0 : min(uPalN - 2.0, floor(t * (uPalN - 1.0)));
  diffuseColor.rgb = texture2D(uPal, vec2((band + 0.5) / uPalN, 0.5)).rgb;
  // 등고선: 화면 미분으로 굵기를 픽셀 단위로 맞춘다
  float h = vWorldY / uContour;
  float w = fwidth(h);
  float line = 1.0 - smoothstep(0.0, w * 1.2, abs(fract(h - 0.5) - 0.5));
  diffuseColor.rgb = mix(diffuseColor.rgb, uLineColor, line * 0.35);
}`);
  };
  const mesh = new THREE.Mesh(geo, mat);
  mesh.name = 'terrain';

  // 바다: 맵 밖까지 넓게. 섬처럼 떠 보이지 않게 지형 가장자리를 받쳐 준다
  const waterY = Math.min(0, lo * ex) - 0.5;
  const water = new THREE.Mesh(
    new THREE.PlaneGeometry(worldM * 6, worldM * 6).rotateX(-Math.PI / 2).translate(worldM / 2, waterY, worldM / 2),
    Object.assign(new THREE.MeshToonMaterial({ color: '#6cc3e0', gradientMap: opts.gradient }), {})
  );
  water.material.userData.outlineParameters = noOutline;
  water.name = 'water';

  // 맵 테두리 선
  const edge = new THREE.LineLoop(
    new THREE.BufferGeometry().setFromPoints([
      new THREE.Vector3(0, 0, 0), new THREE.Vector3(worldM, 0, 0),
      new THREE.Vector3(worldM, 0, worldM), new THREE.Vector3(0, 0, worldM)
    ]),
    new THREE.LineBasicMaterial({ color: '#ffffff', transparent: true, opacity: 0.5 })
  );
  edge.position.y = Math.max(0, hi * ex) + 2;
  edge.visible = false;

  const group = new THREE.Group();
  group.add(water, mesh, edge);
  return { group, lo, hi, groundM: (xM, zM) => hCm(xM, zM) / 100 };
}

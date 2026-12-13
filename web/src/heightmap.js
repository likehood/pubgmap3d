// 지형 높이맵: pubg-Api scripts/build-terrain-heightmap.js 출력 (<map>.height.png + .meta.json).
// PNG 16비트 회색조. zCm = (값 - offset) * zUnitCm, 값 0 = 빈칸.
// 브라우저 <img>/canvas 는 16비트를 8비트로 줄이므로 직접 푼다(DecompressionStream, 의존성 없음).

async function inflate(bytes) {
  const ds = new DecompressionStream('deflate');   // zlib 헤더 포함 형식
  const stream = new Blob([bytes]).stream().pipeThrough(ds);
  return new Uint8Array(await new Response(stream).arrayBuffer());
}

/** 회색조(8/16비트) 비인터레이스 PNG → { width, height, values: Uint16Array } */
export async function decodeGrayPng(buf) {
  const b = buf instanceof Uint8Array ? buf : new Uint8Array(buf);
  const sig = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
  if (!sig.every((v, i) => b[i] === v)) throw new Error('PNG 가 아니다');
  const dv = new DataView(b.buffer, b.byteOffset, b.byteLength);
  let o = 8, width = 0, height = 0, depth = 0, color = -1, interlace = 0;
  const parts = [];
  while (o + 8 <= b.length) {
    const len = dv.getUint32(o);
    const type = String.fromCharCode(b[o + 4], b[o + 5], b[o + 6], b[o + 7]);
    const d = o + 8;
    if (type === 'IHDR') {
      width = dv.getUint32(d); height = dv.getUint32(d + 4);
      depth = b[d + 8]; color = b[d + 9]; interlace = b[d + 12];
    } else if (type === 'IDAT') parts.push(b.subarray(d, d + len));
    else if (type === 'IEND') break;
    o = d + len + 4;
  }
  if (color !== 0) throw new Error(`회색조 PNG 가 아니다 (colorType ${color})`);
  if (depth !== 8 && depth !== 16) throw new Error(`비트 깊이 ${depth} 미지원`);
  if (interlace) throw new Error('인터레이스 미지원');

  const total = parts.reduce((s, p) => s + p.length, 0);
  const z = new Uint8Array(total);
  let off = 0;
  for (const p of parts) { z.set(p, off); off += p.length; }
  const raw = await inflate(z);

  const bpp = depth / 8, stride = width * bpp;
  let prev = new Uint8Array(stride), cur = new Uint8Array(stride);
  const values = new Uint16Array(width * height);
  let p = 0;
  for (let y = 0; y < height; y++) {
    const filter = raw[p++];
    cur.set(raw.subarray(p, p + stride)); p += stride;
    for (let i = 0; i < stride; i++) {
      const a = i >= bpp ? cur[i - bpp] : 0, up = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
      let add = 0;
      if (filter === 1) add = a;
      else if (filter === 2) add = up;
      else if (filter === 3) add = (a + up) >> 1;
      else if (filter === 4) {
        const pp = a + up - c, pa = Math.abs(pp - a), pb = Math.abs(pp - up), pc = Math.abs(pp - c);
        add = pa <= pb && pa <= pc ? a : (pb <= pc ? up : c);
      } else if (filter !== 0) throw new Error(`PNG 필터 ${filter}`);
      cur[i] = (cur[i] + add) & 0xff;
    }
    for (let x = 0; x < width; x++) {
      values[y * width + x] = bpp === 2 ? (cur[x * 2] << 8) | cur[x * 2 + 1] : cur[x];
    }
    [prev, cur] = [cur, prev];
  }
  return { width, height, values };
}

/**
 * 높이맵을 만든다.
 *   cm      : Float32Array 셀 높이(cm). 빈칸은 NaN
 *   filled  : 빈칸까지 메운 높이(cm). 렌더링용. 모르는 곳은 주변에서 번진 값이다
 *   known   : Uint8Array 1 = 실측/보간된 셀 (pubg-Api 가 준 값)
 */
export async function loadHeightmap(pngBytes, meta) {
  const img = await decodeGrayPng(pngBytes);
  const enc = meta.pngEncoding || { offset: 32768, nodata: 0 };
  const unit = meta.zUnitCm || 10;
  const n = img.width * img.height;
  const cm = new Float32Array(n);
  const known = new Uint8Array(n);
  for (let i = 0; i < n; i++) {
    const v = img.values[i];
    if (v === enc.nodata) cm[i] = NaN;
    else { cm[i] = (v - enc.offset) * unit; known[i] = 1; }
  }
  const worldCm = meta.worldCm || 816000;
  const hm = {
    meta, width: img.width, height: img.height, worldCm,
    cellCm: meta.cellCm || worldCm / img.width,
    cm, known,
    // 표본이 적으면 셀 하나짜리 뾰족한 점이 많다. 렌더링용으로는 살짝 뭉갠다(실측 cm 는 그대로 남는다)
    filled: blur(inpaint(cm, img.width, img.height, meta.fillCm != null ? meta.fillCm : 0), img.width, img.height, 2)
  };
  hm.sampleCm = (xCm, yCm) => sample(hm, hm.filled, xCm, yCm);
  hm.sampleKnownCm = (xCm, yCm) => sample(hm, hm.cm, xCm, yCm);
  return hm;
}

/**
 * 빈칸을 피라미드 방식으로 메운다. 반씩 줄여 평균을 내고(빈칸 제외), 다시 키우며
 * 빈칸에만 거친 단계 값을 넣는다. 맵 전체가 끊김 없이 이어지는 "그럴듯한" 지형이 된다.
 * 실측 셀은 건드리지 않는다. 아무 값도 없으면 fallback.
 */
export function inpaint(src, w, h, fallback) {
  if (w <= 1 && h <= 1) {
    const v = src[0];
    return Float32Array.of(Number.isNaN(v) ? fallback : v);
  }
  const w2 = Math.max(1, Math.ceil(w / 2)), h2 = Math.max(1, Math.ceil(h / 2));
  const small = new Float32Array(w2 * h2);
  for (let y = 0; y < h2; y++) {
    for (let x = 0; x < w2; x++) {
      let s = 0, c = 0;
      for (let dy = 0; dy < 2; dy++) for (let dx = 0; dx < 2; dx++) {
        const sx = x * 2 + dx, sy = y * 2 + dy;
        if (sx >= w || sy >= h) continue;
        const v = src[sy * w + sx];
        if (!Number.isNaN(v)) { s += v; c++; }
      }
      small[y * w2 + x] = c ? s / c : NaN;
    }
  }
  const coarse = inpaint(small, w2, h2, fallback);
  const out = new Float32Array(w * h);
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      const v = src[y * w + x];
      out[y * w + x] = Number.isNaN(v) ? bilinear(coarse, w2, h2, (x + 0.5) / 2 - 0.5, (y + 0.5) / 2 - 0.5) : v;
    }
  }
  return out;
}

/** 3x3 상자 흐림을 passes 번. 가장자리는 있는 이웃만 평균 */
export function blur(src, w, h, passes) {
  let a = src, b = new Float32Array(src.length);
  for (let p = 0; p < passes; p++) {
    for (let y = 0; y < h; y++) {
      for (let x = 0; x < w; x++) {
        let s = 0, c = 0;
        for (let dy = -1; dy <= 1; dy++) {
          const yy = y + dy;
          if (yy < 0 || yy >= h) continue;
          for (let dx = -1; dx <= 1; dx++) {
            const xx = x + dx;
            if (xx < 0 || xx >= w) continue;
            s += a[yy * w + xx]; c++;
          }
        }
        b[y * w + x] = s / c;
      }
    }
    [a, b] = [b, a === src ? new Float32Array(src.length) : a];
  }
  return a;
}

// 빈칸(NaN)과 가중치 0 인 이웃은 빼고 남은 가중치로 나눈다. 다 비면 NaN
function bilinear(a, w, h, fx, fy) {
  const x0 = Math.max(0, Math.min(w - 1, Math.floor(fx))), y0 = Math.max(0, Math.min(h - 1, Math.floor(fy)));
  const x1 = Math.min(w - 1, x0 + 1), y1 = Math.min(h - 1, y0 + 1);
  const tx = Math.max(0, Math.min(1, fx - x0)), ty = Math.max(0, Math.min(1, fy - y0));
  let s = 0, ws = 0;
  const add = (v, wt) => { if (wt > 0 && !Number.isNaN(v)) { s += v * wt; ws += wt; } };
  add(a[y0 * w + x0], (1 - tx) * (1 - ty));
  add(a[y0 * w + x1], tx * (1 - ty));
  add(a[y1 * w + x0], (1 - tx) * ty);
  add(a[y1 * w + x1], tx * ty);
  return ws > 1e-9 ? s / ws : NaN;
}

function sample(hm, arr, xCm, yCm) {
  const fx = xCm / hm.cellCm - 0.5, fy = yCm / hm.cellCm - 0.5;
  const v = bilinear(arr, hm.width, hm.height, fx, fy);
  return Number.isNaN(v) ? null : v;
}

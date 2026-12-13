// 지형 높이맵. pubg-Api scripts/build-terrain-heightmap.js 출력(<map>.height.png + <map>.meta.json)을 읽는다.
//
// PNG: 16비트 회색조. zCm = (값 - offset) * zUnitCm, 값 0 = 빈칸(nodata).
// 픽셀 (col,row) 는 텔레메트리 (x,y) / cellCm. 원점 좌상단, row 가 아래(남쪽)로 자란다.
//
// 유니티 Texture2D.LoadImage 는 16비트 PNG 를 8비트로 줄일 수 있어서 직접 푼다.
using System;
using System.IO;
using System.IO.Compression;
using Newtonsoft.Json;

namespace Pubgmap3d.Core
{
    public sealed class HeightmapMeta
    {
        [JsonProperty("mapName")] public string MapName;
        [JsonProperty("worldCm")] public int WorldCm;
        [JsonProperty("res")] public int Res;
        [JsonProperty("cellCm")] public double CellCm;
        [JsonProperty("zUnitCm")] public int ZUnitCm = 10;
        [JsonProperty("pngEncoding")] public PngEncoding Encoding = new PngEncoding();
        [JsonProperty("zMinM")] public double? ZMinM;
        [JsonProperty("zMaxM")] public double? ZMaxM;
        [JsonProperty("coverage")] public double Coverage;
        [JsonProperty("source")] public string Source;

        public sealed class PngEncoding
        {
            [JsonProperty("offset")] public int Offset = 32768;
            [JsonProperty("nodata")] public int NoData = 0;
        }
    }

    public sealed class Heightmap
    {
        public HeightmapMeta Meta;
        public int Width, Height;
        public ushort[] Values;     // row-major, row 0 = 북쪽(텔레메트리 y=0)

        public static Heightmap Load(byte[] png, string metaJson)
        {
            var meta = JsonConvert.DeserializeObject<HeightmapMeta>(metaJson);
            var hm = new Heightmap { Meta = meta };
            hm.Values = Png16.DecodeGray16(png, out hm.Width, out hm.Height);
            if (meta.Res == 0) meta.Res = hm.Width;
            if (meta.WorldCm == 0) meta.WorldCm = WorldMap.WorldCm(meta.MapName);
            if (meta.CellCm == 0) meta.CellCm = (double)meta.WorldCm / hm.Width;
            return hm;
        }

        public bool IsNoData(ushort v) => v == Meta.Encoding.NoData;

        /// <summary>셀 높이(cm). 빈칸이면 null.</summary>
        public double? CellCm(int col, int row)
        {
            if (col < 0 || row < 0 || col >= Width || row >= Height) return null;
            var v = Values[row * Width + col];
            if (IsNoData(v)) return null;
            return (v - Meta.Encoding.Offset) * (double)Meta.ZUnitCm;
        }

        /// <summary>
        /// 텔레메트리 좌표(cm)의 지면 높이(cm). 둘레 네 셀 쌍선형 보간, 빈칸은 빼고 남은 가중치로 나눈다.
        /// 넷 다 비면 null.
        /// </summary>
        public double? SampleCm(double xCm, double yCm)
        {
            double fx = xCm / Meta.CellCm - 0.5, fy = yCm / Meta.CellCm - 0.5;
            int c0 = (int)Math.Floor(fx), r0 = (int)Math.Floor(fy);
            double tx = fx - c0, ty = fy - r0;
            double sum = 0, wsum = 0;
            void Add(int c, int r, double w)
            {
                var h = CellCm(Clamp(c, Width), Clamp(r, Height));
                if (h.HasValue && w > 0) { sum += h.Value * w; wsum += w; }
            }
            Add(c0, r0, (1 - tx) * (1 - ty));
            Add(c0 + 1, r0, tx * (1 - ty));
            Add(c0, r0 + 1, (1 - tx) * ty);
            Add(c0 + 1, r0 + 1, tx * ty);
            if (wsum <= 1e-9) return null;
            return sum / wsum;
        }

        static int Clamp(int v, int n) => v < 0 ? 0 : (v >= n ? n - 1 : v);

        /// <summary>
        /// 유니티 TerrainData.SetHeights 용 [y, x] 배열(0..1). y=0 이 남쪽이라 row 를 뒤집는다.
        /// 빈칸은 fillCm(기본: 해수면 0cm)으로 채운다.
        /// </summary>
        public float[,] ToNormalizedHeights(double minCm, double maxCm, double fillCm = 0)
        {
            var span = Math.Max(1.0, maxCm - minCm);
            var h = new float[Height, Width];
            for (int row = 0; row < Height; row++)
            {
                int y = Height - 1 - row;
                for (int col = 0; col < Width; col++)
                {
                    var cm = CellCm(col, row) ?? fillCm;
                    h[y, col] = (float)Math.Max(0, Math.Min(1, (cm - minCm) / span));
                }
            }
            return h;
        }
    }

    /// <summary>16비트(또는 8비트) 회색조, 비인터레이스 PNG 만 푸는 최소 디코더.</summary>
    public static class Png16
    {
        public static ushort[] DecodeGray16(byte[] png, out int width, out int height)
        {
            byte[] sig = { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a };
            for (int i = 0; i < 8; i++)
                if (png.Length < 8 || png[i] != sig[i]) throw new InvalidDataException("PNG 가 아니다");

            width = height = 0;
            int depth = 0, colorType = -1, interlace = 0;
            var idat = new MemoryStream();
            int o = 8;
            while (o + 8 <= png.Length)
            {
                int len = (png[o] << 24) | (png[o + 1] << 16) | (png[o + 2] << 8) | png[o + 3];
                string type = System.Text.Encoding.ASCII.GetString(png, o + 4, 4);
                int data = o + 8;
                if (type == "IHDR")
                {
                    width = BE32(png, data); height = BE32(png, data + 4);
                    depth = png[data + 8]; colorType = png[data + 9]; interlace = png[data + 12];
                }
                else if (type == "IDAT") idat.Write(png, data, len);
                else if (type == "IEND") break;
                o = data + len + 4;
            }
            if (colorType != 0) throw new InvalidDataException($"회색조 PNG 가 아니다 (colorType {colorType})");
            if (depth != 16 && depth != 8) throw new InvalidDataException($"지원하지 않는 비트 깊이 {depth}");
            if (interlace != 0) throw new InvalidDataException("인터레이스 PNG 는 지원하지 않는다");

            // zlib 헤더 2바이트를 건너뛰고 deflate 로 푼다 (.NET Standard 2.1 에는 ZLibStream 이 없다)
            idat.Position = 2;
            var raw = new MemoryStream();
            using (var inflater = new DeflateStream(idat, CompressionMode.Decompress)) inflater.CopyTo(raw);
            var buf = raw.ToArray();

            int bpp = depth / 8;
            int stride = width * bpp;
            var prev = new byte[stride];
            var cur = new byte[stride];
            var outv = new ushort[width * height];
            int p = 0;
            for (int y = 0; y < height; y++)
            {
                int filter = buf[p++];
                Buffer.BlockCopy(buf, p, cur, 0, stride);
                p += stride;
                Unfilter(filter, cur, prev, bpp);
                for (int x = 0; x < width; x++)
                    outv[y * width + x] = bpp == 2 ? (ushort)((cur[x * 2] << 8) | cur[x * 2 + 1]) : cur[x];
                var t = prev; prev = cur; cur = t;
            }
            return outv;
        }

        static int BE32(byte[] b, int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];

        static void Unfilter(int filter, byte[] cur, byte[] prev, int bpp)
        {
            for (int i = 0; i < cur.Length; i++)
            {
                int a = i >= bpp ? cur[i - bpp] : 0;
                int b = prev[i];
                int c = i >= bpp ? prev[i - bpp] : 0;
                switch (filter)
                {
                    case 0: break;
                    case 1: cur[i] = (byte)(cur[i] + a); break;
                    case 2: cur[i] = (byte)(cur[i] + b); break;
                    case 3: cur[i] = (byte)(cur[i] + ((a + b) >> 1)); break;
                    case 4: cur[i] = (byte)(cur[i] + Paeth(a, b, c)); break;
                    default: throw new InvalidDataException($"알 수 없는 PNG 필터 {filter}");
                }
            }
        }

        static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : (pb <= pc ? b : c);
        }
    }
}

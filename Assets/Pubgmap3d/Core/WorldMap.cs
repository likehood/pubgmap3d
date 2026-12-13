// 좌표 변환과 프레임 사이 보간.
//
// 텔레메트리: cm, 원점 좌상단, x 오른쪽, y 아래쪽, z 위쪽.
// 이 프로젝트의 월드(유니티 관례): m, 원점 좌하단(남서), X 동쪽, Y 위, Z 북쪽.
//   X =  xCm / 100
//   Y =  zCm / 100
//   Z = (worldCm - yCm) / 100      ← 텔레메트리 y 는 아래로 자라므로 뒤집는다
using System;
using System.Collections.Generic;

namespace Pubgmap3d.Core
{
    public struct Vec3
    {
        public double X, Y, Z;
        public Vec3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static Vec3 Lerp(Vec3 a, Vec3 b, double t) =>
            new Vec3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
        public override string ToString() => $"({X:F1}, {Y:F1}, {Z:F1})";
    }

    public static class WorldMap
    {
        // pubg-Api lib/terrain-heightmap.js MAP_WORLD_CM 과 같은 표.
        static readonly Dictionary<string, int> WorldCmByMap = new Dictionary<string, int>
        {
            { "Baltic_Main", 816000 },     // Erangel
            { "Erangel_Main", 816000 },
            { "Desert_Main", 816000 },     // Miramar
            { "Tiger_Main", 816000 },      // Taego
            { "Kiki_Main", 816000 },       // Deston
            { "Neon_Main", 816000 },       // Rondo
            { "DihorOtok_Main", 612000 },  // Vikendi
            { "Savage_Main", 408000 },     // Sanhok
            { "Chimera_Main", 306000 },    // Paramo
            { "Summerland_Main", 204000 }, // Karakin
            { "Heaven_Main", 102000 },     // Haven
            { "Range_Main", 204000 },      // Camp Jackal
        };

        public const int DefaultWorldCm = 816000;

        public static int WorldCm(string mapName) =>
            mapName != null && WorldCmByMap.TryGetValue(mapName, out var v) ? v : DefaultWorldCm;

        /// <summary>
        /// 리플레이 좌표의 월드 크기. pubg-Api 리플레이 빌더는 맵과 관계없이 816000 으로
        /// 정규화한다(TELEMETRY_WORLD_SIZE). 지형 높이맵은 맵별 크기를 쓴다. 둘을 섞지 않는다.
        /// </summary>
        public const int ReplayWorldCm = 816000;

        public static Vec3 TelemetryCmToWorld(double xCm, double yCm, double zCm, int worldCm) =>
            new Vec3(xCm / 100.0, zCm / 100.0, (worldCm - yCm) / 100.0);

        /// <summary>리플레이 양자화 좌표 → 텔레메트리 cm.</summary>
        public static double QuantToCm(int q, int quant) => (double)q / quant * ReplayWorldCm;
    }

    /// <summary>리플레이 한 판을 시각 t 에서 읽는다. 지형이 있으면 높이 없는 점을 지면에 붙인다.</summary>
    public sealed class ReplaySampler
    {
        readonly Replay _r;
        readonly Func<double, double, double?> _groundCm;   // (xCm, yCm) → 지면 높이 cm
        readonly int _worldCm;

        public ReplaySampler(Replay replay, Func<double, double, double?> groundCm = null)
        {
            _r = replay;
            _groundCm = groundCm;
            // 뒤집기(북쪽 = +Z)는 맵 실제 크기로 한다. 지형과 같은 기준이어야 겹친다.
            // 양자화 해제(QuantToCm)는 맵과 무관하게 ReplayWorldCm 이다.
            _worldCm = WorldMap.WorldCm(replay.MapName);
        }

        public struct Sample
        {
            public bool Visible;          // 트랙 구간 안이고 최종 사망 전
            public PlayerState State;
            public Vec3 Position;         // m (위 좌표계)
            public bool HeightKnown;      // 텔레메트리 z 또는 지형으로 높이를 얻었나
        }

        /// <summary>실수 프레임에서 선수 위치. 두 프레임 사이를 선형 보간한다.</summary>
        public Sample PlayerAt(int playerIndex, double frame)
        {
            var p = _r.Players[playerIndex];
            var s = new Sample();
            int f0 = (int)Math.Floor(frame);
            if (!p.HasFrame(f0)) return s;
            if (p.DiedAt.HasValue && f0 >= p.DiedAt.Value) return s;

            s.State = p.StateAt(f0);
            if ((s.State & PlayerState.Alive) == 0) return s;   // 부활 대기 등 죽어 있는 구간

            int f1 = Math.Min(f0 + 1, p.To);
            double t = frame - f0;
            var a = PointAt(p, f0, out bool ka);
            var b = PointAt(p, f1, out bool kb);
            s.Position = Vec3.Lerp(a, b, t);
            s.HeightKnown = ka && kb;
            s.Visible = true;
            return s;
        }

        Vec3 PointAt(PlayerTrack p, int frame, out bool heightKnown)
        {
            int k = frame - p.From;
            double xCm = WorldMap.QuantToCm(p.X[k], _r.Quant);
            double yCm = WorldMap.QuantToCm(p.Y[k], _r.Quant);
            double? zCm = null;
            if (p.Z != null && p.Z[k] != PlayerTrack.ZNone) zCm = p.Z[k] * (double)_r.ZUnitCm;
            else if (_groundCm != null) zCm = _groundCm(xCm, yCm);
            heightKnown = zCm.HasValue;
            return WorldMap.TelemetryCmToWorld(xCm, yCm, zCm ?? 0, _worldCm);
        }

        /// <summary>자기장(안전지대) 중심(m)과 반경(m). 없으면 반경 0.</summary>
        public (Vec3 center, double radiusM) SafeZoneAt(int frame) =>
            Zone(_r.SafeX, _r.SafeY, _r.SafeR, frame);

        public (Vec3 center, double radiusM) WarningZoneAt(int frame) =>
            Zone(_r.WarnX, _r.WarnY, _r.WarnR, frame);

        (Vec3, double) Zone(short[] xs, short[] ys, short[] rs, int frame)
        {
            if (xs.Length == 0) return (new Vec3(), 0);
            int i = Math.Max(0, Math.Min(frame, xs.Length - 1));
            var c = WorldMap.TelemetryCmToWorld(
                WorldMap.QuantToCm(xs[i], _r.Quant), WorldMap.QuantToCm(ys[i], _r.Quant), 0, _worldCm);
            return (c, WorldMap.QuantToCm(rs[i], _r.Quant) / 100.0);
        }

        /// <summary>비행기 항로 양 끝(m). 고도는 plane.z, 없으면 1500m.</summary>
        public bool PlaneLine(out Vec3 start, out Vec3 end)
        {
            start = end = new Vec3();
            var pl = _r.Plane;
            if (pl == null) return false;
            double zCm = pl.Z.HasValue ? pl.Z.Value * (double)_r.ZUnitCm : 150000;
            start = WorldMap.TelemetryCmToWorld(WorldMap.QuantToCm(pl.X1, _r.Quant), WorldMap.QuantToCm(pl.Y1, _r.Quant), zCm, _worldCm);
            end = WorldMap.TelemetryCmToWorld(WorldMap.QuantToCm(pl.X2, _r.Quant), WorldMap.QuantToCm(pl.Y2, _r.Quant), zCm, _worldCm);
            return true;
        }

        /// <summary>이벤트 인물 위치(m). 좌표가 없으면 false.</summary>
        public bool ActorPosition(ReplayActor a, out Vec3 pos)
        {
            pos = new Vec3();
            if (a == null || !a.X.HasValue || !a.Y.HasValue) return false;
            return PointFrom(a.X.Value, a.Y.Value, a.Z, out pos);
        }

        public bool EventPosition(ReplayEvent e, out Vec3 pos)
        {
            pos = new Vec3();
            if (!e.X.HasValue || !e.Y.HasValue) return false;
            return PointFrom(e.X.Value, e.Y.Value, e.Z, out pos);
        }

        bool PointFrom(int qx, int qy, int? qz, out Vec3 pos)
        {
            double xCm = WorldMap.QuantToCm(qx, _r.Quant), yCm = WorldMap.QuantToCm(qy, _r.Quant);
            double? zCm = qz.HasValue ? qz.Value * (double)_r.ZUnitCm : _groundCm?.Invoke(xCm, yCm);
            pos = WorldMap.TelemetryCmToWorld(xCm, yCm, zCm ?? 0, _worldCm);
            return true;
        }
    }
}

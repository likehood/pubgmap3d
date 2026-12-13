// 재생: 시간축을 돌리며 선수 점·이동 꼬리·비행기 항로·자기장·킬 선을 그린다.
//
// 키보드 (방송 중 오퍼레이터용 기본값):
//   Space 재생/일시정지   ←/→ 10초 이동   ↑/↓ 배속   Home 처음으로
using System.Collections.Generic;
using Pubgmap3d.Core;
using UnityEngine;

namespace Pubgmap3d
{
    [RequireComponent(typeof(ReplayLoader))]
    public sealed class ReplayPlayback : MonoBehaviour
    {
        [Header("Playback")]
        public float speed = 8f;
        public bool playing = true;

        [Header("Look")]
        public float markerSizeM = 40f;           // 8km 맵을 내려다보면 실제 크기(1m)로는 안 보인다
        public float trailSeconds = 6f;           // 실시간 기준 꼬리 길이
        public float killLineSeconds = 2f;
        public Material markerMaterial;           // 비우면 기본 Unlit 색
        public Color[] teamColors = DefaultTeamColors();

        public Replay Replay { get; private set; }
        public double ElapsedSec { get; private set; }
        public double Frame => Replay == null ? 0 : Replay.FrameAt(Replay.T0 + ElapsedSec);

        ReplaySampler _sampler;
        float _exag = 1f;
        readonly List<Transform> _markers = new List<Transform>();
        LineRenderer _plane, _safe, _warn;
        int _lastEventFrame = -1;
        readonly List<(LineRenderer line, float until)> _kills = new List<(LineRenderer, float)>();

        void Awake() => GetComponent<ReplayLoader>().Loaded += OnLoaded;

        void OnLoaded(ReplayLoader loader)
        {
            Clear();
            Replay = loader.Replay;
            var hm = loader.Heightmap;
            var tb = GetComponent<TerrainBuilder>();
            _exag = tb != null ? tb.Exaggeration : 1f;
            _sampler = new ReplaySampler(Replay, hm == null ? null : (System.Func<double, double, double?>)hm.SampleCm);
            ElapsedSec = 0;
            _lastEventFrame = -1;

            foreach (var p in Replay.Players)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                go.name = $"P{p.Index}_{p.Name}";
                go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one * markerSizeM;
                var color = TeamColor(p.TeamId);
                go.GetComponent<Renderer>().material = MakeMaterial(color);
                var trail = go.AddComponent<TrailRenderer>();
                trail.time = trailSeconds;
                trail.widthMultiplier = markerSizeM * 0.35f;
                trail.material = MakeMaterial(new Color(color.r, color.g, color.b, 0.6f));
                go.SetActive(false);
                _markers.Add(go.transform);
            }

            _plane = MakeLine("PlanePath", new Color(1f, 1f, 1f, 0.8f), 20f);
            if (_sampler.PlaneLine(out var a, out var b))
            {
                _plane.positionCount = 2;
                _plane.SetPosition(0, Scale(a.ToUnity()));
                _plane.SetPosition(1, Scale(b.ToUnity()));
            }
            _safe = MakeLine("SafeZone", new Color(1f, 1f, 1f, 0.9f), 15f, loop: true);
            _warn = MakeLine("WarningZone", new Color(0.3f, 0.5f, 1f, 0.9f), 15f, loop: true);
        }

        void Update()
        {
            if (Replay == null) return;
            HandleKeys();
            if (playing) ElapsedSec += Time.deltaTime * speed;
            ElapsedSec = Mathf.Clamp((float)ElapsedSec, 0f, (float)Replay.DurationSec);

            double frame = Frame;
            for (int i = 0; i < _markers.Count; i++)
            {
                var s = _sampler.PlayerAt(i, frame);
                var m = _markers[i];
                if (!s.Visible) { if (m.gameObject.activeSelf) m.gameObject.SetActive(false); continue; }
                var pos = Scale(s.Position.ToUnity());
                if (!m.gameObject.activeSelf)
                {
                    m.position = pos;
                    m.gameObject.SetActive(true);
                    m.GetComponent<TrailRenderer>().Clear();
                }
                m.position = pos;
                m.localScale = Vector3.one * markerSizeM * ((s.State & PlayerState.Groggy) != 0 ? 0.6f : 1f);
            }

            int f = (int)frame;
            DrawZone(_safe, _sampler.SafeZoneAt(f));
            DrawZone(_warn, _sampler.WarningZoneAt(f));
            if (_plane != null && Replay.Plane != null)
                _plane.enabled = ElapsedSec <= Replay.Plane.ToT - Replay.T0;
            FireEvents(f);
        }

        void HandleKeys()
        {
            if (Input.GetKeyDown(KeyCode.Space)) playing = !playing;
            if (Input.GetKeyDown(KeyCode.RightArrow)) Seek(ElapsedSec + 10);
            if (Input.GetKeyDown(KeyCode.LeftArrow)) Seek(ElapsedSec - 10);
            if (Input.GetKeyDown(KeyCode.UpArrow)) speed = Mathf.Min(64f, speed * 2f);
            if (Input.GetKeyDown(KeyCode.DownArrow)) speed = Mathf.Max(0.25f, speed / 2f);
            if (Input.GetKeyDown(KeyCode.Home)) Seek(0);
        }

        public void Seek(double sec)
        {
            ElapsedSec = System.Math.Max(0, System.Math.Min(sec, Replay.DurationSec));
            _lastEventFrame = (int)Frame;   // 건너뛴 구간의 킬 선은 다시 그리지 않는다
            foreach (var m in _markers) m.GetComponent<TrailRenderer>().Clear();
        }

        void FireEvents(int frame)
        {
            if (frame > _lastEventFrame)
            {
                foreach (var e in Replay.Events)
                {
                    if (e.I <= _lastEventFrame || e.I > frame) continue;
                    if (e.Type != "kill" && e.Type != "groggy") continue;
                    if (!_sampler.ActorPosition(e.A, out var a) || !_sampler.ActorPosition(e.V, out var v)) continue;
                    var line = MakeLine("Kill", e.Type == "kill" ? Color.red : new Color(1f, 0.6f, 0f), 6f);
                    line.positionCount = 2;
                    line.SetPosition(0, Scale(a.ToUnity()));
                    line.SetPosition(1, Scale(v.ToUnity()));
                    _kills.Add((line, Time.time + killLineSeconds));
                }
                _lastEventFrame = frame;
            }
            for (int i = _kills.Count - 1; i >= 0; i--)
            {
                if (Time.time < _kills[i].until) continue;
                Destroy(_kills[i].line.gameObject);
                _kills.RemoveAt(i);
            }
        }

        void DrawZone(LineRenderer lr, (Vec3 center, double radiusM) z)
        {
            if (z.radiusM <= 0) { lr.enabled = false; return; }
            lr.enabled = true;
            const int n = 96;
            lr.positionCount = n;
            var c = Scale(z.center.ToUnity());
            for (int i = 0; i < n; i++)
            {
                float t = i * Mathf.PI * 2f / n;
                lr.SetPosition(i, new Vector3(c.x + Mathf.Cos(t) * (float)z.radiusM, 5f, c.z + Mathf.Sin(t) * (float)z.radiusM));
            }
        }

        Vector3 Scale(Vector3 v) => new Vector3(v.x, v.y * _exag, v.z);

        LineRenderer MakeLine(string name, Color color, float width, bool loop = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = loop;
            lr.widthMultiplier = width;
            lr.material = MakeMaterial(color);
            lr.positionCount = 0;
            return lr;
        }

        Material MakeMaterial(Color c)
        {
            var m = markerMaterial != null ? new Material(markerMaterial) : new Material(Shader.Find("Sprites/Default"));
            m.color = c;
            return m;
        }

        Color TeamColor(int teamId) => teamColors.Length == 0 ? Color.white : teamColors[Mathf.Abs(teamId) % teamColors.Length];

        void Clear()
        {
            foreach (Transform child in transform) Destroy(child.gameObject);
            _markers.Clear();
            _kills.Clear();
        }

        static Color[] DefaultTeamColors()
        {
            var cs = new Color[24];
            for (int i = 0; i < cs.Length; i++) cs[i] = Color.HSVToRGB((i * 0.618034f) % 1f, 0.75f, 1f);
            return cs;
        }
    }
}

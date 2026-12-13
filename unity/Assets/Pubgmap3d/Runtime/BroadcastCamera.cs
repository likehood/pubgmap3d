// 방송용 카메라. 전체 맵 → 자기장 → 팀 따라가기를 키 하나로 바꾼다.
//
//   F1 전체 맵   F2 자기장 중심   1~9 순위 n위 팀 따라가기
//   마우스 오른쪽 드래그 회전 · 휠 거리
// NDI 송출: 이 카메라 오브젝트에 KlakNDI 의 NdiSender 를 붙인다 (README 참고).
using System.Linq;
using Pubgmap3d.Core;
using UnityEngine;

namespace Pubgmap3d
{
    [RequireComponent(typeof(Camera))]
    public sealed class BroadcastCamera : MonoBehaviour
    {
        public ReplayPlayback playback;
        public float yaw = 0f;
        public float pitch = 55f;
        public float distance = 9000f;
        public float smooth = 3f;

        enum Mode { Overview, Zone, Team }
        Mode _mode = Mode.Overview;
        int _teamId;
        Vector3 _focus;

        void LateUpdate()
        {
            if (playback == null || playback.Replay == null) return;
            var r = playback.Replay;
            HandleKeys(r);

            var target = TargetFocus(r, out float wantDist);
            _focus = Vector3.Lerp(_focus, target, 1f - Mathf.Exp(-smooth * Time.deltaTime));
            distance = Mathf.Lerp(distance, wantDist, 1f - Mathf.Exp(-smooth * Time.deltaTime));

            if (Input.GetMouseButton(1))
            {
                yaw += Input.GetAxis("Mouse X") * 3f;
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 3f, 10f, 89f);
            }
            _zoom *= Mathf.Pow(0.9f, Input.mouseScrollDelta.y);
            _zoom = Mathf.Clamp(_zoom, 0.05f, 3f);

            var rot = Quaternion.Euler(pitch, yaw, 0);
            transform.position = _focus - rot * Vector3.forward * distance * _zoom;
            transform.rotation = rot;
        }

        float _zoom = 1f;

        void HandleKeys(Replay r)
        {
            if (Input.GetKeyDown(KeyCode.F1)) _mode = Mode.Overview;
            if (Input.GetKeyDown(KeyCode.F2)) _mode = Mode.Zone;
            for (int n = 1; n <= 9; n++)
            {
                if (!Input.GetKeyDown(KeyCode.Alpha0 + n)) continue;
                var team = r.Teams.Where(t => t.Rank.HasValue).OrderBy(t => t.Rank.Value).Skip(n - 1).FirstOrDefault();
                if (team != null) { _mode = Mode.Team; _teamId = team.TeamId; }
            }
        }

        Vector3 TargetFocus(Replay r, out float dist)
        {
            float worldM = WorldMap.WorldCm(r.MapName) / 100f;
            switch (_mode)
            {
                case Mode.Zone:
                {
                    var sampler = new ReplaySampler(r);
                    var (c, rad) = sampler.SafeZoneAt((int)playback.Frame);
                    if (rad > 0) { dist = Mathf.Max(600f, (float)rad * 2.4f); return c.ToUnity(); }
                    break;
                }
                case Mode.Team:
                {
                    var alive = playback.GetComponentsInChildren<Transform>(false)
                        .Where(t => t.parent == playback.transform && t.name.StartsWith("P"))
                        .Where(t => TeamOfMarker(r, t.name) == _teamId)
                        .Select(t => t.position).ToList();
                    if (alive.Count > 0)
                    {
                        var c = alive.Aggregate(Vector3.zero, (a, b) => a + b) / alive.Count;
                        dist = 450f;
                        return c;
                    }
                    break;
                }
            }
            dist = worldM * 1.1f;
            return new Vector3(worldM / 2f, 0, worldM / 2f);
        }

        static int TeamOfMarker(Replay r, string name)
        {
            // 마커 이름: P{index}_{name}
            int us = name.IndexOf('_');
            if (us < 2 || !int.TryParse(name.Substring(1, us - 1), out int idx)) return -1;
            return idx >= 0 && idx < r.Players.Length ? r.Players[idx].TeamId : -1;
        }
    }
}

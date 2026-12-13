// 리플레이와 지형을 불러온다.
//   리플레이: pubg-Api GET {apiBase}/v3/matchReplay/{matchId}?scope=...  또는 StreamingAssets 파일
//   지형:     StreamingAssets/terrain/{mapName}.height.png + .meta.json
//             (pubg-Api scripts/build-terrain-heightmap.js 출력을 그대로 넣는다)
using System;
using System.Collections;
using System.IO;
using Pubgmap3d.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Pubgmap3d
{
    public sealed class ReplayLoader : MonoBehaviour
    {
        public enum Source { Api, StreamingAssetsFile }

        [Header("Replay")]
        public Source source = Source.StreamingAssetsFile;   // 처음엔 내장 샘플로 바로 돈다
        [Tooltip("예: https://host/api/pubg")]
        public string apiBase = "http://localhost:3000/api/pubg";
        [Tooltip("pubg-Api API 키. 비어 있으면 헤더를 안 보낸다")]
        public string apiKey = "";
        [Tooltip("match uuid 또는 GameSessionID")]
        public string matchId = "";
        [Tooltip("all | top4 | winner")]
        public string scope = "all";
        [Tooltip("source=StreamingAssetsFile 일 때 StreamingAssets 기준 경로")]
        public string replayFile = "sample/replay-sample.json";

        [Header("Terrain")]
        [Tooltip("StreamingAssets 기준 폴더. {mapName}.height.png / .meta.json 을 찾는다")]
        public string terrainFolder = "sample";

        [Header("Start")]
        public bool loadOnStart = true;

        public Replay Replay { get; private set; }
        public Heightmap Heightmap { get; private set; }
        public string LastError { get; private set; }

        public event Action<ReplayLoader> Loaded;

        void Start()
        {
            if (loadOnStart) Load();
        }

        public void Load() => StartCoroutine(LoadRoutine());

        IEnumerator LoadRoutine()
        {
            LastError = null;
            string json = null;
            if (source == Source.Api)
            {
                var url = $"{apiBase.TrimEnd('/')}/v3/matchReplay/{UnityWebRequest.EscapeURL(matchId)}?scope={scope}";
                yield return Get(url, true, r => json = r.downloadHandler.text);
            }
            else
            {
                yield return Get(StreamingUrl(replayFile), false, r => json = r.downloadHandler.text);
            }
            if (json == null) yield break;

            try { Replay = ReplayDecoder.Parse(json); }
            catch (Exception e) { Fail($"리플레이 해석 실패: {e.Message}"); yield break; }

            Debug.Log($"[pubgmap3d] 리플레이 {Replay.MatchId} {Replay.MapName} 프레임 {Replay.FrameCount} "
                      + $"선수 {Replay.Players.Length} 높이 {(Replay.HasZ ? "있음" : "없음(schemaVersion 1)")}");

            // 지형은 없어도 재생은 된다(평지).
            byte[] png = null; string meta = null;
            var baseName = $"{terrainFolder}/{Replay.MapName}";
            yield return Get(StreamingUrl(baseName + ".height.png"), false, r => png = r.downloadHandler.data, optional: true);
            yield return Get(StreamingUrl(baseName + ".meta.json"), false, r => meta = r.downloadHandler.text, optional: true);
            if (png != null && meta != null)
            {
                try
                {
                    Heightmap = Heightmap.Load(png, meta);
                    Debug.Log($"[pubgmap3d] 지형 {Replay.MapName} {Heightmap.Width}x{Heightmap.Height} 채움 {Heightmap.Meta.Coverage}%");
                }
                catch (Exception e) { Debug.LogWarning($"[pubgmap3d] 지형 해석 실패: {e.Message}"); }
            }
            else Debug.LogWarning($"[pubgmap3d] 지형 없음: StreamingAssets/{baseName}.height.png — 평지로 그린다");

            Loaded?.Invoke(this);
        }

        IEnumerator Get(string url, bool auth, Action<UnityWebRequest> ok, bool optional = false)
        {
            using (var req = UnityWebRequest.Get(url))
            {
                if (auth && !string.IsNullOrEmpty(apiKey)) req.SetRequestHeader("Authorization", "ApiKey " + apiKey);
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    if (!optional) Fail($"{url}: {req.error}");
                    yield break;
                }
                ok(req);
            }
        }

        static string StreamingUrl(string relative)
        {
            var path = Path.Combine(Application.streamingAssetsPath, relative);
            return path.Contains("://") ? path : "file://" + path;
        }

        void Fail(string msg)
        {
            LastError = msg;
            Debug.LogError("[pubgmap3d] " + msg);
        }
    }

    static class VecExt
    {
        public static Vector3 ToUnity(this Vec3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
    }
}

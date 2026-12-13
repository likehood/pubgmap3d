// 높이맵 → 유니티 Terrain. 맵 이미지(2D 지도)가 있으면 지형 위에 입힌다.
using Pubgmap3d.Core;
using UnityEngine;

namespace Pubgmap3d
{
    [RequireComponent(typeof(ReplayLoader))]
    public sealed class TerrainBuilder : MonoBehaviour
    {
        [Tooltip("지형 위에 입힐 2D 맵 이미지(북쪽이 위). 없으면 회색")]
        public Texture2D mapTexture;
        [Tooltip("높이 과장 배율. 8km 평면에 높이차 수백 m 라 1 이면 평평해 보인다")]
        public float verticalExaggeration = 1f;
        [Tooltip("높이맵 빈칸(바다·미답지)을 채울 높이(cm)")]
        public float noDataHeightCm = 0f;

        public Terrain Terrain { get; private set; }

        /// <summary>선수 높이도 같은 배율로 늘려야 지형과 맞는다.</summary>
        public float Exaggeration => verticalExaggeration;

        void Awake() => GetComponent<ReplayLoader>().Loaded += OnLoaded;

        void OnLoaded(ReplayLoader loader)
        {
            if (Terrain != null) Destroy(Terrain.gameObject);
            var worldM = WorldMap.WorldCm(loader.Replay.MapName) / 100f;
            var hm = loader.Heightmap;

            var data = new TerrainData();
            if (hm == null)
            {
                data.heightmapResolution = 33;
                data.size = new Vector3(worldM, 1f, worldM);
            }
            else
            {
                // 유니티 heightmapResolution 은 2^n+1 이다. 1024 셀 높이맵이면 1025.
                // 남는 줄·칸은 가장자리 값을 복제해 채운다(0 으로 두면 맵 끝에 절벽이 생긴다).
                int res = Mathf.NextPowerOfTwo(hm.Width) + 1;
                data.heightmapResolution = res;
                double minCm = hm.Meta.ZMinM.HasValue ? hm.Meta.ZMinM.Value * 100 : -5000;
                double maxCm = hm.Meta.ZMaxM.HasValue ? hm.Meta.ZMaxM.Value * 100 : 50000;
                minCm = System.Math.Min(minCm, noDataHeightCm);
                float heightM = (float)((maxCm - minCm) / 100.0) * verticalExaggeration;

                var norm = hm.ToNormalizedHeights(minCm, maxCm, noDataHeightCm);   // [y=남→북, x]
                var padded = new float[res, res];
                int h = norm.GetLength(0), w = norm.GetLength(1);
                for (int y = 0; y < res; y++)
                    for (int x = 0; x < res; x++)
                        padded[y, x] = norm[Mathf.Min(y, h - 1), Mathf.Min(x, w - 1)];

                // 높이맵 표본 간격 = 셀 크기. 표본 s 는 셀 s 의 한가운데라 반 칸 밀어 놓는다.
                _cellM = (float)(hm.Meta.CellCm / 100.0);
                data.size = new Vector3(_cellM * (res - 1), Mathf.Max(1f, heightM), _cellM * (res - 1));
                data.SetHeights(0, 0, padded);
                // 지형 원점(높이 0)이 최저 높이다 → 월드 Y = (zCm/100) * 배율 과 맞춘다
                _baseY = (float)(minCm / 100.0) * verticalExaggeration;
            }

            if (mapTexture != null)
            {
                var layer = new TerrainLayer { diffuseTexture = mapTexture, tileSize = new Vector2(worldM, worldM) };
                data.terrainLayers = new[] { layer };
            }

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = $"Terrain_{loader.Replay.MapName}";
            go.transform.position = new Vector3(_cellM * 0.5f, _baseY, _cellM * 0.5f);
            Terrain = go.GetComponent<Terrain>();
            Terrain.drawInstanced = true;
        }

        float _baseY;
        float _cellM;
    }
}

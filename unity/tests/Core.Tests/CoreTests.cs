using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Pubgmap3d.Core;
using Xunit;

public class CoreTests
{
    static string Fx(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", name);
    static readonly JObject Expected = JObject.Parse(File.ReadAllText(Fx("expected.json")));

    [Fact]
    public void Base64_리플레이를_pubgApi_값_그대로_푼다()
    {
        var r = ReplayDecoder.Parse(File.ReadAllText(Fx("replay-sample.json")));
        Assert.Equal((int)Expected["frameCount"], r.FrameCount);
        Assert.Equal((double)Expected["step"], r.Step);
        Assert.Equal((int)Expected["players"], r.Players.Length);
        Assert.Equal(10, r.ZUnitCm);
        Assert.True(r.HasZ);

        var p0 = r.Players[0];
        var e = Expected["p0"];
        Assert.Equal((string)e["name"], p0.Name);
        Assert.Equal((int)e["to"] - (int)e["from"] + 1, p0.X.Length);
        Assert.Equal(e["x"].Select(v => (short)(int)v), p0.X.Take(3));
        Assert.Equal(e["y"].Select(v => (short)(int)v), p0.Y.Take(3));
        Assert.Equal(e["z"].Select(v => (short)(int)v), p0.Z.Take(3));
        Assert.Equal((int)Expected["events"], r.Events.Count);
        Assert.Equal(r.FrameCount, r.SafeX.Length);
    }

    [Fact]
    public void 정수배열_인코딩과_scope_winner_도_읽는다()
    {
        var r = ReplayDecoder.Parse(File.ReadAllText(Fx("replay-sample-winner.json")));
        Assert.Equal((int)Expected["winnerPlayers"], r.Players.Length);
        Assert.All(r.Players, p => Assert.Equal(p.To - p.From + 1, p.X.Length));
        // 범위 밖 인물은 p=-1 이고 이름이 실려 온다
        var outside = r.Events.Where(ev => ev.Type == "kill" && ev.V != null && ev.V.P == -1).ToList();
        Assert.All(outside, ev => Assert.False(string.IsNullOrEmpty(ev.V.Nm)));
    }

    [Fact]
    public void API_오류_봉투는_예외로_알린다()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReplayDecoder.Parse("{\"code\":404,\"message\":\"not found\",\"data\":null}"));
        Assert.Contains("404", ex.Message);
    }

    [Fact]
    public void 좌표계_텔레메트리_y_는_북쪽_Z_로_뒤집힌다()
    {
        var nw = WorldMap.TelemetryCmToWorld(0, 0, 1000, 816000);         // 좌상단 = 북서
        Assert.Equal(0, nw.X); Assert.Equal(10, nw.Y); Assert.Equal(8160, nw.Z);
        var se = WorldMap.TelemetryCmToWorld(816000, 816000, 0, 816000);  // 우하단 = 남동
        Assert.Equal(8160, se.X); Assert.Equal(0, se.Z);
        // 리플레이 양자화는 맵과 무관하게 816000 기준
        Assert.Equal(408000, WorldMap.QuantToCm(5000, 10000));
    }

    [Fact]
    public void 샘플러_프레임_사이를_보간하고_비행기_고도를_쓴다()
    {
        var r = ReplayDecoder.Parse(File.ReadAllText(Fx("replay-sample.json")));
        var s = new ReplaySampler(r);
        var p0 = r.Players[0];
        var a = s.PlayerAt(0, p0.From);
        var b = s.PlayerAt(0, p0.From + 1);
        var mid = s.PlayerAt(0, p0.From + 0.5);
        Assert.True(a.Visible && a.HeightKnown);
        Assert.Equal((a.Position.X + b.Position.X) / 2, mid.Position.X, 6);
        Assert.Equal(1502.1, a.Position.Y, 1);                 // 첫 프레임은 비행기 안

        Assert.True(s.PlaneLine(out var ps, out var pe));
        Assert.Equal(1502.1, ps.Y, 1);
        Assert.Equal(8160 - 0, ps.Z, 0);                        // y1=0 → 북쪽 끝
        Assert.Equal(0, pe.Z, 0);                               // y2=10000 → 남쪽 끝

        // 트랙 밖 프레임은 안 보인다
        Assert.False(s.PlayerAt(0, p0.To + 5).Visible);
    }

    [Fact]
    public void 최종_사망_뒤에는_그리지_않는다()
    {
        var r = ReplayDecoder.Parse(File.ReadAllText(Fx("replay-sample.json")));
        var s = new ReplaySampler(r);
        var dead = r.Players.First(p => p.DiedAt.HasValue && p.DiedAt.Value <= p.To);
        Assert.False(s.PlayerAt(dead.Index, dead.DiedAt.Value).Visible);
    }

    [Fact]
    public void 높이맵_16비트_PNG_를_풀고_셀_값이_맞다()
    {
        var hm = Heightmap.Load(File.ReadAllBytes(Fx("Desert_Main.height.png")), File.ReadAllText(Fx("Desert_Main.meta.json")));
        Assert.Equal(256, hm.Width);
        Assert.Equal(816000, hm.Meta.WorldCm);
        var probe = Expected["heightProbe"];
        Assert.Equal((double)probe["zCm"], hm.CellCm((int)probe["col"], (int)probe["row"]));
        Assert.Null(hm.CellCm(0, 0));                           // 바다 쪽 구석은 빈칸
        int measured = hm.Values.Count(v => v != 0);
        Assert.True(measured >= (int)Expected["heightMeasured"]);
    }

    [Fact]
    public void 높이맵_보간은_빈칸을_빼고_가중평균한다()
    {
        var hm = Heightmap.Load(File.ReadAllBytes(Fx("Desert_Main.height.png")), File.ReadAllText(Fx("Desert_Main.meta.json")));
        var probe = Expected["heightProbe"];
        int col = (int)probe["col"], row = (int)probe["row"];
        // 셀 한가운데를 찍으면 그 셀 값
        double x = (col + 0.5) * hm.Meta.CellCm, y = (row + 0.5) * hm.Meta.CellCm;
        Assert.Equal((double)probe["zCm"], hm.SampleCm(x, y).Value, 3);
        Assert.Null(hm.SampleCm(10, 10));

        var norm = hm.ToNormalizedHeights(-2000, 40000);
        Assert.Equal(256, norm.GetLength(0));
        // row 0(북) 이 배열 마지막 줄(유니티 y 최대)로 간다
        float expectedN = (float)(((double)probe["zCm"] + 2000) / 42000);
        Assert.Equal(expectedN, norm[255 - row, col], 4);
    }

    [Fact]
    public void 샘플러는_z_가_없으면_지형에_붙인다()
    {
        var r = ReplayDecoder.Parse(File.ReadAllText(Fx("replay-sample.json")));
        foreach (var p in r.Players) p.Z = null;                 // 옛 문서(schemaVersion 1) 흉내
        var s = new ReplaySampler(r, (x, y) => 777);
        var p0 = r.Players[0];
        var a = s.PlayerAt(0, p0.From);
        Assert.True(a.HeightKnown);
        Assert.Equal(7.77, a.Position.Y, 6);
        var noGround = new ReplaySampler(r).PlayerAt(0, p0.From);
        Assert.False(noGround.HeightKnown);
    }
}

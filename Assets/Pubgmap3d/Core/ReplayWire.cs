// pubg-Api GET /api/pubg/v3/matchReplay/{match_id} 응답 모양 그대로.
// 원본 정의: pubg-Api lib/match-replay-build.js (toWire), docs/match-replay-proposal.md
// 트랙(x/y/z/st, zones)은 enc 에 따라 base64 문자열 또는 정수 배열이라 JToken 으로 받는다.
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Pubgmap3d.Core
{
    public sealed class ReplayEnvelope
    {
        [JsonProperty("code")] public int Code;
        [JsonProperty("message")] public string Message;
        [JsonProperty("data")] public ReplayWire Data;
    }

    public sealed class ReplayWire
    {
        [JsonProperty("_id")] public string Id;
        [JsonProperty("gameSessionId")] public string GameSessionId;
        [JsonProperty("tournamentId")] public string TournamentId;
        [JsonProperty("schemaVersion")] public int SchemaVersion;
        [JsonProperty("status")] public string Status;
        [JsonProperty("mapName")] public string MapName;
        [JsonProperty("mapId")] public string MapId;
        [JsonProperty("enc")] public string Enc;
        [JsonProperty("step")] public double Step = 1;
        [JsonProperty("t0")] public double T0;
        [JsonProperty("frameCount")] public int FrameCount;
        [JsonProperty("quant")] public int Quant = 10000;
        [JsonProperty("zUnitCm")] public int? ZUnitCm;
        [JsonProperty("teams")] public List<ReplayTeam> Teams = new List<ReplayTeam>();
        [JsonProperty("players")] public List<ReplayPlayerWire> Players = new List<ReplayPlayerWire>();
        [JsonProperty("zones")] public Dictionary<string, JToken> Zones = new Dictionary<string, JToken>();
        [JsonProperty("aliveTeams")] public JToken AliveTeams;
        [JsonProperty("alivePlayers")] public JToken AlivePlayers;
        [JsonProperty("events")] public List<ReplayEvent> Events = new List<ReplayEvent>();
        [JsonProperty("plane")] public PlanePath Plane;
    }

    public sealed class ReplayTeam
    {
        [JsonProperty("teamId")] public int TeamId;
        [JsonProperty("tag")] public string Tag;
        [JsonProperty("name")] public string Name;
        [JsonProperty("rank")] public int? Rank;
        [JsonProperty("kills")] public int Kills;
        [JsonProperty("players")] public List<int> Players = new List<int>();
    }

    public sealed class ReplayPlayerWire
    {
        [JsonProperty("accountId")] public string AccountId;
        [JsonProperty("name")] public string Name;
        [JsonProperty("teamId")] public int TeamId;
        [JsonProperty("from")] public int From;
        [JsonProperty("to")] public int To;
        [JsonProperty("rank")] public int? Rank;
        [JsonProperty("diedAt")] public int? DiedAt;
        [JsonProperty("x")] public JToken X;
        [JsonProperty("y")] public JToken Y;
        [JsonProperty("z")] public JToken Z;      // schemaVersion 2 부터. 없을 수 있다
        [JsonProperty("st")] public JToken St;
    }

    /// <summary>이벤트 안의 인물. p = players 인덱스(-1 이면 범위 밖, nm/tm 으로 이름·팀).</summary>
    public sealed class ReplayActor
    {
        [JsonProperty("p")] public int P = -1;
        [JsonProperty("x")] public int? X;
        [JsonProperty("y")] public int? Y;
        [JsonProperty("z")] public int? Z;
        [JsonProperty("nm")] public string Nm;
        [JsonProperty("tm")] public int? Tm;
    }

    /// <summary>
    /// kill / groggy / damage / ride / leave / jump / landing / revive / matchStart / matchEnd.
    /// 인물이 둘이면 a(가해자)·v(피해자), 하나면 p 와 x/y/z 가 이벤트에 바로 붙는다.
    /// </summary>
    public sealed class ReplayEvent
    {
        [JsonProperty("i")] public int I;
        [JsonProperty("t")] public double T;
        [JsonProperty("type")] public string Type;
        [JsonProperty("a")] public ReplayActor A;
        [JsonProperty("v")] public ReplayActor V;
        [JsonProperty("p")] public int? P;
        [JsonProperty("x")] public int? X;
        [JsonProperty("y")] public int? Y;
        [JsonProperty("z")] public int? Z;
        [JsonProperty("to")] public int? To;       // damage 구간 끝 프레임
        [JsonProperty("w")] public string Weapon;
        [JsonProperty("d")] public double? DistanceM;
        [JsonProperty("dmg")] public double? Damage;
        [JsonProperty("n")] public int? Hits;
        [JsonProperty("veh")] public string Vehicle;
        [JsonProperty("nm")] public string Nm;
        [JsonProperty("tm")] public int? Tm;
    }

    public sealed class PlanePath
    {
        [JsonProperty("x1")] public int X1;
        [JsonProperty("y1")] public int Y1;
        [JsonProperty("x2")] public int X2;
        [JsonProperty("y2")] public int Y2;
        [JsonProperty("z")] public int? Z;
        [JsonProperty("fromT")] public double FromT;
        [JsonProperty("toT")] public double ToT;
    }
}

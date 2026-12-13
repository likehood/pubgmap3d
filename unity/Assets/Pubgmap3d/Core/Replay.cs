// 디코딩된 리플레이. 재생 중 매 프레임 읽는 쪽이라 배열로 펴 둔다.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Pubgmap3d.Core
{
    [Flags]
    public enum PlayerState : byte
    {
        None = 0,
        Alive = 1,
        Groggy = 2,
        InVehicle = 4,
        InBlueZone = 8
    }

    public sealed class PlayerTrack
    {
        public const short ZNone = short.MinValue;   // pubg-Api Z_NONE

        public int Index;
        public string AccountId;
        public string Name;
        public int TeamId;
        public int From;          // 트랙 첫 프레임
        public int To;            // 트랙 마지막 프레임
        public int? DiedAt;       // 최종 사망 프레임(이후 안 그린다)
        public short[] X;         // 정규화 × quant
        public short[] Y;
        public short[] Z;         // zUnitCm 단위. null 이면 높이 없음(지형에 붙인다)
        public byte[] St;

        public bool HasFrame(int frame) => frame >= From && frame <= To && X.Length > 0;

        public PlayerState StateAt(int frame)
        {
            if (!HasFrame(frame)) return PlayerState.None;
            return (PlayerState)St[frame - From];
        }
    }

    public sealed class Replay
    {
        public string MatchId;
        public string MapName;
        public string MapId;
        public int SchemaVersion;
        public double Step;       // 프레임 간격(초)
        public double T0;         // 0 번 프레임의 elapsedTime
        public int FrameCount;
        public int Quant;
        public int ZUnitCm;
        public List<ReplayTeam> Teams;
        public PlayerTrack[] Players;
        public List<ReplayEvent> Events;
        public PlanePath Plane;

        // 자기장 (프레임당 1개, 정규화 × quant)
        public short[] SafeX, SafeY, SafeR, WarnX, WarnY, WarnR;
        public short[] AliveTeams, AlivePlayers;

        public double DurationSec => FrameCount > 0 ? (FrameCount - 1) * Step : 0;
        public bool HasZ => Players.Any(p => p.Z != null);

        /// <summary>경과초 → 실수 프레임. 프레임 사이 보간에 쓴다.</summary>
        public double FrameAt(double elapsedSec)
        {
            var f = (elapsedSec - T0) / Step;
            if (f < 0) return 0;
            return Math.Min(f, Math.Max(0, FrameCount - 1));
        }

        public ReplayTeam TeamOf(int teamId) => Teams.FirstOrDefault(t => t.TeamId == teamId);
    }

    public static class ReplayDecoder
    {
        /// <summary>
        /// API 응답 본문(봉투 {code,message,data}) 또는 data 만 있는 JSON 을 받는다.
        /// </summary>
        public static Replay Parse(string json)
        {
            var root = JObject.Parse(json);
            JToken data = root["data"] is JObject d && root["code"] != null ? d : root;
            if (root["code"] != null && (int)root["code"] != 200)
            {
                throw new InvalidOperationException($"replay API error {(int)root["code"]}: {(string)root["message"]}");
            }
            var wire = data.ToObject<ReplayWire>(JsonSerializer.CreateDefault());
            return FromWire(wire);
        }

        public static Replay FromWire(ReplayWire w)
        {
            if (w == null) throw new ArgumentNullException(nameof(w));
            var r = new Replay
            {
                MatchId = w.Id,
                MapName = w.MapName,
                MapId = w.MapId,
                SchemaVersion = w.SchemaVersion,
                Step = w.Step > 0 ? w.Step : 1,
                T0 = w.T0,
                FrameCount = w.FrameCount,
                Quant = w.Quant > 0 ? w.Quant : 10000,
                ZUnitCm = w.ZUnitCm ?? 10,
                Teams = w.Teams ?? new List<ReplayTeam>(),
                Events = w.Events ?? new List<ReplayEvent>(),
                Plane = w.Plane
            };

            var players = new PlayerTrack[w.Players.Count];
            for (int i = 0; i < players.Length; i++)
            {
                var p = w.Players[i];
                players[i] = new PlayerTrack
                {
                    Index = i,
                    AccountId = p.AccountId,
                    Name = p.Name,
                    TeamId = p.TeamId,
                    From = p.From,
                    To = p.To,
                    DiedAt = p.DiedAt,
                    X = Int16(p.X),
                    Y = Int16(p.Y),
                    Z = IsMissing(p.Z) ? null : Int16(p.Z),
                    St = UInt8(p.St)
                };
            }
            r.Players = players;

            short[] Zone(string k) => w.Zones != null && w.Zones.TryGetValue(k, out var t) ? Int16(t) : new short[0];
            r.SafeX = Zone("bx"); r.SafeY = Zone("by"); r.SafeR = Zone("br");
            r.WarnX = Zone("wx"); r.WarnY = Zone("wy"); r.WarnR = Zone("wr");
            r.AliveTeams = Int16(w.AliveTeams);
            r.AlivePlayers = Int16(w.AlivePlayers);
            return r;
        }

        static bool IsMissing(JToken t) => t == null || t.Type == JTokenType.Null || t.Type == JTokenType.Undefined;

        /// <summary>base64(Int16 LE) 문자열 또는 정수 배열.</summary>
        public static short[] Int16(JToken t)
        {
            if (IsMissing(t)) return new short[0];
            if (t.Type == JTokenType.Array) return t.Select(v => (short)(int)v).ToArray();
            var bytes = Convert.FromBase64String((string)t);
            var out_ = new short[bytes.Length / 2];
            for (int i = 0; i < out_.Length; i++) out_[i] = (short)(bytes[i * 2] | (bytes[i * 2 + 1] << 8));
            return out_;
        }

        public static byte[] UInt8(JToken t)
        {
            if (IsMissing(t)) return new byte[0];
            if (t.Type == JTokenType.Array) return t.Select(v => (byte)(int)v).ToArray();
            return Convert.FromBase64String((string)t);
        }
    }
}

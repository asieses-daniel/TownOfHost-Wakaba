using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using static TownOfHost.Modules.SelfVoteManager;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: うろ覚え探偵
/// 自投票で占いモードになり、投票した相手がそのターンに通った部屋を順番に知る。
/// 一定確率ででたらめな経路が届く。
/// </summary>
public sealed class HazyDetective : RoleBase, ISelfVoter
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(HazyDetective),
            player => new HazyDetective(player),
            CustomRoles.HazyDetective,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            38800,
            SetupOptionItem,
            "Hd",
            "#ECC0D3",
            (3, 9),
            // 役職が割り当たったときの音(Resources/Wakaba/Sound/HazyDetective.wav)
            introSound: () => TownOfHost.Modules.WakabaSound.Get("HazyDetective")
        );
    public HazyDetective(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        UsedThisMeeting = false;
        RemainingUses = OptionUseLimit.GetInt();
        Routes.Clear();
        nextRecordTime = 0f;
    }

    static OptionItem OptionFakeChance;
    static OptionItem OptionUseLimit;
    enum OptionName
    {
        HazyDetectiveFakeChance,
        HazyDetectiveUseLimit,
    }

    /// <summary>このターンに各プレイヤーが通った部屋(通った順)。ホストのみ記録</summary>
    static readonly Dictionary<byte, List<SystemTypes>> Routes = new();
    static float nextRecordTime;
    /// <summary>部屋を調べる間隔(秒)</summary>
    const float RecordInterval = 0.2f;

    bool UsedThisMeeting;
    /// <summary>残りの占い回数</summary>
    int RemainingUses;

    static void SetupOptionItem()
    {
        OptionFakeChance = IntegerOptionItem.Create(RoleInfo, 10, OptionName.HazyDetectiveFakeChance, new(0, 100, 5), 20, false)
            .SetValueFormat(OptionFormat.Percent);
        OptionUseLimit = IntegerOptionItem.Create(RoleInfo, 11, OptionName.HazyDetectiveUseLimit, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
    }

    bool CanUseAbility => RemainingUses > 0 && !UsedThisMeeting && Player.IsAlive() && Canuseability();

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Utils.ColorString(RemainingUses > 0 ? RoleInfo.RoleColor : Color.gray, $"({RemainingUses})");

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(RemainingUses);
        // この会議で使ったかどうかもModクライアントに送る(使った後も「自投票で使える」と出ないように)
        sender.Writer.Write(UsedThisMeeting);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        RemainingUses = reader.ReadInt32();
        UsedThisMeeting = reader.ReadBoolean();
    }

    bool ISelfVoter.CanUseVoted() => CanUseAbility;

    #region 経路の記録
    public override void StartGameTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        Routes.Clear();
        ObservedLinks.Clear();
        MapLinks = null;
    }

    /// <summary>緊急ボタンで会議を呼んだ人と、そのボタンがある部屋</summary>
    static (byte PlayerId, SystemTypes? Room) ButtonCaller = (byte.MaxValue, null);

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        // 死体ではなく緊急ボタンで呼ばれた会議なら、押した人と部屋を覚えておく
        if (target == null && reporter != null)
        {
            var room = reporter.GetPlainShipRoom();
            ButtonCaller = (reporter.PlayerId, room == null || room.RoomId is SystemTypes.Hallway ? null : room.RoomId);
        }
        else ButtonCaller = (byte.MaxValue, null);
    }

    public override void AfterMeetingTasks()
    {
        UsedThisMeeting = false;
        ButtonCaller = (byte.MaxValue, null);
        if (!AmongUsClient.Instance.AmHost) return;
        // 新しいターンの経路を記録し直す
        Routes.Clear();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (!GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting || GameStates.Intro) return;
        // うろ覚え探偵が複数いても記録は1回で済むよう、時間で間引く
        if (Time.time < nextRecordTime) return;
        nextRecordTime = Time.time + RecordInterval;

        foreach (var pc in PlayerCatch.AllAlivePlayerControls)
        {
            var room = pc.GetPlainShipRoom();
            if (room == null) continue;
            var roomId = room.RoomId;
            if (roomId is SystemTypes.Hallway) continue;

            if (!Routes.TryGetValue(pc.PlayerId, out var route))
            {
                route = new();
                Routes[pc.PlayerId] = route;
            }
            // 同じ部屋に居続けている間は追加しない
            if (route.Count > 0 && route[^1] == roomId) continue;
            // 実際に移動できた部屋同士はつながっているものとして覚える
            if (route.Count > 0) AddLink(ObservedLinks, route[^1], roomId);
            route.Add(roomId);
        }
    }
    #endregion

    #region 占い
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting && seer.PlayerId == seen.PlayerId && Is(seer) && CanUseAbility)
        {
            var mes = $"<color={RoleInfo.RoleColorCode}>{GetString("SelfVoteRoleInfoMeg")}</color>";
            return isForHud ? mes : $"<size=40%>{mes}</size>";
        }
        return "";
    }

    public override bool CheckVoteAsVoter(byte votedForId, PlayerControl voter)
    {
        if (!Is(voter) || !CanUseAbility) return true;

        if (CheckSelfVoteMode(Player, votedForId, out var status))
        {
            if (status is VoteStatus.Self)
                Utils.SendMessage(string.Format(GetString("SkillMode"), GetString("Mode.HazyDetective"), GetString("Vote.HazyDetective")) + GetString("VoteSkillMode"), Player.PlayerId);
            if (status is VoteStatus.Skip)
                Utils.SendMessage(GetString("VoteSkillFin"), Player.PlayerId);
            if (status is VoteStatus.Vote)
                Divine(votedForId);
            SetMode(Player, status is VoteStatus.Self);
            return false;
        }
        return true;
    }

    void Divine(byte targetId)
    {
        var target = PlayerCatch.GetPlayerById(targetId);
        if (target == null) return;

        UsedThisMeeting = true;
        RemainingUses--;
        SendRPC();

        Routes.TryGetValue(targetId, out var realRoute);
        var route = realRoute?.ToList() ?? new List<SystemTypes>();

        var isFake = IRandom.Instance.Next(0, 100) < OptionFakeChance.GetInt();
        if (isFake)
        {
            // ボタンを押した人なら、でたらめでも最後はボタンのある部屋にする
            SystemTypes? lastRoom = ButtonCaller.PlayerId == targetId ? ButtonCaller.Room : null;
            route = CreateFakeRoute(route.Count, lastRoom);
        }

        Logger.Info($"{Player.Data.GetLogPlayerName()} => {target.Data.GetLogPlayerName()} 占い {(isFake ? "でたらめ" : "本物")}: {string.Join(" → ", route)}", "HazyDetective");

        var targetName = UtilsName.GetPlayerColor(target, true);
        string text;
        if (route.Count == 0)
        {
            text = string.Format(GetString("HazyDetectiveNoRoute"), targetName);
        }
        else
        {
            var sb = new StringBuilder();
            for (var i = 0; i < route.Count; i++)
            {
                if (i > 0) sb.Append(" → ");
                sb.Append(GetString($"{route[i]}"));
            }
            text = string.Format(GetString("HazyDetectiveResult"), targetName, sb.ToString());
        }
        var title = Utils.ColorString(RoleInfo.RoleColor, GetString("HazyDetectiveResultTitle"));
        Utils.SendMessage(text + "\n\n" + GetString("VoteSkillFin"), Player.PlayerId, title);
    }

    #endregion

    #region でたらめな経路
    /// <summary>ゲーム中に実際に移動が確認された部屋のつながり</summary>
    static readonly Dictionary<SystemTypes, HashSet<SystemTypes>> ObservedLinks = new();
    /// <summary>マップの形とベントから求めた部屋のつながり(ゲームごとに1回だけ計算)</summary>
    static Dictionary<SystemTypes, HashSet<SystemTypes>> MapLinks;
    /// <summary>部屋の範囲同士がこの距離以内なら、隣り合っているとみなす</summary>
    const float TouchDistance = 0.25f;

    static void AddLink(Dictionary<SystemTypes, HashSet<SystemTypes>> links, SystemTypes a, SystemTypes b)
    {
        if (a == b) return;
        if (!links.TryGetValue(a, out var setA)) links[a] = setA = new();
        if (!links.TryGetValue(b, out var setB)) links[b] = setB = new();
        setA.Add(b);
        setB.Add(a);
    }

    static bool IsTouching(PlainShipRoom a, PlainShipRoom b)
    {
        if (a?.roomArea == null || b?.roomArea == null) return false;
        try
        {
            var d = a.roomArea.Distance(b.roomArea);
            return d.isValid && d.distance <= TouchDistance;
        }
        catch
        {
            // Distanceが使えない場合は範囲の四角形で判定する
            var boundsA = a.roomArea.bounds;
            boundsA.Expand(TouchDistance * 2);
            return boundsA.Intersects(b.roomArea.bounds);
        }
    }

    /// <summary>
    /// 歩いて行ける部屋(直接・廊下経由)と、ベントで飛べる部屋のつながりを求める
    /// </summary>
    static Dictionary<SystemTypes, HashSet<SystemTypes>> BuildMapLinks()
    {
        var links = new Dictionary<SystemTypes, HashSet<SystemTypes>>();
        var allRooms = ShipStatus.Instance.AllRooms.Where(r => r != null && r.roomArea != null).ToList();
        var rooms = allRooms.Where(r => r.RoomId is not SystemTypes.Hallway).ToList();
        var hallways = allRooms.Where(r => r.RoomId is SystemTypes.Hallway).ToList();

        // 部屋→(廊下をいくつ通っても)→部屋 でつながっていれば隣とする
        foreach (var start in rooms)
        {
            var visitedHalls = new HashSet<PlainShipRoom>();
            var queue = new Queue<PlainShipRoom>();
            foreach (var other in rooms)
                if (other.RoomId != start.RoomId && IsTouching(start, other)) AddLink(links, start.RoomId, other.RoomId);
            foreach (var hall in hallways)
                if (IsTouching(start, hall) && visitedHalls.Add(hall)) queue.Enqueue(hall);
            while (queue.Count > 0)
            {
                var hall = queue.Dequeue();
                foreach (var other in rooms)
                    if (other.RoomId != start.RoomId && IsTouching(hall, other)) AddLink(links, start.RoomId, other.RoomId);
                foreach (var next in hallways)
                    if (!visitedHalls.Contains(next) && IsTouching(hall, next) && visitedHalls.Add(next)) queue.Enqueue(next);
            }
        }

        // ベントでつながっている部屋
        foreach (var vent in ShipStatus.Instance.AllVents)
        {
            var from = ((Vector2)vent.transform.position).GetPlainShipRoom();
            if (from == null || from.RoomId is SystemTypes.Hallway) continue;
            foreach (var nearby in vent.NearbyVents)
            {
                if (nearby == null) continue;
                var to = ((Vector2)nearby.transform.position).GetPlainShipRoom();
                if (to == null || to.RoomId is SystemTypes.Hallway) continue;
                AddLink(links, from.RoomId, to.RoomId);
            }
        }
        Logger.Info(string.Join(", ", links.Select(kv => $"{kv.Key}:[{string.Join("/", kv.Value)}]")), "HazyDetective.MapLinks");
        return links;
    }

    static List<SystemTypes> GetNeighbors(SystemTypes room)
    {
        MapLinks ??= BuildMapLinks();
        var result = new HashSet<SystemTypes>();
        if (MapLinks.TryGetValue(room, out var map)) result.UnionWith(map);
        if (ObservedLinks.TryGetValue(room, out var seen)) result.UnionWith(seen);
        return result.ToList();
    }

    /// <summary>
    /// でたらめな経路。本物と同じくらいの長さで、隣り合った部屋かベントで飛べる部屋だけをたどる
    /// </summary>
    /// <param name="lastRoom">指定した場合、経路の最後をこの部屋にする</param>
    static List<SystemTypes> CreateFakeRoute(int realCount, SystemTypes? lastRoom = null)
    {
        var rooms = ShipStatus.Instance.AllRooms
            .Where(r => r != null && r.RoomId is not SystemTypes.Hallway)
            .Select(r => r.RoomId)
            .Distinct()
            .ToList();
        var result = new List<SystemTypes>();
        if (rooms.Count == 0) return result;

        var rand = IRandom.Instance;
        var length = realCount > 0 ? realCount : rand.Next(1, 5);
        if (lastRoom.HasValue)
        {
            // 最後の部屋から逆向きにたどって、あとで並びを反転する
            result.Add(lastRoom.Value);
        }
        else
        {
            // つながりのある部屋から始める
            var startCandidates = rooms.Where(r => GetNeighbors(r).Count > 0).ToList();
            if (startCandidates.Count == 0) startCandidates = rooms;
            result.Add(startCandidates[rand.Next(0, startCandidates.Count)]);
        }

        while (result.Count < length)
        {
            var neighbors = GetNeighbors(result[^1]);
            // 直前にいた部屋へすぐ戻るのはなるべく避ける
            if (result.Count >= 2 && neighbors.Count > 1) neighbors.Remove(result[^2]);
            if (neighbors.Count == 0) break;
            result.Add(neighbors[rand.Next(0, neighbors.Count)]);
        }
        if (lastRoom.HasValue) result.Reverse();
        return result;
    }
    #endregion
}

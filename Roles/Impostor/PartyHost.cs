using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

using TownOfHost.Patches.ISystemType;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using static TownOfHost.Modules.SelfVoteManager;

namespace TownOfHost.Roles.Impostor;

/// <summary>
/// わかば村オリジナル: 宅飲み主催者
/// 会議で自投票してから誰かに投票すると、その人を「ビールを飲ませる相手」に選べる。
/// タスクターンにファントムボタン(ワンクリック)で飲み会を開くと、選んだ相手がビールを飲まされ、
/// 制限時間内に表示された部屋へ行かないと死亡する(イビルブレンダーの毒ガスを、選んだ相手だけにした版)。
/// </summary>
public sealed class PartyHost : RoleBase, IImpostor, IUsePhantomButton, ISelfVoter
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(PartyHost),
            player => new PartyHost(player),
            CustomRoles.PartyHost,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            39600,
            SetupOptionItem,
            "Ph",
            "#132FD2",
            OptionSort: (8, 6)
        );
    public PartyHost(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        KillCooldown = OptionKillCooldown.GetFloat();
        PartyCooldown = OptionPartyCooldown.GetFloat();
        TimeLimit = OptionTimeLimit.GetFloat();
        RemainingUses = OptionUseLimit.GetInt();
        SelectedThisMeeting = 0;
        Targets.Clear();
        Drinkers.Clear();
        IsPartying = false;
        PartyTimer = 0;
        SendTimer = 0;
        CustomRoleManager.LowerOthers.Add(GetLowerTextOthers);
    }

    static OptionItem OptionKillCooldown;
    static OptionItem OptionPartyCooldown;
    static OptionItem OptionTargetsPerMeeting;
    static OptionItem OptionUseLimit;
    static OptionItem OptionTimeLimit;
    enum OptionName
    {
        PartyHostTargetsPerMeeting,
        PartyHostUseLimit,
        PartyHostTimeLimit,
    }
    static float KillCooldown;
    static float PartyCooldown;
    static float TimeLimit;

    /// <summary>飲み会を開ける残り回数</summary>
    int RemainingUses;
    /// <summary>この会議で選んだ人数</summary>
    int SelectedThisMeeting;
    /// <summary>次の飲み会でビールを飲ませる相手</summary>
    readonly List<byte> Targets = new();
    /// <summary>飲み会中: ビールを飲まされた人と、行かないといけない部屋</summary>
    readonly Dictionary<byte, SystemTypes> Drinkers = new();
    bool IsPartying;
    float PartyTimer;
    float SendTimer;

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, OptionBaseCoolTime, 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionPartyCooldown = FloatOptionItem.Create(RoleInfo, 11, GeneralOption.Cooldown, OptionBaseCoolTime, 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionTargetsPerMeeting = IntegerOptionItem.Create(RoleInfo, 12, OptionName.PartyHostTargetsPerMeeting, new(1, 15, 1), 1, false)
            .SetValueFormat(OptionFormat.Players);
        OptionUseLimit = IntegerOptionItem.Create(RoleInfo, 13, OptionName.PartyHostUseLimit, new(1, 15, 1), 1, false)
            .SetValueFormat(OptionFormat.Times);
        OptionTimeLimit = FloatOptionItem.Create(RoleInfo, 14, OptionName.PartyHostTimeLimit, new(5f, 90f, 1f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
    }

    float IKiller.CalculateKillCooldown() => KillCooldown;
    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = PartyCooldown;

    bool CanHoldParty => RemainingUses > 0 && !IsPartying && Targets.Any(id => PlayerCatch.GetPlayerById(id).IsAlive());
    bool IUsePhantomButton.IsPhantomRole => RemainingUses > 0;
    bool IUsePhantomButton.IsresetAfterKill => false;
    public override bool CanUseAbilityButton() => RemainingUses > 0;

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Utils.ColorString(RemainingUses > 0 ? RoleInfo.RoleColor : Color.gray, $"({RemainingUses})");

    #region 同期
    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(RemainingUses);
        sender.Writer.Write(IsPartying);
        sender.Writer.Write(PartyTimer);
        sender.Writer.Write(Targets.Count);
        foreach (var id in Targets) sender.Writer.Write(id);
        sender.Writer.Write(Drinkers.Count);
        foreach (var (id, room) in Drinkers)
        {
            sender.Writer.Write(id);
            sender.Writer.Write((byte)room);
        }
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        RemainingUses = reader.ReadInt32();
        IsPartying = reader.ReadBoolean();
        PartyTimer = reader.ReadSingle();
        Targets.Clear();
        var count = reader.ReadInt32();
        for (var i = 0; i < count; i++) Targets.Add(reader.ReadByte());
        Drinkers.Clear();
        count = reader.ReadInt32();
        for (var i = 0; i < count; i++) Drinkers[reader.ReadByte()] = (SystemTypes)reader.ReadByte();
    }
    #endregion

    #region 会議: 自投票で相手を選ぶ
    bool CanSelect => RemainingUses > 0 && SelectedThisMeeting < OptionTargetsPerMeeting.GetInt() && Player.IsAlive() && Canuseability();
    bool ISelfVoter.CanUseVoted() => CanSelect;

    public override void OnStartMeeting() => SelectedThisMeeting = 0;

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (!Is(seer) || seer.PlayerId != seen.PlayerId) return "";

        if (isForMeeting)
        {
            if (!CanSelect) return "";
            var mes = $"<color={RoleInfo.RoleColorCode}>{GetString("SelfVoteRoleInfoMeg")}</color>";
            return isForHud ? mes : $"<size=40%>{mes}</size>";
        }
        // タスクターン: 飲み会を開けるときに案内を出す
        if (!Player.IsAlive() || !CanHoldParty) return "";
        var party = $"<color={RoleInfo.RoleColorCode}>{GetString("PartyHostLowerParty")}</color>";
        return isForHud ? party : $"<size=50%>{party}</size>";
    }

    public override bool CheckVoteAsVoter(byte votedForId, PlayerControl voter)
    {
        if (!Is(voter) || !CanSelect) return true;

        if (CheckSelfVoteMode(Player, votedForId, out var status))
        {
            if (status is VoteStatus.Self)
                Utils.SendMessage(string.Format(GetString("SkillMode"), GetString("Mode.PartyHost"), GetString("Vote.PartyHost")) + GetString("VoteSkillMode"), Player.PlayerId);
            if (status is VoteStatus.Skip)
                Utils.SendMessage(GetString("VoteSkillFin"), Player.PlayerId);
            if (status is VoteStatus.Vote)
                Select(votedForId);
            SetMode(Player, status is VoteStatus.Self);
            return false;
        }
        return true;
    }

    void Select(byte targetId)
    {
        var target = PlayerCatch.GetPlayerById(targetId);
        if (target == null || !target.IsAlive() || targetId == Player.PlayerId) return;
        if (Targets.Contains(targetId))
        {
            Utils.SendMessage(string.Format(GetString("PartyHostAlreadySelected"), UtilsName.GetPlayerColor(target, true)), Player.PlayerId);
            return;
        }

        Targets.Add(targetId);
        SelectedThisMeeting++;
        Logger.Info($"{Player.Data.GetLogPlayerName()} => {target.Data.GetLogPlayerName()} にビールを飲ませる", "PartyHost");
        Utils.SendMessage(string.Format(GetString("PartyHostSelected"), UtilsName.GetPlayerColor(target, true)), Player.PlayerId);
        SendRPC();
    }
    #endregion

    #region タスクターン: 飲み会
    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        ResetCooldown = false;
        if (!CanHoldParty || GameStates.CalledMeeting) return;

        RemainingUses--;
        IsPartying = true;
        PartyTimer = 0;
        SendTimer = 0;
        Drinkers.Clear();

        var allRooms = ShipStatus.Instance.AllRooms
            .Where(room => room?.RoomId is not null and not SystemTypes.Hallway)
            .Select(room => room.RoomId)
            .ToList();
        foreach (var id in Targets)
        {
            var target = PlayerCatch.GetPlayerById(id);
            if (!target.IsAlive()) continue;

            // 今いる部屋以外から選ぶ
            var rooms = allRooms.Where(room => room != target.GetPlainShipRoom()?.RoomId).ToList();
            if (rooms.Count == 0) continue;
            var room = rooms[IRandom.Instance.Next(0, rooms.Count)];
            Drinkers[id] = room;
            target.KillFlash();
            Logger.Info($"{target.Data.GetLogPlayerName()} => {room}", "PartyHost");
        }
        Targets.Clear();
        ResetCooldown = true;

        UtilsGameLog.AddGameLog("PartyHost", string.Format(GetString("PartyHost.log"), UtilsName.GetPlayerColor(Player, true),
            string.Join(", ", Drinkers.Keys.Select(id => UtilsName.GetPlayerColor(PlayerCatch.GetPlayerById(id), true)))));
        SendRPC();
        UtilsNotifyRoles.NotifyRoles();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!IsPartying) return;
        PartyTimer += Time.fixedDeltaTime;
        if (!AmongUsClient.Instance.AmHost) return;

        foreach (var (id, room) in Drinkers.ToArray())
        {
            var target = PlayerCatch.GetPlayerById(id);
            if (!target.IsAlive())
            {
                Drinkers.Remove(id);
                continue;
            }
            if (target.GetPlainShipRoom()?.RoomId == room)
            {
                Logger.Info($"Complete:{target.Data.GetLogPlayerName()}", "PartyHost");
                Drinkers.Remove(id);
                continue;
            }
            if (TimeLimit <= PartyTimer)
            {
                // 時間切れ: 酔いつぶれて死亡
                if (target.inVent) target.MyPhysics.RpcBootFromVent(VentilationSystemUpdateSystemPatch.NowVentId.TryGetValue(target.PlayerId, out var ventId) ? ventId : 0);
                CustomRoleManager.OnCheckMurder(Player, target, target, target, true, true, 10, CustomDeathReason.Drunk);
                Drinkers.Remove(id);
            }
        }

        if (Drinkers.Count == 0 || TimeLimit <= PartyTimer)
        {
            EndParty();
            return;
        }

        SendTimer += Time.fixedDeltaTime;
        if (1 <= SendTimer)
        {
            SendTimer = 0;
            SendRPC();
            UtilsNotifyRoles.NotifyRoles();
        }
    }

    void EndParty()
    {
        IsPartying = false;
        PartyTimer = 0;
        Drinkers.Clear();
        SendRPC();
        UtilsNotifyRoles.NotifyRoles();
    }

    public override bool CancelReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target, ref DontReportreson reason)
    {
        // 飲み会中は緊急ボタンを押せない(死体の通報はできる)
        if (target == null && IsPartying)
        {
            reason = DontReportreson.Other;
            return true;
        }
        return false;
    }
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        // 会議が始まったら飲み会はお開き(まだ部屋に着いていない人も助かる)
        if (IsPartying) EndParty();
    }

    public string GetLowerTextOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != seen || isForMeeting || !IsPartying) return "";
        if (!Drinkers.TryGetValue(seer.PlayerId, out var room)) return "";

        var remaining = Mathf.Max(0, Mathf.CeilToInt(TimeLimit - PartyTimer));
        return string.Format(GetString("PartyHostLowerDrinker"), remaining, GetString($"{room}"));
    }
    #endregion

    public override string GetAbilityButtonText() => GetString("PartyHost_AbilityButton");
}

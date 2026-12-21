using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using static TownOfHost.Modules.SelfVoteManager;

namespace TownOfHost.Roles.Neutral;

/// <summary>
/// SuperNewRoles の純愛者を移植し、仕様を変えたもの
/// 会議で自投票して告白モードにし、投票した相手と自分が純愛者(恋人)になる。1回だけ使える。
/// </summary>
public sealed class PureLover : RoleBase, ISelfVoter
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(PureLover),
            player => new PureLover(player),
            CustomRoles.PureLover,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            38600,
            SetupOptionItem,
            "Pl",
            "#3F484E",
            (5, 1),
            introSound: () => GetIntroSound(RoleTypes.Scientist),
            assignInfo: new RoleAssignInfo(CustomRoles.PureLover, CustomRoleTypes.Neutral)
            {
                AssignCountRule = new(1, 1, 1)
            },
            // SuperNewRoles の純愛者を、会議中の告白で相手を選ぶ形に作り直したもの
            from: From.SuperNewRoles
        );
    public PureLover(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.False
    )
    {
        IsUsed = false;
        PendingNotifyTargetId = byte.MaxValue;
        NotifyTargetId = byte.MaxValue;
        NotifyTimer = 0;
        CustomRoleManager.LowerOthers.Add(GetLowerTextOthers);
    }

    /// <summary>「実っちゃったね☆」を表示しておく秒数</summary>
    const float NotifyDuration = 5f;

    static OptionItem OptionCanSeeRole;
    static OptionItem OptionAddWin;
    static OptionItem OptionWin3player;
    static ColorLovers LoverData;

    bool IsUsed;
    /// <summary>会議中に結ばれた相手。会議が終わったら「実っちゃったね☆」を表示する</summary>
    byte PendingNotifyTargetId;
    byte NotifyTargetId;
    float NotifyTimer;

    static void SetupOptionItem()
    {
        OptionCanSeeRole = BooleanOptionItem.Create(RoleInfo, 11, "LoversRole", false, false);
        OptionAddWin = BooleanOptionItem.Create(RoleInfo, 12, "LoversRoleAddwin", false, false);
        SoloWinOption.Create(RoleInfo, 13, CustomRoles.PureLovers, () => !OptionAddWin.GetBool(), defo: 6);
        OptionWin3player = BooleanOptionItem.Create(RoleInfo, 14, "LoverSoloWin3players", false, false);

        LoverData = new ColorLovers(CustomRoles.PureLovers, OptionCanSeeRole, OptionAddWin, OptionWin3player);
    }

    bool CanUseAbility => !IsUsed && Player.IsAlive() && Canuseability();

    bool ISelfVoter.CanUseVoted() => CanUseAbility;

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
                Utils.SendMessage(string.Format(GetString("SkillMode"), GetString("Mode.PureLover"), GetString("Vote.PureLover")) + GetString("VoteSkillMode"), Player.PlayerId);
            if (status is VoteStatus.Skip)
                Utils.SendMessage(GetString("VoteSkillFin"), Player.PlayerId);
            if (status is VoteStatus.Vote)
                Confess(votedForId);
            SetMode(Player, status is VoteStatus.Self);
            return false;
        }
        return true;
    }

    void Confess(byte votedForId)
    {
        var target = PlayerCatch.GetPlayerById(votedForId);
        if (target == null || !target.IsAlive() || target.PlayerId == Player.PlayerId) return;

        IsUsed = true;
        SendRPC(byte.MaxValue);

        if (target.IsLovers() || Lovers.OneLovePlayer.BelovedId == target.PlayerId)
        {
            // 既に恋人がいる相手は失敗
            Logger.Info($"Player: {Player.name}, Target: {target.name} 相手が恋人のため失敗", "PureLover");
            Utils.SendMessage(string.Format(GetString("PureLoverFailed"), UtilsName.GetPlayerColor(target, true)), Player.PlayerId);
            UtilsGameLog.AddGameLog("PureLover", string.Format(GetString("Log.PureLoverFailed"), UtilsName.GetPlayerColor(Player, true), UtilsName.GetPlayerColor(target, true)));
            return;
        }

        Logger.Info($"Player: {Player.name}, Target: {target.name} 純愛者成立", "PureLover");
        LoverData.SetPair(Player, target);
        UtilsGameLog.AddGameLog("PureLover", string.Format(GetString("Log.PureLoverSuccess"), UtilsName.GetPlayerColor(Player, true), UtilsName.GetPlayerColor(target, true)));

        // チャットへの通知はしない。会議が終わったら相手に「実っちゃったね☆」を表示する
        PendingNotifyTargetId = target.PlayerId;
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (PendingNotifyTargetId == byte.MaxValue) return;

        var target = PlayerCatch.GetPlayerById(PendingNotifyTargetId);
        PendingNotifyTargetId = byte.MaxValue;
        if (target == null || !target.IsAlive()) return;

        NotifyTargetId = target.PlayerId;
        NotifyTimer = NotifyDuration;
        SendRPC(target.PlayerId);
        target.RpcProtectedMurderPlayer();
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: target);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (NotifyTargetId == byte.MaxValue) return;

        NotifyTimer -= Time.fixedDeltaTime;
        if (NotifyTimer > 0) return;

        var target = PlayerCatch.GetPlayerById(NotifyTargetId);
        NotifyTargetId = byte.MaxValue;
        NotifyTimer = 0;
        if (AmongUsClient.Instance.AmHost && target != null)
            UtilsNotifyRoles.NotifyRoles(SpecifySeer: target);
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        NotifyTargetId = byte.MaxValue;
        NotifyTimer = 0;
    }

    public string GetLowerTextOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != seen || isForMeeting) return "";
        if (NotifyTargetId == byte.MaxValue || seer.PlayerId != NotifyTargetId) return "";

        var mes = Utils.ColorString(RoleInfo.RoleColor, GetString("PureLoversInfo"));
        return isForHud ? mes : $"<size=150%>{mes}</size>";
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
    {
        if (IsUsed) return "";
        return Utils.ColorString(RoleInfo.RoleColor.ShadeColor(0.25f), "(1)");
    }

    void SendRPC(byte notifyTargetId)
    {
        using var sender = CreateSender();
        sender.Writer.Write(IsUsed);
        sender.Writer.Write(notifyTargetId);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        IsUsed = reader.ReadBoolean();
        var targetId = reader.ReadByte();
        if (targetId != byte.MaxValue)
        {
            NotifyTargetId = targetId;
            NotifyTimer = NotifyDuration;
        }
    }
}

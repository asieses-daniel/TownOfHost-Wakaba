using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using static TownOfHost.Modules.SelfVoteManager;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: 違和感ハンター
/// 自投票で勘付くモードになり、投票した相手を怪しむ。
/// 次の会議で、設定した確率で怪しんだ相手の陣営が分かる(外れると「勘が冴えなかった…」)。
/// 怪しまれた人には、会議が終わった次のタスクターンに通知が出る。
/// 怪しんでから結果が出るまでにキルがなく、インポスター陣営を当てたときは、その会議の後に違和感ハンターが死ぬ。
/// </summary>
public sealed class OddityHunter : RoleBase, ISelfVoter
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(OddityHunter),
            player => new OddityHunter(player),
            CustomRoles.OddityHunter,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            39000,
            SetupOptionItem,
            "Oh",
            "#EC7578",
            (3, 11),
            // 役職が割り当たったときの音(Resources/Wakaba/Sound/OddityHunter.wav)
            introSound: () => TownOfHost.Modules.WakabaSound.Get("OddityHunter")
        );
    public OddityHunter(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        RemainingUses = OptionUseLimit.GetInt();
        UsedThisMeeting = 0;
        SuspectedThisMeeting.Clear();
        RevealNextMeeting.Clear();
        NotifyTargets.Clear();
        NotifyTimer = 0;
        KilledSinceSuspect = false;
        CustomRoleManager.LowerOthers.Add(GetLowerTextOthers);
        CustomRoleManager.OnMurderPlayerOthers.Add(OnAnyMurder);
    }

    static OptionItem OptionUseLimit;
    static OptionItem OptionUsePerMeeting;
    static OptionItem OptionChance;
    enum OptionName
    {
        OddityHunterUseLimit,
        OddityHunterUsePerMeeting,
        OddityHunterChance,
    }

    /// <summary>「怪しまれている」を表示しておく秒数</summary>
    const float NotifyDuration = 5f;

    /// <summary>残りの使用回数</summary>
    int RemainingUses;
    /// <summary>この会議で使った回数</summary>
    int UsedThisMeeting;
    /// <summary>この会議で怪しんだ相手</summary>
    readonly List<byte> SuspectedThisMeeting = new();
    /// <summary>次の会議で陣営を知らせる相手</summary>
    readonly List<byte> RevealNextMeeting = new();
    /// <summary>今「怪しまれている」を表示している相手</summary>
    readonly HashSet<byte> NotifyTargets = new();
    float NotifyTimer;
    /// <summary>怪しんだ会議が終わってから、結果が出る会議までにキルがあったか [ホストのみ]</summary>
    bool KilledSinceSuspect;

    /// <summary>誰かがキルされたら覚えておく(自殺は数えない) [ホストのみ]</summary>
    void OnAnyMurder(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (info.AttemptKiller == null || info.AttemptTarget == null || info.AttemptKiller == info.AttemptTarget) return;
        KilledSinceSuspect = true;
    }

    static void SetupOptionItem()
    {
        OptionUseLimit = IntegerOptionItem.Create(RoleInfo, 10, OptionName.OddityHunterUseLimit, new(1, 15, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        OptionUsePerMeeting = IntegerOptionItem.Create(RoleInfo, 11, OptionName.OddityHunterUsePerMeeting, new(1, 15, 1), 1, false)
            .SetValueFormat(OptionFormat.Times);
        OptionChance = IntegerOptionItem.Create(RoleInfo, 12, OptionName.OddityHunterChance, new(0, 100, 5), 70, false)
            .SetValueFormat(OptionFormat.Percent);
    }

    bool CanUseAbility => RemainingUses > 0 && UsedThisMeeting < OptionUsePerMeeting.GetInt() && Player.IsAlive() && Canuseability();

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Utils.ColorString(RemainingUses > 0 ? RoleInfo.RoleColor : Color.gray, $"({RemainingUses})");

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(RemainingUses);
        // この会議で使った回数もModクライアントに送る(使い切った後も「自投票で使える」と出ないように)
        sender.Writer.Write(UsedThisMeeting);
        sender.Writer.Write(NotifyTargets.Count);
        foreach (var id in NotifyTargets) sender.Writer.Write(id);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        RemainingUses = reader.ReadInt32();
        UsedThisMeeting = reader.ReadInt32();
        NotifyTargets.Clear();
        var count = reader.ReadInt32();
        for (var i = 0; i < count; i++) NotifyTargets.Add(reader.ReadByte());
        NotifyTimer = NotifyTargets.Count > 0 ? NotifyDuration : 0;
    }

    bool ISelfVoter.CanUseVoted() => CanUseAbility;

    #region 会議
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
                Utils.SendMessage(string.Format(GetString("SkillMode"), GetString("Mode.OddityHunter"), GetString("Vote.OddityHunter")) + GetString("VoteSkillMode"), Player.PlayerId);
            if (status is VoteStatus.Skip)
                Utils.SendMessage(GetString("VoteSkillFin"), Player.PlayerId);
            if (status is VoteStatus.Vote)
                Suspect(votedForId);
            SetMode(Player, status is VoteStatus.Self);
            return false;
        }
        return true;
    }

    void Suspect(byte targetId)
    {
        var target = PlayerCatch.GetPlayerById(targetId);
        if (target == null) return;
        var targetName = UtilsName.GetPlayerColor(target, true);

        // 同じ会議で同じ人を2回怪しんでも回数は減らさない
        if (SuspectedThisMeeting.Contains(targetId))
        {
            Utils.SendMessage(string.Format(GetString("OddityHunterAlreadySuspected"), targetName) + "\n\n" + GetString("VoteSkillFin"), Player.PlayerId);
            return;
        }

        UsedThisMeeting++;
        RemainingUses--;
        SuspectedThisMeeting.Add(targetId);
        SendRPC();

        Logger.Info($"{Player.Data.GetLogPlayerName()} => {target.Data.GetLogPlayerName()} を怪しんだ", "OddityHunter");
        var title = Utils.ColorString(RoleInfo.RoleColor, GetString("OddityHunterResultTitle"));
        Utils.SendMessage(string.Format(GetString("OddityHunterSuspectDone"), targetName) + "\n\n" + GetString("VoteSkillFin"), Player.PlayerId, title);
    }

    public override void OnStartMeeting()
    {
        UsedThisMeeting = 0;
        // 「怪しまれている」の表示は会議で消す(OnReportDeadBodyはホストしか通らないので、Modクライアントでも消えるようここでも消す)
        NotifyTargets.Clear();
        NotifyTimer = 0;
        if (!AmongUsClient.Instance.AmHost) return;
        if (RevealNextMeeting.Count == 0) return;

        var targets = RevealNextMeeting.ToList();
        RevealNextMeeting.Clear();
        if (!Player.IsAlive()) return;

        var lines = new List<string>();
        // キルがないままインポスター陣営を当てたら、この会議の後に死ぬ
        var dieAfterMeeting = false;
        foreach (var targetId in targets)
        {
            var target = PlayerCatch.GetPlayerById(targetId);
            if (target == null) continue;
            var targetName = UtilsName.GetPlayerColor(target, true);
            var success = IRandom.Instance.Next(0, 100) < OptionChance.GetInt();
            Logger.Info($"{Player.Data.GetLogPlayerName()} => {target.Data.GetLogPlayerName()} 勘 {(success ? "成功" : "失敗")}", "OddityHunter");
            if (success && !KilledSinceSuspect && IsImpostorTeam(target)) dieAfterMeeting = true;
            lines.Add(success
                ? string.Format(GetString("OddityHunterResult"), targetName, GetTeamText(target))
                : string.Format(GetString("OddityHunterFailed"), targetName));
        }
        KilledSinceSuspect = false;
        if (lines.Count == 0) return;

        if (dieAfterMeeting)
        {
            Logger.Info($"{Player.Data.GetLogPlayerName()} キルがないままインポスター陣営を当てたので、会議の後に死ぬ", "OddityHunter");
            MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.Suicide, Player.PlayerId);
            lines.Add(GetString("OddityHunterDieNotice"));
        }

        var title = Utils.ColorString(RoleInfo.RoleColor, GetString("OddityHunterResultTitle"));
        var text = string.Join("\n", lines);
        _ = new LateTask(() => Utils.SendMessage(text, Player.PlayerId, title), 5f, "OddityHunter_Send", true);
    }

    /// <summary>インポスター陣営か(マッドメイトもインポスター陣営として扱う)</summary>
    static bool IsImpostorTeam(PlayerControl target)
        => target.GetCustomRole().GetCustomRoleTypes() is CustomRoleTypes.Impostor or CustomRoleTypes.Madmate;

    /// <summary>陣営の名前(マッドメイトはインポスター陣営として扱う)</summary>
    static string GetTeamText(PlayerControl target)
        => target.GetCustomRole().GetCustomRoleTypes() switch
        {
            CustomRoleTypes.Impostor or CustomRoleTypes.Madmate => Utils.ColorString(Palette.ImpostorRed, GetString("OddityHunterTeamImpostor")),
            CustomRoleTypes.Neutral => Utils.ColorString(Palette.DisabledGrey, GetString("OddityHunterTeamNeutral")),
            _ => Utils.ColorString(Palette.CrewmateBlue, GetString("OddityHunterTeamCrewmate")),
        };
    #endregion

    #region 怪しまれた人への通知
    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (SuspectedThisMeeting.Count == 0) return;

        // 次の会議で陣営を知らせる。ここからキルがあったかを数え直す
        RevealNextMeeting.AddRange(SuspectedThisMeeting);
        KilledSinceSuspect = false;

        NotifyTargets.Clear();
        foreach (var id in SuspectedThisMeeting)
        {
            var target = PlayerCatch.GetPlayerById(id);
            if (target == null || !target.IsAlive()) continue;
            NotifyTargets.Add(id);
        }
        SuspectedThisMeeting.Clear();
        NotifyTimer = NotifyTargets.Count > 0 ? NotifyDuration : 0;
        SendRPC();

        foreach (var id in NotifyTargets)
        {
            var target = PlayerCatch.GetPlayerById(id);
            target.RpcProtectedMurderPlayer();
            UtilsNotifyRoles.NotifyRoles(SpecifySeer: target);
        }
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (NotifyTargets.Count == 0) return;

        NotifyTimer -= Time.fixedDeltaTime;
        if (NotifyTimer > 0) return;

        var targets = NotifyTargets.ToList();
        NotifyTargets.Clear();
        NotifyTimer = 0;
        if (!AmongUsClient.Instance.AmHost) return;
        foreach (var id in targets)
        {
            var target = PlayerCatch.GetPlayerById(id);
            if (target != null) UtilsNotifyRoles.NotifyRoles(SpecifySeer: target);
        }
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        NotifyTargets.Clear();
        NotifyTimer = 0;
    }

    public string GetLowerTextOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != seen || isForMeeting) return "";
        if (!NotifyTargets.Contains(seer.PlayerId)) return "";

        var mes = Utils.ColorString(RoleInfo.RoleColor, GetString("OddityHunterSuspectedInfo"));
        return isForHud ? mes : $"<size=150%>{mes}</size>";
    }
    #endregion
}

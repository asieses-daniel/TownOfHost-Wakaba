using System.Linq;
using AmongUs.GameOptions;
using Hazel;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Modules;
using static TownOfHost.Modules.SelfVoteManager;

namespace TownOfHost.Roles.Madmate;

/// <summary>
/// TOHW オリジナル: マッドブレーカー
/// 道連れが発生しないマッドスニッチ。
/// かわりに、自投票してからスキップすると会議を強制的に終了できる(1回だけ)。
/// 能力を使ったマッドブレーカーは、その会議のあとに死亡する。
/// </summary>
public sealed class MadBreaker : RoleBase, IKillFlashSeeable, IDeathReasonSeeable, ISelfVoter
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(MadBreaker),
            player => new MadBreaker(player),
            CustomRoles.MadBreaker,
            () => OptionCanVent.GetBool() ? RoleTypes.Engineer : RoleTypes.Crewmate,
            CustomRoleTypes.Madmate,
            39100,
            SetupOptionItem,
            "Mb",
            "#928776",
            OptionSort: (3, 12),
            // マッドスニッチと同じく、クルー役職として設定・配役する(陣営はインポスター)
            tab: TabGroup.CrewmateRoles,
            introSound: () => GetIntroSound(RoleTypes.Impostor),
            assignInfo: new RoleAssignInfo(CustomRoles.MadBreaker, CustomRoleTypes.Crewmate)
        );
    public MadBreaker(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.ForRecompute)
    {
        canSeeKillFlash = OptionCanSeeKillFlash.GetBool();
        canSeeDeathReason = OptionCanSeeDeathReason.GetBool();

        canAlsoBeExposedToImpostor = OptionCanAlsoBeExposedToImpostor.GetBool();
        TaskTrigger = OptionTaskTrigger.GetInt();
        ExposedTaskTrigger = OptionExposedTaskTrigger.GetInt();

        MyTaskState.NeedTaskCount = OptionTaskTrigger.GetInt();
        IsUsed = false;
        ShowNotice = false;
        RevealAfterMeeting = false;
        CustomRoleManager.MarkOthers.Add(GetMarkOthers);
        CustomRoleManager.LowerOthers.Add(GetLowerTextOthers);
    }

    private static OptionItem OptionCanVent;
    private static OptionItem OptionCanAlsoBeExposedToImpostor;
    /// <summary>マッドブレーカーがインポスターを知るタスク数</summary>
    private static OptionItem OptionTaskTrigger;
    /// <summary>インポスターがマッドブレーカーを視認するタスク数。0ならインポスターを知るのと同じタイミング</summary>
    private static OptionItem OptionExposedTaskTrigger;
    private static OverrideTasksData Tasks;
    // 設定名はマッドスニッチと同じ文言を使う
    enum OptionName
    {
        MadSnitchCanAlsoBeExposedToImpostor,
        MadSnitchExposedTaskTrigger,
        MadmateCanFixLightsOut,
        MadmateCanFixComms,
        MadmateHasLighting,
        MadmateHasMoon,
        MadmateCanSeeKillFlash,
        MadmateCanSeeOtherVotes,
        MadmateCanSeeDeathReason,
        MadmateCanSeeImpostor,
        MadmateTellOption,
        MadmateVentCooldown,
        MadmateVentMaxTime,
        MadmateCanMovedByVent,
    }

    // マッドブレーカーだけの設定(マッドスニッチの設定とは別。道連れの設定はない)
    public static OptionItem OptionCanFixLightsOut;
    public static OptionItem OptionCanFixComms;
    public static OptionItem OptionHasLighting;
    public static OptionItem OptionHasMoon;
    public static OptionItem OptionCanSeeKillFlash;
    public static OptionItem OptionCanSeeOtherVotes;
    public static OptionItem OptionCanSeeDeathReason;
    public static OptionItem OptionCanSeeImpostor;
    public static OptionItem OptionTell;
    public static OptionItem OptionVentCooldown;
    public static OptionItem OptionVentMaxTime;
    public static OptionItem OptionCanMovedByVent;
    static readonly string[] TellChoices = { "NoProcessing", "Crewmate", "Madmate", "Impostor" };
    /// <summary>占われたときの結果(NotAssignedならそのまま)</summary>
    public static CustomRoles TellOpt()
        => TellChoices[OptionTell.GetValue()] switch
        {
            "Crewmate" => CustomRoles.Crewmate,
            "Madmate" => CustomRoles.Madmate,
            "Impostor" => CustomRoles.Impostor,
            _ => CustomRoles.NotAssigned,
        };

    private static bool canSeeKillFlash;
    private static bool canSeeDeathReason;
    private static bool canAlsoBeExposedToImpostor;
    private static int TaskTrigger;
    private static int ExposedTaskTrigger;

    /// <summary>会議の強制終了を使ったか</summary>
    bool IsUsed;

    public static void SetupOptionItem()
    {
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 10, GeneralOption.CanVent, false, false);
        OptionCanAlsoBeExposedToImpostor = BooleanOptionItem.Create(RoleInfo, 11, OptionName.MadSnitchCanAlsoBeExposedToImpostor, false, false);
        OptionExposedTaskTrigger = IntegerOptionItem.Create(RoleInfo, 13, OptionName.MadSnitchExposedTaskTrigger, new(0, 99, 1), 0, false, OptionCanAlsoBeExposedToImpostor)
            .SetValueFormat(OptionFormat.Pieces);
        OptionTaskTrigger = IntegerOptionItem.Create(RoleInfo, 12, GeneralOption.TaskTrigger, new(0, 99, 1), 1, false).SetValueFormat(OptionFormat.Pieces);
        Tasks = OverrideTasksData.Create(RoleInfo, 20);
        RoleAddAddons.Create(RoleInfo, 25);

        OptionCanFixLightsOut = BooleanOptionItem.Create(RoleInfo, 80, OptionName.MadmateCanFixLightsOut, false, false).SetColorcode("#ffcc66");
        OptionCanFixComms = BooleanOptionItem.Create(RoleInfo, 81, OptionName.MadmateCanFixComms, false, false).SetColorcode("#999999");
        OptionHasLighting = BooleanOptionItem.Create(RoleInfo, 82, OptionName.MadmateHasLighting, false, false).SetColorcode("#ec6800");
        OptionHasMoon = BooleanOptionItem.Create(RoleInfo, 83, OptionName.MadmateHasMoon, false, false).SetColorcode("#ffff33");
        OptionCanSeeKillFlash = BooleanOptionItem.Create(RoleInfo, 84, OptionName.MadmateCanSeeKillFlash, false, false).SetColorcode("#61b26c");
        OptionCanSeeOtherVotes = BooleanOptionItem.Create(RoleInfo, 85, OptionName.MadmateCanSeeOtherVotes, false, false).SetColorcode("#800080");
        OptionCanSeeDeathReason = BooleanOptionItem.Create(RoleInfo, 86, OptionName.MadmateCanSeeDeathReason, false, false).SetColorcode("#80ffdd");
        OptionCanSeeImpostor = BooleanOptionItem.Create(RoleInfo, 87, OptionName.MadmateCanSeeImpostor, false, false).SetColor(UtilsRoleText.GetRoleColor(CustomRoles.Snitch));
        OptionTell = StringOptionItem.Create(RoleInfo, 88, OptionName.MadmateTellOption, TellChoices, 0, false).SetColor(UtilsRoleText.GetRoleColor(CustomRoles.FortuneTeller));
        OptionVentCooldown = FloatOptionItem.Create(RoleInfo, 89, OptionName.MadmateVentCooldown, new(0f, 180f, 0.5f), 0f, false, OptionCanVent)
            .SetColorcode("#8cffff").SetValueFormat(OptionFormat.Seconds);
        OptionVentMaxTime = FloatOptionItem.Create(RoleInfo, 90, OptionName.MadmateVentMaxTime, new(0f, 180f, 0.5f), 0f, false, OptionCanVent)
            .SetZeroNotation(OptionZeroNotation.Infinity).SetColorcode("#8cffff").SetValueFormat(OptionFormat.Seconds);
        OptionCanMovedByVent = BooleanOptionItem.Create(RoleInfo, 91, OptionName.MadmateCanMovedByVent, true, false, OptionCanVent).SetColorcode("#8cffff");
    }

    #region マッドスニッチと同じ部分
    private bool KnowsImpostor()
    {
        return MyTaskState.HasCompletedEnoughCountOfTasks(TaskTrigger);
    }
    private bool IsExposedToImpostor()
    {
        if (!canAlsoBeExposedToImpostor) return false;
        if (ExposedTaskTrigger <= 0) return KnowsImpostor();
        return MyTaskState.HasCompletedEnoughCountOfTasks(ExposedTaskTrigger);
    }
    private void CheckAndAddNameColorToImpostors()
    {
        if (!KnowsImpostor()) return;

        foreach (var impostor in PlayerCatch.AllPlayerControls.Where(player => player.Is(CustomRoleTypes.Impostor)))
        {
            // マッドブレーカーの役職色はインポスターの赤ではないので、インポスターの名前は赤で見せる
            NameColorManager.Add(Player.PlayerId, impostor.PlayerId, "#ff1919");
        }
    }

    public override void Add()
    {
        CheckAndAddNameColorToImpostors();
    }
    public override bool OnCompleteTask(uint taskid)
    {
        CheckAndAddNameColorToImpostors();
        return true;
    }
    public static string GetMarkOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (
            !canAlsoBeExposedToImpostor ||
            !seer.Is(CustomRoleTypes.Impostor) ||
            seen.GetRoleClass() is not MadBreaker ten ||
            !ten.IsExposedToImpostor())
        {
            return string.Empty;
        }

        return Utils.ColorString(UtilsRoleText.GetRoleColor(CustomRoles.MadBreaker), "★");
    }

    public bool? CheckKillFlash(MurderInfo info) => canSeeKillFlash;
    public bool? CheckSeeDeathReason(PlayerControl seen) => canSeeDeathReason;
    public override CustomRoles TellResults(PlayerControl player) => TellOpt();
    #endregion

    #region 会議の強制終了
    bool CanUseAbility => !IsUsed && Player.IsAlive() && Canuseability();
    bool ISelfVoter.CanUseVoted() => CanUseAbility;

    /// <summary>会議後に全員へ「マッドブレーカーは誰か」を画面で知らせる秒数</summary>
    const float NoticeDuration = 5f;
    /// <summary>今、全員の画面に「マッドブレーカーは誰か」を出しているか</summary>
    bool ShowNotice;
    /// <summary>次のタスクターンの始めに画面で知らせるか(ホストのみ)</summary>
    bool RevealAfterMeeting;

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(IsUsed);
        sender.Writer.Write(ShowNotice);
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        IsUsed = reader.ReadBoolean();
        ShowNotice = reader.ReadBoolean();
    }

    string GetNoticeText() => string.Format(GetString("MadBreakerRevealed"), UtilsName.GetPlayerColor(Player, true));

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
                Utils.SendMessage(string.Format(GetString("SkillMode"), GetString("Mode.MadBreaker"), GetString("Vote.MadBreaker")) + GetString("MadBreakerSkillMode"), Player.PlayerId);
            if (status is VoteStatus.Vote)
                Utils.SendMessage(GetString("VoteSkillFin"), Player.PlayerId);
            SetMode(Player, status is VoteStatus.Self);
            if (status is VoteStatus.Skip)
            {
                ForceEndMeeting();
                return false;
            }
            // 自投票と、モード中の普通の投票は数えずに投票し直してもらう
            return false;
        }
        return true;
    }

    void ForceEndMeeting()
    {
        IsUsed = true;
        SendRPC();
        Logger.Info($"{Player.Data.GetLogPlayerName()} が会議を強制終了", "MadBreaker");
        UtilsGameLog.AddGameLog("MadBreaker", string.Format(GetString("MadBreaker.log"), UtilsName.GetPlayerColor(Player, true)));
        // 全員に、誰がマッドブレーカーかをチャットで知らせる
        Utils.SendMessage(GetNoticeText(), title: Utils.ColorString(RoleInfo.RoleColor, GetString("MadBreakerRevealedTitle")));
        RevealAfterMeeting = true;
        // 能力を使ったマッドブレーカーは会議後に死亡する(自殺扱い)
        MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.Suicide, Player.PlayerId);
        // 投票をすべて消し、スキップ1票で会議を終える(追放はされない)
        MeetingVoteManager.Instance.ClearAndExile(Player.PlayerId, SkipId);
    }
    #endregion

    #region 会議後に全員の画面で知らせる
    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || !RevealAfterMeeting) return;
        RevealAfterMeeting = false;

        ShowNotice = true;
        SendRPC();
        UtilsNotifyRoles.NotifyRoles();
        _ = new LateTask(() =>
        {
            if (!ShowNotice) return;
            ShowNotice = false;
            SendRPC();
            UtilsNotifyRoles.NotifyRoles();
        }, NoticeDuration, "MadBreaker_HideNotice", true);
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        if (!ShowNotice) return;
        ShowNotice = false;
        // MODクライアントにも通知を消したことを伝える
        SendRPC();
    }

    public string GetLowerTextOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer != seen || isForMeeting || !ShowNotice) return "";

        var mes = GetNoticeText();
        return isForHud ? mes : $"<size=150%>{mes}</size>";
    }
    #endregion
}

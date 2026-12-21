using System.Collections.Generic;
using System.Linq;
using Hazel;
using UnityEngine;
using AmongUs.GameOptions;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Neutral;
using static TownOfHost.Translator;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: タスクシェリフ<br/>
/// はじめはタスクモード(ゲーム上はクルーメイト)でタスクをこなし、割り当てられたタスクをすべて終えると、自動でシェリフモードになる。<br/>
/// シェリフモードでは、本人の画面だけインポスター扱いにしてキルボタンを出す(本物のインポスターはクルーに見せる)。<br/>
/// 撃てるのは 1 回だけ。撃ったら(キルでも自爆でも)次の会議のあとからずっとタスクモード。<br/>
/// 設定で許可したときは、会議で自分に 2 回投票してモードを切り替えられる(会議のあとから)。<br/>
/// 割り当てるタスクの数は設定で決められ(TaskAssignPatch で減らす)、タスク勝利にも数える。<br/>
/// 切り替えは、タスクの完了・会議の投票(どちらもホストに届く)と、ホストからの役職の付け直しで行うので、ホスト・Mod あり・Mod なしで同じ動きになる。
/// </summary>
public sealed class TaskSheriff : RoleBase, IKiller, ISchrodingerCatOwner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(TaskSheriff),
            player => new TaskSheriff(player),
            CustomRoles.TaskSheriff,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            40900,
            SetupOptionItem,
            "tsh",
            "#f8cd46",
            (2, 3),
            true,
            introSound: () => GetIntroSound(RoleTypes.Crewmate)
        );

    public TaskSheriff(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => HasTask.True
    )
    {
        CurrentKillCooldown = KillCooldown.GetFloat();
        Taskmode = true;
        Used = false;
        pendingSwitch = false;
        impostorRoleNow = false;
        ghostFixed = false;
        nowcool = FirstKillCooldown;
        LastCooltime = Mathf.CeilToInt(nowcool);
    }

    public static OptionItem KillCooldown;
    private static OptionItem MisfireKillsTarget;
    public static OptionItem TaskCount;
    private static OptionItem CanSwitchInMeeting;
    public static OptionItem CanKillNeutrals;
    public static OptionItem CanKillLovers;
    /// <summary>タスクモードか</summary>
    public bool Taskmode;
    /// <summary>一度撃ったか(キルでも自爆でも)</summary>
    bool Used;
    /// <summary>会議中に 1 回目の自投票をして、もう一度自投票すると切り替わる状態か [ホストのみ]</summary>
    bool pendingSwitch;
    /// <summary>今、本人の画面でインポスター扱いになっているか [ホストのみ]</summary>
    bool impostorRoleNow;
    /// <summary>インポスター扱いのまま死んだときに、クルーの幽霊に付け直したか [ホストのみ]</summary>
    bool ghostFixed;
    /// <summary>キルクールダウンの残り(タスクモードの間も進む)</summary>
    float nowcool;
    int LastCooltime;
    /// <summary>最初のターンのキルクールダウン(インポスターと同じ10秒で固定)</summary>
    const float FirstKillCooldown = 10f;
    enum OptionName
    {
        SheriffMisfireKillsTarget,
        SheriffCanKillNeutrals,
        SheriffCanKill,
        SheriffCanKillLovers,
        TaskSheriffTaskCount,
        TaskSheriffCanSwitchInMeeting,
    }
    public static Dictionary<CustomRoles, OptionItem> KillTargetOptions = new();
    public static Dictionary<ISchrodingerCatOwner.TeamType, OptionItem> SchrodingerCatKillTargetOptions = new();
    public float CurrentKillCooldown = 30;
    public static readonly string[] KillOption =
    {
        "SheriffCanKillAll", "SheriffCanKillSeparately"
    };

    public ISchrodingerCatOwner.TeamType SchrodingerCatChangeTo => ISchrodingerCatOwner.TeamType.Crew;

    private static void SetupOptionItem()
    {
        KillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 990f, 1f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OverrideKilldistance.Create(RoleInfo, 8);
        TaskCount = IntegerOptionItem.Create(RoleInfo, 11, OptionName.TaskSheriffTaskCount, new(1, 99, 1), 6, false)
            .SetValueFormat(OptionFormat.Pieces);
        CanSwitchInMeeting = BooleanOptionItem.Create(RoleInfo, 12, OptionName.TaskSheriffCanSwitchInMeeting, false, false);
        MisfireKillsTarget = BooleanOptionItem.Create(RoleInfo, 15, OptionName.SheriffMisfireKillsTarget, false, false);
        SetUpKillTargetOption(CustomRoles.Madmate, 13);
        CanKillNeutrals = StringOptionItem.Create(RoleInfo, 14, OptionName.SheriffCanKillNeutrals, KillOption, 0, false);
        SetUpNeutralOptions(30);
        CanKillLovers = BooleanOptionItem.Create(RoleInfo, 22, OptionName.SheriffCanKillLovers, true, false);
        OverrideTasksData.Create(RoleInfo, 16);
    }

    /// <summary>割り当てるタスクの上限(TaskAssignPatch から使う)</summary>
    public static int MaxTasks => TaskCount?.GetInt() ?? int.MaxValue;

    public static void SetUpNeutralOptions(int idOffset)
    {
        foreach (var neutral in CustomRolesHelper.AllStandardRoles.Where(x => x.IsNeutral()).ToArray())
        {
            if (neutral is CustomRoles.SchrodingerCat) continue;
            // TOHW: 削除したエンプティネスの設定IDを空けておく(保存済みの設定が後ろの役職にずれないように)
            if (neutral is CustomRoles.Fox) idOffset++;
            SetUpKillTargetOption(neutral, idOffset, true, CanKillNeutrals);
            idOffset++;
        }
        foreach (var catType in EnumHelper.GetAllValues<ISchrodingerCatOwner.TeamType>())
        {
            if ((byte)catType < 50)
            {
                continue;
            }
            SetUpSchrodingerCatKillTargetOption(catType, idOffset, true, CanKillNeutrals);
            idOffset++;
        }
    }
    public static void SetUpKillTargetOption(CustomRoles role, int idOffset, bool defaultValue = true, OptionItem parent = null)
    {
        var id = RoleInfo.ConfigId + idOffset;
        if (parent == null) parent = RoleInfo.RoleOption;
        var roleName = UtilsRoleText.GetRoleName(role);
        Dictionary<string, string> replacementDic = new() { { "%role%", Utils.ColorString(UtilsRoleText.GetRoleColor(role), roleName) } };
        KillTargetOptions[role] = BooleanOptionItem.Create(id, OptionName.SheriffCanKill + "%role%", defaultValue, RoleInfo.Tab, false).SetParent(parent).SetParentRole(CustomRoles.TaskSheriff);
        KillTargetOptions[role].ReplacementDictionary = replacementDic;
    }
    public static void SetUpSchrodingerCatKillTargetOption(ISchrodingerCatOwner.TeamType catType, int idOffset, bool defaultValue = true, OptionItem parent = null)
    {
        var id = RoleInfo.ConfigId + idOffset;
        parent ??= RoleInfo.RoleOption;
        // (%team%陣営)
        var inTeam = GetString("In%team%", new Dictionary<string, string>() { ["%team%"] = GetRoleString(catType.ToString()) });
        // シュレディンガーの猫(%team%陣営)
        var catInTeam = Utils.ColorString(SchrodingerCat.GetCatColor(catType), UtilsRoleText.GetRoleName(CustomRoles.SchrodingerCat) + inTeam);
        Dictionary<string, string> replacementDic = new() { ["%role%"] = catInTeam };
        SchrodingerCatKillTargetOptions[catType] = BooleanOptionItem.Create(id, OptionName.SheriffCanKill + "%role%", defaultValue, RoleInfo.Tab, false).SetParent(parent).SetParentRole(CustomRoles.TaskSheriff);
        SchrodingerCatKillTargetOptions[catType].ReplacementDictionary = replacementDic;
    }
    public override void Add()
    {
        CurrentKillCooldown = KillCooldown.GetFloat();
        nowcool = FirstKillCooldown;
    }
    private void SendRPC()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        using var sender = CreateSender();
        sender.Writer.Write(Taskmode);
        sender.Writer.Write(Used);
        sender.Writer.Write(nowcool);
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        Taskmode = reader.ReadBoolean();
        Used = reader.ReadBoolean();
        nowcool = reader.ReadSingle();
    }

    public float CalculateKillCooldown()
        => Used ? 999f : Taskmode ? CurrentKillCooldown : Mathf.Max(nowcool, 0.1f);
    public bool CanUseKillButton() => Player.IsAlive() && !Taskmode && !Used;
    public bool CanUseImpostorVentButton() => false;
    public bool CanUseSabotageButton() => false;
    /// <summary>会議でモードを切り替えられるか(設定で許可、撃つ前、タスクが残っている)</summary>
    bool CanSwitchByVote() => CanSwitchInMeeting.GetBool() && Player.IsAlive() && !Used && !IsTaskFinished;
    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(false);
    }

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (!Is(info.AttemptKiller) || info.IsSuicide) return;
        if (!CanUseKillButton() || nowcool > 0.5f)
        {
            info.DoKill = false;
            return;
        }

        (var killer, var target) = info.AttemptTuple;
        // 撃てるのは 1 回だけ。次の会議のあとからずっとタスクモードになる
        Used = true;
        Logger.Info($"{killer.GetNameWithRole().RemoveHtmlTags()} が撃った(以降はタスクモード)", "TaskSheriff");

        if (!CanBeKilledBy(target))
        {
            PlayerState.GetByPlayerId(killer.PlayerId).DeathReason = CustomDeathReason.Misfire;
            UtilsGameLog.AddGameLog("Sheriff", string.Format(GetString("SheriffMissLog"), UtilsName.GetPlayerColor(target.PlayerId)));
            _ = new LateTask(() => killer.RpcMurderPlayer(killer), Main.LagTime, "TaskSheMiss");
            if (!MisfireKillsTarget.GetBool())
            {
                info.DoKill = false;
            }
        }
        SendRPC();
        // もう撃てないので、キルボタンのクールダウンを長くしておく(役職は次の会議のあとにクルーメイトへ戻す)
        _ = new LateTask(() =>
        {
            if (Player != null && Player.IsAlive()) Player.SetKillCooldown(999f);
        }, 0.5f, "TaskSheriff Used", true);
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    #region 会議での切り替え(自分に 2 回投票する)
    public override bool CheckVoteAsVoter(byte votedForId, PlayerControl voter)
    {
        if (!Is(voter)) return true;
        if (!CanSwitchByVote())
        {
            pendingSwitch = false;
            return true;
        }
        if (votedForId == Player.PlayerId)
        {
            if (!pendingSwitch)
            {
                // 1 回目: 確認だけ。票は数えない(投票の印も出さない)
                pendingSwitch = true;
                Utils.SendMessage(string.Format(GetString("TaskSheriffSwitchConfirm"), ModeName(!Taskmode)), Player.PlayerId,
                    Utils.ColorString(RoleInfo.RoleColor, GetString("TaskSheriff")));
                return false;
            }
            // 2 回目: 切り替える。会議のあとの役職に反映する。票は数えないので、投票し直してもらう
            pendingSwitch = false;
            Taskmode = !Taskmode;
            SendRPC();
            Logger.Info($"{Player.Data.GetLogPlayerName()}: 次のタスクターンは{(Taskmode ? "タスク" : "シェリフ")}モード", "TaskSheriff");
            Utils.SendMessage(string.Format(GetString("TaskSheriffSwitched"), ModeName(Taskmode)), Player.PlayerId,
                Utils.ColorString(RoleInfo.RoleColor, GetString("TaskSheriff")));
            return false;
        }
        if (pendingSwitch)
        {
            pendingSwitch = false;
            Utils.SendMessage(GetString("TaskSheriffSwitchCancel"), Player.PlayerId,
                Utils.ColorString(RoleInfo.RoleColor, GetString("TaskSheriff")));
        }
        return true;
    }

    static string ModeName(bool taskmode) => GetString(taskmode ? "TaskSheriffTaskMode" : "TaskSheriffSheriffMode");

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        pendingSwitch = false;
        // 撃ったあとは、この会議のあとからずっとタスクモード
        if (Used && !Taskmode)
        {
            Taskmode = true;
            SendRPC();
        }
    }

    /// <summary>会議のあとの役職: タスクモードならクルーメイト、シェリフモードならインポスター扱い(本人の画面だけ)</summary>
    public override RoleTypes? AfterMeetingRole => Taskmode || ModKillButton ? RoleTypes.Crewmate : RoleTypes.Impostor;

    /// <summary>キルボタンを Mod が出すか(ホストと Mod を入れた人)。この場合は役職を付け直さないので、黒い画面が出ない</summary>
    bool ModKillButton => Player != null && (Player.AmOwner || Player.IsModClient());

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        impostorRoleNow = Player.IsAlive() && !Taskmode && !ModKillButton;
        ghostFixed = false;
        // 2ターン目からは、会議のあとに設定のキルクールダウンから数え直す(最初のターンだけ10秒)
        nowcool = CurrentKillCooldown;
        LastCooltime = Mathf.CeilToInt(nowcool);
        SendRPC();
        if (!Player.IsAlive() || Taskmode) return;
        // シェリフモード: タスクモードの間に進んだキルクールダウンを引き継ぐ
        _ = new LateTask(() =>
        {
            if (Player != null && Player.IsAlive() && !Taskmode && !Used)
                Player.SetKillCooldown(Mathf.Max(nowcool, 0.1f));
        }, 2f, "TaskSheriff KeepCooldown", true);
    }
    #endregion

    /// <summary>タスクターンの途中でシェリフモードにする(本人の画面の役職を付け直す) [ホストのみ]</summary>
    void SwitchToSheriffNow()
    {
        Taskmode = false;
        pendingSwitch = false;
        impostorRoleNow = !ModKillButton;
        Logger.Info($"{Player.Data.GetLogPlayerName()}: タスクを終えたのでシェリフモードに切り替え", "TaskSheriff");
        // ホストと Mod を入れた人はクルーメイトのまま(キルボタンは Mod が出す)。Mod なしの人は本人の画面だけインポスター扱いにする
        if (!ModKillButton)
        {
            foreach (var pc in PlayerCatch.AllAlivePlayerControls)
            {
                // 本物のインポスターが仲間に見えないようにする
                if (pc.GetCustomRole().IsImpostor())
                    pc.RpcSetRoleDesync(RoleTypes.Scientist, Player.GetClientId());
            }
            Player.RpcSetRoleDesync(RoleTypes.Impostor, Player.GetClientId());
        }
        SendRPC();
        // ラグで溜まる一瞬前に撃てないよう、残りのキルクールダウンを引き継ぐ
        Player.SetKillCooldown(Mathf.Max(nowcool, 0.1f), delay: true);
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    public override bool CanTask()
    {
        if (!Player.IsAlive()) return true;
        // シェリフモードの間はタスクができない
        return Taskmode;
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (GameStates.CalledMeeting || GameStates.Intro || !GameStates.IsInTask) return;

        if (!player.IsAlive())
        {
            // インポスター扱いのまま死ぬと、ゲーム上はインポスターの幽霊になるので、クルーの幽霊に付け直す
            if (AmongUsClient.Instance.AmHost && impostorRoleNow && !ghostFixed)
            {
                ghostFixed = true;
                _ = new LateTask(() =>
                {
                    if (Player != null && !Player.IsAlive()) Player.RpcSetRoleDesync(RoleTypes.CrewmateGhost, Player.GetClientId());
                }, 1f, "TaskSheriff Ghost", true);
            }
            return;
        }

        // 残り時間の表示用に、Mod クライアントでも同じように数える
        if (nowcool > 0) nowcool -= Time.fixedDeltaTime;
        else nowcool = 0;
        var now = Mathf.CeilToInt(nowcool);
        // 自分の画面のキルボタンの秒数を、名前の横の秒数に合わせる
        if (player.AmOwner && !Taskmode && !Used && Mathf.Abs(player.killTimer - nowcool) > 0.2f)
            player.SetKillTimer(nowcool);
        if (!AmongUsClient.Instance.AmHost)
        {
            LastCooltime = now;
            return;
        }
        // 割り当てられたタスクをすべて終えたら、撃つ前なら自動でシェリフモードにする
        if (Taskmode && !Used && IsTaskFinished)
            SwitchToSheriffNow();
        if (now != LastCooltime)
        {
            LastCooltime = now;
            // キルクールダウンは、タスクモードの間も名前の下に出す(1 秒ごとに更新)
            if (!Used && player != PlayerControl.LocalPlayer)
                UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: player);
        }
    }

    public override string GetProgressText(bool comms = false, bool gamelog = false)
    {
        if (gamelog) return "";
        var text = Taskmode ? " [Task]" : " [Sheriff]";
        // 試合中は、キルクールの残り秒数を横に出す
        if (!Used && LastCooltime > 0 && !GameStates.IsMeeting) text += $" {LastCooltime}";
        return Utils.ColorString(Taskmode ? Color.cyan : Color.yellow, text);
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (!Is(seer) || seer.PlayerId != seen.PlayerId || !Player.IsAlive()) return "";
        // 今のモードと、キルクールダウンの秒数をいつも出す
        // Mod なしの人の画面(名前の下)では、試合中は何も出さない(秒数は名前の横の [Task] / [Sheriff] に出す)
        if (!isForHud && !isForMeeting) return "";
        var mes = ModeName(Taskmode);
        if (Used) mes += " " + GetString("TaskSheriffShotDone");
        else
        {
            if (!isForMeeting)
            {
                var cool = LastCooltime > 0 ? string.Format(GetString("TaskSheriffCooldown"), LastCooltime) : GetString("TaskSheriffCooldownReady");
                mes += " " + cool;
            }
            else if (CanSwitchByVote())
                mes += " " + string.Format(GetString("TaskSheriffMeetingHint"), ModeName(!Taskmode));
        }
        return isForHud ? mes : $"<size=50%>{mes}</size>";
    }

    public static bool CanBeKilledBy(PlayerControl player)
    {
        var cRole = player.GetCustomRole();

        if (player.GetRoleClass() is SchrodingerCat schrodingerCat)
        {
            if (schrodingerCat.Team == ISchrodingerCatOwner.TeamType.None)
            {
                Logger.Warn($"シェリフ({player.GetRealName()})にキルされたシュレディンガーの猫のロールが変化していません", nameof(TaskSheriff));
                return false;
            }
            else
            {
                if (player.IsLovers() && CanKillLovers.GetBool()) return true;
            }
            return schrodingerCat.Team switch
            {
                ISchrodingerCatOwner.TeamType.Mad => KillTargetOptions.TryGetValue(CustomRoles.Madmate, out var option) && option.GetBool(),
                ISchrodingerCatOwner.TeamType.Crew => false,
                _ => CanKillNeutrals.GetValue() == 0 || (SchrodingerCatKillTargetOptions.TryGetValue(schrodingerCat.Team, out var option) && option.GetBool()),
            };
        }

        if (player.IsLovers() && CanKillLovers.GetBool()) return true;

        if (cRole == CustomRoles.SKMadmate) return KillTargetOptions.TryGetValue(CustomRoles.Madmate, out var option) && option.GetBool();
        if (player.Is(CustomRoles.Amanojaku)) return CanKillNeutrals.GetValue() == 0;

        return cRole.GetCustomRoleTypes() switch
        {
            CustomRoleTypes.Impostor => true,
            CustomRoleTypes.Madmate => KillTargetOptions.TryGetValue(CustomRoles.Madmate, out var option) && option.GetBool(),
            CustomRoleTypes.Neutral => CanKillNeutrals.GetValue() == 0 || (KillTargetOptions.TryGetValue(cRole, out var option) && option.GetBool()),
            CustomRoleTypes.Crewmate => false,
            _ => false,
        };
    }
    public bool OverrideKillButton(out string text)
    {
        text = "Sheriff_Kill";
        return true;
    }
}

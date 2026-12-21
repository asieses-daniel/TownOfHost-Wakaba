using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using static TownOfHost.Modules.SelfVoteManager;

namespace TownOfHost.Roles.Neutral;

/// <summary>
/// TOHW オリジナル: 肉うどん(第三陣営)<br/>
/// タスクを設定数終える(または、サボタージュを設定数直す)と、会議で自投票して破壊モードになれる。<br/>
/// 破壊モードで 2 人に投票すると、1 人目が「肉」、2 人目が「うどん」になる。<br/>
/// 以降のタスクターン中に、肉とうどんが同じ部屋に入った瞬間、ほかの全員を破壊して肉うどんが単独勝利する。<br/>
/// 肉・うどんは選び直せない。どちらかが死んだら、次の会議で肉うどんが誰かを全員に知らせる。<br/>
/// タスクターン開始時(スポーンした時点)ですでに同じ部屋にいる場合は数えない。いったん離れてから入ったときに発動する。<br/>
/// すべてホストで判定するので、Mod を入れていない人も遊べる。
/// </summary>
public sealed class NikuUdon : RoleBase, ISelfVoter
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(NikuUdon),
            player => new NikuUdon(player),
            CustomRoles.NikuUdon,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Neutral,
            40600,
            SetupOptionItem,
            "nu",
            "#c8823c",
            (3, 3)
        );
    public NikuUdon(PlayerControl player)
    : base(
        RoleInfo,
        player,
        () => UnlockByTask ? HasTask.ForRecompute : HasTask.False
    )
    {
        UnlockByTask = (UnlockType)OptionUnlockType.GetValue() == UnlockType.NikuUdonByTask;
        NeedTasks = OptionNeedTasks.GetInt();
        NeedSabotages = OptionNeedSabotages.GetInt();
        WinOnlyAlive = OptionWinOnlyAlive.GetBool();

        Niku = byte.MaxValue;
        Udon = byte.MaxValue;
        FixedSabotages = 0;
        fixing.Clear();
        baselineTaken = false;
        wasTogether = false;
        destroyed = false;
        revealed = false;
    }

    static OptionItem OptionUnlockType;
    static OptionItem OptionNeedTasks;
    static OptionItem OptionNeedSabotages;
    static OptionItem OptionWinOnlyAlive;
    enum OptionName
    {
        NikuUdonUnlockType,
        NikuUdonNeedTasks,
        NikuUdonNeedSabotages,
        NikuUdonWinOnlyAlive,
    }
    enum UnlockType
    {
        NikuUdonByTask,
        NikuUdonBySabotage,
    }

    static bool UnlockByTask;
    static int NeedTasks;
    static int NeedSabotages;
    static bool WinOnlyAlive;

    /// <summary>肉・うどんに選んだ人(まだなら byte.MaxValue)</summary>
    byte Niku, Udon;
    /// <summary>直したサボタージュの数(自分が修理に関わったサボタージュが直った回数)</summary>
    int FixedSabotages;
    /// <summary>今まさに修理に関わっているサボタージュ</summary>
    readonly HashSet<SystemTypes> fixing = new();
    /// <summary>このタスクターンの最初の状態(スポーン時に同じ部屋か)を取ったか</summary>
    bool baselineTaken;
    /// <summary>前に見たとき、肉とうどんが同じ部屋にいたか</summary>
    bool wasTogether;
    bool destroyed;
    /// <summary>肉かうどんが死んだので、肉うどんが誰かを全員に知らせたか</summary>
    bool revealed;

    private static void SetupOptionItem()
    {
        SoloWinOption.Create(RoleInfo, 10, defo: 1);
        OptionUnlockType = StringOptionItem.Create(RoleInfo, 11, OptionName.NikuUdonUnlockType, EnumHelper.GetAllNames<UnlockType>(), 0, false);
        OptionNeedTasks = IntegerOptionItem.Create(RoleInfo, 12, OptionName.NikuUdonNeedTasks, new(1, 30, 1), 3, false)
            .SetValueFormat(OptionFormat.Pieces);
        OptionNeedSabotages = IntegerOptionItem.Create(RoleInfo, 13, OptionName.NikuUdonNeedSabotages, new(1, 15, 1), 2, false)
            .SetValueFormat(OptionFormat.Times);
        OptionWinOnlyAlive = BooleanOptionItem.Create(RoleInfo, 14, OptionName.NikuUdonWinOnlyAlive, true, false);
        OverrideTasksData.Create(RoleInfo, 20);
    }

    /// <summary>能力を使えるようになったか</summary>
    bool Unlocked => UnlockByTask
        ? MyTaskState.CompletedTasksCount >= NeedTasks
        : FixedSabotages >= NeedSabotages;
    bool Chosen => Niku != byte.MaxValue && Udon != byte.MaxValue;
    /// <summary>肉・うどんは一度選んだら選び直せない</summary>
    bool CanChoose => Unlocked && Player.IsAlive() && !Chosen;
    static bool IsAliveTarget(byte id) => PlayerCatch.GetPlayerById(id)?.IsAlive() == true;

    bool ISelfVoter.CanUseVoted() => Canuseability() && CanChoose;

    public override bool CheckVoteAsVoter(byte votedForId, PlayerControl voter)
    {
        if (voter.PlayerId != Player.PlayerId || !Canuseability() || !CanChoose) return true;

        if (CheckSelfVoteMode(Player, votedForId, out var status))
        {
            if (status is VoteStatus.Self)
            {
                // 破壊モードに入ったら、選び直す
                Niku = byte.MaxValue;
                Udon = byte.MaxValue;
                SendRPC();
                Utils.SendMessage(string.Format(GetString("SkillMode"), GetString("Mode.NikuUdon"), GetString("Vote.NikuUdon")) + GetString("VoteSkillMode"), Player.PlayerId);
            }
            if (status is VoteStatus.Skip)
            {
                SetMode(Player, false);
                Utils.SendMessage(GetString("VoteSkillFin"), Player.PlayerId);
            }
            if (status is VoteStatus.Vote)
            {
                Choose(votedForId);
            }
            return false;
        }
        return true;
    }

    /// <summary>1 人目を肉、2 人目をうどんにする</summary>
    void Choose(byte votedForId)
    {
        var target = PlayerCatch.GetPlayerById(votedForId);
        if (target == null || !target.IsAlive() || votedForId == Player.PlayerId) return;

        if (Niku == byte.MaxValue)
        {
            Niku = votedForId;
            SendRPC();
            Utils.SendMessage(string.Format(GetString("NikuUdonChoseNiku"), UtilsName.GetPlayerColor(target, true)), Player.PlayerId);
            return;
        }
        if (votedForId == Niku) return;
        Udon = votedForId;
        SendRPC();
        SetMode(Player, false);
        Utils.SendMessage(string.Format(GetString("NikuUdonChoseUdon"), UtilsName.GetPlayerColor(PlayerCatch.GetPlayerById(Niku), true), UtilsName.GetPlayerColor(target, true)), Player.PlayerId);
        UtilsGameLog.AddGameLog("NikuUdon", string.Format(GetString("NikuUdonLog"), UtilsName.GetPlayerColor(Player, true), UtilsName.GetPlayerColor(PlayerCatch.GetPlayerById(Niku), true), UtilsName.GetPlayerColor(target, true)));
    }

    public override void OnFixSabotage(PlayerControl player, SystemTypes systemTypes, byte amount)
    {
        if (UnlockByTask || player == null || player.PlayerId != Player.PlayerId) return;
        // 起きているサボタージュの修理に関わったら覚えておき、直ったときに 1 回と数える
        if (Utils.IsActive(systemTypes)) fixing.Add(systemTypes);
    }

    /// <summary>肉かうどんが死んでいたら、この会議で肉うどんが誰かを全員に知らせる(1 回だけ)</summary>
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        if (!AmongUsClient.Instance.AmHost || revealed || !Chosen) return;
        if (IsAliveTarget(Niku) && IsAliveTarget(Udon)) return;
        revealed = true;
        var title = Utils.ColorString(RoleInfo.RoleColor, GetString("NikuUdon"));
        var message = string.Format(GetString("NikuUdonRevealMessage"), UtilsName.GetPlayerColor(Player, true));
        Utils.SendMessage(message, title: title);
        MeetingHudPatch.StartPatch.meetingsends.Add((byte.MaxValue, title, message));
        UtilsGameLog.AddGameLog("NikuUdon", message);
    }

    public override void OnStartMeeting()
    {
        baselineTaken = false;
        wasTogether = false;
    }

    public override void AfterMeetingTasks()
    {
        baselineTaken = false;
        wasTogether = false;
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || destroyed) return;

        // 直したサボタージュを数える
        if (fixing.Count > 0)
        {
            foreach (var system in fixing.ToArray())
            {
                if (Utils.IsActive(system)) continue;
                fixing.Remove(system);
                FixedSabotages++;
                SendRPC();
                Logger.Info($"直したサボタージュ: {system} ({FixedSabotages}/{NeedSabotages})", "NikuUdon");
                UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
            }
        }

        if (!Chosen || !GameStates.IsInTask || GameStates.IsMeeting || ExileController.Instance != null) return;
        if (WinOnlyAlive && !Player.IsAlive()) return;

        var niku = PlayerCatch.GetPlayerById(Niku);
        var udon = PlayerCatch.GetPlayerById(Udon);
        if (niku == null || udon == null || !niku.IsAlive() || !udon.IsAlive())
        {
            wasTogether = false;
            return;
        }
        // スポーンするまで(エアシップのスポーン選択など)は見ない
        if (!PlayerState.GetByPlayerId(Niku).HasSpawned || !PlayerState.GetByPlayerId(Udon).HasSpawned) return;

        var together = InSameRoom(niku, udon);
        if (!baselineTaken)
        {
            // スポーンした時点で同じ部屋なら数えない(いったん離れてから入ったときに発動する)
            baselineTaken = true;
            wasTogether = together;
            return;
        }
        if (together && !wasTogether)
        {
            DestroyEverything();
            return;
        }
        wasTogether = together;
    }

    static bool InSameRoom(PlayerControl a, PlayerControl b)
    {
        var ra = a.GetPlainShipRoom();
        var rb = b.GetPlainShipRoom();
        if (ra == null || rb == null) return false;
        if (ra.RoomId == SystemTypes.Hallway || rb.RoomId == SystemTypes.Hallway) return false;
        return ra.RoomId == rb.RoomId;
    }

    /// <summary>すべてを破壊し、肉うどんが単独勝利する</summary>
    void DestroyEverything()
    {
        destroyed = true;
        Logger.Info($"肉({Niku})とうどん({Udon})が同じ部屋に入ったので、すべてを破壊する", "NikuUdon");
        UtilsGameLog.AddGameLog("NikuUdon", GetString("NikuUdonDestroyLog"));
        Utils.AllPlayerKillFlash();
        foreach (var pc in PlayerCatch.AllAlivePlayerControls)
        {
            if (pc.PlayerId == Player.PlayerId)
            {
                RPC.PlaySoundRPC(pc.PlayerId, Sounds.KillSound);
                continue;
            }
            pc.SetRealKiller(Player);
            pc.RpcMurderPlayer(pc);
            var state = PlayerState.GetByPlayerId(pc.PlayerId);
            state.DeathReason = CustomDeathReason.Bombed;
            state.SetDead();
        }
        if (CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.NikuUdon, Player.PlayerId))
        {
            CustomWinnerHolder.NeutralWinnerIds.Add(Player.PlayerId);
        }
    }

    /// <summary>
    /// 直したサボタージュの数と、選んだ肉・うどんを Mod ありの人に送る [ホストのみ]。
    /// 数えるのはホストだけなので、送らないと Mod ありの本人の画面では数が 0 のまま、会議で能力も使えない
    /// </summary>
    void SendRPC()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        using var sender = CreateSender();
        sender.Writer.Write(FixedSabotages);
        sender.Writer.Write(Niku);
        sender.Writer.Write(Udon);
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        FixedSabotages = reader.ReadInt32();
        Niku = reader.ReadByte();
        Udon = reader.ReadByte();
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
    {
        if (UnlockByTask) return "";
        var color = Unlocked ? RoleInfo.RoleColorCode : "#888888";
        return $"<{color}>({FixedSabotages}/{NeedSabotages})</color>";
    }

    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (seer.PlayerId != Player.PlayerId || !Chosen) return "";
        if (seen.PlayerId == Niku) return $"<{RoleInfo.RoleColorCode}>({GetString("NikuUdonNiku")})</color>";
        if (seen.PlayerId == Udon) return $"<{RoleInfo.RoleColorCode}>({GetString("NikuUdonUdon")})</color>";
        return "";
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer.PlayerId != Player.PlayerId || seen.PlayerId != Player.PlayerId || !Player.IsAlive()) return "";
        string mes;
        if (!Unlocked)
            mes = UnlockByTask
                ? string.Format(GetString("NikuUdonLowerTask"), MyTaskState.CompletedTasksCount, NeedTasks)
                : string.Format(GetString("NikuUdonLowerSabotage"), FixedSabotages, NeedSabotages);
        else if (isForMeeting && CanChoose && Canuseability())
            mes = GetString("NikuUdonLowerMeeting");
        else if (Chosen)
            mes = string.Format(GetString("NikuUdonLowerChosen"), UtilsName.GetPlayerColor(PlayerCatch.GetPlayerById(Niku), true), UtilsName.GetPlayerColor(PlayerCatch.GetPlayerById(Udon), true));
        else
            mes = GetString("NikuUdonLowerReady");
        mes = $"<{RoleInfo.RoleColorCode}>{mes}</color>";
        return isForHud ? $"<size=130%>{mes}</size>" : $"<size=80%>{mes}</size>";
    }
}

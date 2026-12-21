using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

using TownOfHost.Roles.Core;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// TOHW オリジナル: ボタン狂信者
/// 設定した回数だけ、ランダムな他のプレイヤーの「ボタンを押せる権利」を使って緊急ボタンを押せる。
/// (押せる回数は「自分の回数 + 能力の回数」になり、能力の分を使うと、ランダムな誰かの残り回数が1減る)
/// 奪った回数はホスト側だけで数え、奪われた人が押したときに会議を止める。
/// (奪われた人の残り回数そのものを減らすと、その人に届く設定と画面の残り回数が食い違い、会議後に暗転した疑いがあるため)
/// </summary>
public sealed class ButtonFanatic : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(ButtonFanatic),
            player => new ButtonFanatic(player),
            CustomRoles.ButtonFanatic,
            () => RoleTypes.Crewmate,
            CustomRoleTypes.Crewmate,
            39800,
            SetupOptionItem,
            "Bf",
            "#FFFEBE",
            (3, 18)
        );
    public ButtonFanatic(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        RemainingUses = OptionUseLimit.GetInt();
        TakenButtons.Clear();
        // ゲーム開始時に、押せる回数を能力の分だけ増やしておく
        // (Mod なしの人の画面のボタン回数も、この値から決まる)
        MyState.NumberOfRemainingButtons += RemainingUses;
    }

    static OptionItem OptionUseLimit;
    enum OptionName { ButtonFanaticUseLimit }
    static void SetupOptionItem()
    {
        OptionUseLimit = IntegerOptionItem.Create(RoleInfo, 10, OptionName.ButtonFanaticUseLimit, new(1, 15, 1), 1, false)
            .SetValueFormat(OptionFormat.Times);
    }

    /// <summary>他の人の権利を使って押せる残り回数</summary>
    int RemainingUses;
    /// <summary>ボタンを押す権利を奪われた人と、奪われた回数 [ホストのみ]</summary>
    static readonly Dictionary<byte, int> TakenButtons = new();
    /// <summary>奪われた分を引いた、本当に押せる残り回数</summary>
    static float RealRemainingButtons(PlayerControl player)
        => player.GetPlayerState().NumberOfRemainingButtons - TakenButtons.GetValueOrDefault(player.PlayerId);

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Utils.ColorString(RemainingUses > 0 ? RoleInfo.RoleColor : Color.gray, $"({RemainingUses})");

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(RemainingUses);
    }
    public override void ReceiveRPC(MessageReader reader) => RemainingUses = reader.ReadInt32();

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        // 自分が緊急ボタンを押したときだけ
        if (target != null || reporter?.PlayerId != Player.PlayerId || RemainingUses <= 0) return;

        // まだボタンを押せる、生きている他の人からランダムに選ぶ
        var candidates = PlayerCatch.AllAlivePlayerControls
            .Where(pc => pc.PlayerId != Player.PlayerId && RealRemainingButtons(pc) > 0)
            .ToArray();
        if (candidates.Length == 0)
        {
            // 誰も権利を持っていないので、自分の分を使ったことになる
            Logger.Info($"{Player.Data.GetLogPlayerName()}: 権利を持っている人がいないので自分の分を使った", "ButtonFanatic");
            return;
        }

        var victim = candidates[IRandom.Instance.Next(0, candidates.Length)];
        TakenButtons[victim.PlayerId] = TakenButtons.GetValueOrDefault(victim.PlayerId) + 1;
        RemainingUses--;
        SendRPC();
        // 会議の演出では、権利を奪われた人がボタンを押したように見せる
        ReportDeadBodyPatch.ShownButtonReporter = victim;
        Logger.Info($"{Player.Data.GetLogPlayerName()} が {victim.Data.GetLogPlayerName()} のボタンを押す権利を使った", "ButtonFanatic");
        UtilsGameLog.AddGameLog("ButtonFanatic", string.Format(GetString("ButtonFanatic.log"), UtilsName.GetPlayerColor(Player, true), UtilsName.GetPlayerColor(victim, true)));

        // 奪われた人には知らせない
        _ = new LateTask(() =>
            Utils.SendMessage(string.Format(GetString("ButtonFanaticUsed"), UtilsName.GetPlayerColor(victim, true)), Player.PlayerId,
                Utils.ColorString(RoleInfo.RoleColor, GetString("ButtonFanatic"))),
            5f, "ButtonFanatic Message", true);
    }

    public override bool CancelReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target, ref DontReportreson reason)
    {
        // 権利を奪われて、もう押せない人の緊急ボタンを止める(死体の通報はできる)
        if (target != null || reporter == null || !TakenButtons.ContainsKey(reporter.PlayerId)) return false;
        if (RealRemainingButtons(reporter) > 0) return false;
        Logger.Info($"{reporter.Data.GetLogPlayerName()} はボタンを押す権利を奪われているので会議を止める", "ButtonFanatic");
        reason = DontReportreson.Other;
        return true;
    }
}

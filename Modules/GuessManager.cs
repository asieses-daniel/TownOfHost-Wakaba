using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;

using TownOfHost.Attributes;
using TownOfHost.Modules;
using TownOfHost.Modules.ChatManager;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.AddOns.Common;
using TownOfHost.Roles.Crewmate;

using static TownOfHost.Translator;

namespace TownOfHost;

//参考→https://github.com/0xDrMoe/TownofHost-Enhanced/releases/tag/v1.0.1
//上手くいかない部分はこっちも参考にしました→https://github.com/AsumuAkaguma/TownOfHost_ForE/releases/tag/vBOMB!
public static class GuessManager
{

    // わかば村: 会議で自投票して能力使用モードにし、推測したい人に投票すると役職の一覧がチャットに届く。
    // 番号をチャットで送ると推測する。スキップに投票するとモードを解除する。
    public static Dictionary<byte, int> GuesserGuessed = new();
    public static Dictionary<byte, int> OneMeetingGuessed = new();
    /// <summary>能力使用モードにしている人</summary>
    static readonly HashSet<byte> GuessMode = new();
    /// <summary>番号の入力を待っている人と、推測する相手・送った一覧</summary>
    static readonly Dictionary<byte, (byte targetId, List<CustomRoles> roles)> WaitNumber = new();

    [GameModuleInitializer]
    public static void Guessreset()
    {
        GuesserGuessed.Clear();
        Reset();
    }
    /// <summary>会議ごとのリセット</summary>
    public static void Reset()
    {
        OneMeetingGuessed.Clear();
        GuessMode.Clear();
        WaitNumber.Clear();
    }

    public static bool IsGuesser(PlayerControl pc)
        => pc?.GetRoleClass() is IGuesser && Amnesia.CheckAbility(pc);

    /// <summary>この試合にゲッサー系の役職が設定されているか</summary>
    public static bool IsGuesserEnabled()
        => CustomRoles.NiceGuesser.IsEnable() || CustomRoles.EvilGuesser.IsEnable();

    /// <summary>会議中、自分の名前の下に出す説明</summary>
    public static string GetLowerText(RoleBase role, PlayerControl seer, PlayerControl seen, bool isForMeeting, bool isForHud)
    {
        seen ??= seer;
        if (!isForMeeting || seer.PlayerId != seen.PlayerId || role.Player?.PlayerId != seer.PlayerId) return "";
        if (!seer.IsAlive() || !SelfVoteManager.Canuseability() || RemainingCount(role.Player) <= 0) return "";
        var mes = $"<color={role.Player.GetRoleColorCode()}>{GetString("SelfVoteRoleInfoMeg")}</color>";
        return isForHud ? mes : $"<size=40%>{mes}</size>";
    }

    /// <summary>名前の横に出す、残りの推測回数</summary>
    public static string GetProgressText(RoleBase role, Color color)
        => Utils.ColorString(RemainingCount(role.Player) > 0 ? color : Color.gray, $"({RemainingCount(role.Player)})");

    static int RemainingCount(PlayerControl pc)
    {
        if (pc?.GetRoleClass() is not IGuesser guesser) return 0;
        GuesserGuessed.TryGetValue(pc.PlayerId, out var used);
        return Math.Max(0, guesser.GuessLimit - used);
    }

    static string Title(string key) => Utils.ColorString(UtilsRoleText.GetRoleColor(CustomRoles.Guesser), GetString(key));

    /// <summary>投票の締め切りが近く、推測できないか(メッセージも送る)</summary>
    static bool IsTooLate(PlayerControl pc)
    {
        if (GameStates.ExiledAnimate ||
            ((MeetingHud.Instance?.discussionTimer ?? 500) - Main.NormalOptions.DiscussionTime >= Main.NormalOptions.VotingTime - 3))
        {
            Utils.SendMessage(GetString("GuessErrorTuiho"), pc.PlayerId, $"<#ab80c2>{GetString("GuessErrorTuihoTitle")}</color>");
            return true;
        }
        return false;
    }

    /// <summary>推測できる回数を使い切っているか(メッセージも送る)</summary>
    static bool IsLimitReached(PlayerControl pc)
    {
        if (pc.GetRoleClass() is not IGuesser guesser) return true;
        GuesserGuessed.TryAdd(pc.PlayerId, 0);
        OneMeetingGuessed.TryAdd(pc.PlayerId, 0);
        if (GuesserGuessed[pc.PlayerId] >= guesser.GuessLimit)
        {
            Utils.SendMessage(GetString("GuessercountError"), pc.PlayerId, Utils.ColorString(Palette.AcceptedGreen, GetString("GuessercountErrorT")));
            return true;
        }
        if (OneMeetingGuessed[pc.PlayerId] >= guesser.MeetingGuessLimit)
        {
            Utils.SendMessage(GetString("GuesserMTGcountError"), pc.PlayerId, Utils.ColorString(Palette.AcceptedGreen, GetString("GuesserMTGcountErrorT")));
            return true;
        }
        return false;
    }

    static void EndMode(PlayerControl pc, bool notify)
    {
        GuessMode.Remove(pc.PlayerId);
        WaitNumber.Remove(pc.PlayerId);
        if (notify) Utils.SendMessage(GetString("GuessModeOff"), pc.PlayerId, Title("GuessModeTitle"));
    }

    /// <summary>
    /// 会議中の投票をゲッサーの操作として扱う。[ホストのみ]
    /// </summary>
    /// <returns>ゲッサーの操作に使ったならtrue(この投票は数えない)</returns>
    public static bool CheckVote(PlayerControl voter, byte votedForId)
    {
        if (!AmongUsClient.Instance.AmHost || voter == null) return false;
        if (!voter.IsAlive() || !IsGuesser(voter) || !SelfVoteManager.Canuseability()) return false;

        var id = voter.PlayerId;
        if (votedForId == id)
        {
            // 自投票でモードを切り替える
            if (GuessMode.Contains(id))
            {
                EndMode(voter, true);
                return true;
            }
            if (IsLimitReached(voter)) return true;
            GuessMode.Add(id);
            Utils.SendMessage(GetString("GuessModeOn"), id, Title("GuessModeTitle"));
            return true;
        }
        if (!GuessMode.Contains(id)) return false;

        if (votedForId == MeetingVoteManager.Skip)
        {
            EndMode(voter, true);
            return true;
        }
        if (votedForId == MeetingVoteManager.NoVote) return false;

        var target = PlayerCatch.GetPlayerById(votedForId);
        if (target == null || !target.IsAlive())
        {
            Utils.SendMessage(GetString("GuessError2"), id, Title("GuessErrortitle"));
            return true;
        }
        if (IsTooLate(voter)) return true;

        var roles = GetGuessRoleList();
        WaitNumber[id] = (target.PlayerId, roles);
        SendRoleList(voter, target, roles, false);
        return true;
    }

    /// <summary>
    /// 番号の入力待ちの人のチャットを受け取る。[ホストのみ]
    /// </summary>
    /// <returns>番号の入力として扱ったならtrue</returns>
    public static bool OnChat(PlayerControl pc, string text)
    {
        if (!AmongUsClient.Instance.AmHost || pc == null || !GameStates.IsMeeting) return false;
        if (!WaitNumber.TryGetValue(pc.PlayerId, out var wait)) return false;
        if (!pc.IsAlive())
        {
            EndMode(pc, false);
            return false;
        }

        // ほかの人に番号が見えにくいよう、チャットを流す(ホスト自身の入力は送信していないので不要)
        if (!pc.AmOwner && !Options.ExHideChatCommand.GetBool()) ChatManager.SendPreviousMessagesToAll();

        var target = PlayerCatch.GetPlayerById(wait.targetId);
        if (target == null || !target.IsAlive())
        {
            WaitNumber.Remove(pc.PlayerId);
            Utils.SendMessage(GetString("GuessError2"), pc.PlayerId, Title("GuessErrortitle"));
            return true;
        }

        // 全角の数字も半角にそろえて受け付ける
        var input = text.Trim().Normalize(NormalizationForm.FormKC);
        if (!int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out var num) || num < 1 || num > wait.roles.Count)
        {
            SendRoleList(pc, target, wait.roles, true);
            return true;
        }

        WaitNumber.Remove(pc.PlayerId);
        if (IsTooLate(pc)) return true;
        if (IsLimitReached(pc))
        {
            EndMode(pc, false);
            return true;
        }
        Guess(pc, target, wait.roles[num - 1]);
        // 1回推測したらモードは終わり。続けて推測するときはもう一度自投票する
        EndMode(pc, false);
        return true;
    }

    /// <summary>一覧に出す役職(この試合で設定されている役職と、クルーメイト・インポスター)</summary>
    static List<CustomRoles> GetGuessRoleList()
    {
        var list = CustomRolesHelper.AllStandardRoles
            .Where(role => role.IsEnable() && !role.IsSubRole() && role is not CustomRoles.GM and not CustomRoles.NotAssigned)
            .ToList();
        if (CustomRoles.Lovers.IsEnable()) list.Add(CustomRoles.Lovers);
        if (!list.Contains(CustomRoles.Crewmate)) list.Add(CustomRoles.Crewmate);
        if (!list.Contains(CustomRoles.Impostor)) list.Add(CustomRoles.Impostor);

        int TeamOrder(CustomRoles role)
        {
            if (role.IsLovers()) return 4;
            return role.GetCustomRoleTypes() switch
            {
                CustomRoleTypes.Crewmate => 0,
                CustomRoleTypes.Madmate => 1,
                CustomRoleTypes.Impostor => 2,
                _ => 3,
            };
        }
        return list.OrderBy(TeamOrder).ThenBy(role => (int)role).ToList();
    }

    static void SendRoleList(PlayerControl pc, PlayerControl target, List<CustomRoles> roles, bool isRetry)
    {
        var sb = new StringBuilder();
        if (isRetry) sb.Append(GetString("GuessNumberError")).Append("\n\n");
        sb.Append(string.Format(GetString("GuessListInfo"), UtilsName.GetPlayerColor(target, true))).Append('\n');
        for (var i = 0; i < roles.Count; i++)
        {
            sb.Append('\n').Append(i + 1).Append("：").Append(UtilsRoleText.GetRoleColorAndtext(roles[i]));
        }
        Utils.SendMessage(sb.ToString(), pc.PlayerId, Title("GuessListTitle"));
    }

    /// <summary>推測を実行する(成功なら相手、失敗なら自分が死亡)</summary>
    static void Guess(PlayerControl pc, PlayerControl target, CustomRoles role)
    {
        var targetId = target.PlayerId;
        if (Balancer.Id != 255 && !(Balancer.target1 == targetId || Balancer.target2 == targetId) && Balancer.OptionCanMeetingAbility.GetBool()) return;

        bool guesserSuicide = false;

        var targetroleclass = target.GetRoleClass();
        if (targetroleclass?.CheckGuess(pc) == null && targetroleclass != null) return;

        if (role == CustomRoles.GM || target.Is(CustomRoles.GM) || role.IsAddOn() || role.IsGhostRole())
            return;

        //↓ここから成功/失敗の処理。
        if (pc.PlayerId == target.PlayerId)
        {
            Utils.SendMessage(GetString("Guesssuicide"), pc.PlayerId, Utils.ColorString(Color.cyan, GetString("Guesssuicidetitle")));
            guesserSuicide = true;
        }
        else if (role.IsLovers(false) && target.IsLovers(false))
        {//ラバーズを選んでいて、相手がどれかのラバーズなら成功
            guesserSuicide = false;
        }
        else if (targetroleclass?.CheckGuess(pc) == false)
        {
            guesserSuicide = true;
        }

        //自殺が決まってないなら処理
        if (CheckTargetRoles(target, role) && !guesserSuicide)
        {
            guesserSuicide = true;
        }
        Logger.Info($"{pc.GetNameWithRole().RemoveHtmlTags()} が {target.GetNameWithRole().RemoveHtmlTags()} を {role} でゲス", "Guesser");

        var dp = guesserSuicide ? pc : target;
        var tempDeathReason = guesserSuicide ? CustomDeathReason.Misfire : CustomDeathReason.Guess;
        var dareda = target;
        target = dp;

        Logger.Info($"ゲッサー：{target.GetNameWithRole().RemoveHtmlTags()} ", "Guesser");

        GuesserGuessed[pc.PlayerId]++;
        OneMeetingGuessed[pc.PlayerId]++;
        UtilsNotifyRoles.NotifyMeetingRoles();

        _ = new LateTask(() =>
        {
            var playerState = PlayerState.GetByPlayerId(dp.PlayerId);
            playerState.DeathReason = tempDeathReason;
            dp.SetRealKiller(pc);
            MeetingVoteManager.ResetVoteManager(dp.PlayerId);

            //死者检查
            if (!dp.IsModClient() && !dp.AmOwner) pc.RpcMeetingKill(dp);
            CustomRoleManager.OnMurderPlayer(pc, target);

            _ = new LateTask(() =>
            {
                foreach (var pl in PlayerCatch.AllPlayerControls)
                {
                    Utils.SendMessage(UtilsName.GetPlayerColor(dp, true) + GetString("Meetingkill"), pl.PlayerId, GetString("MSKillTitle"));
                }
                ChatManager.OnDisconnectOrDeadPlayer(dp.PlayerId);
            }, 0.1f, "Guess Msg");
        }, Main.LagTime, "Guesser Kill");

        if (pc == dp)
        {
            UtilsGameLog.AddGameLog("Guess", string.Format(GetString("guessfall"), UtilsName.GetPlayerColor(pc, true) + $"(<b>{UtilsRoleText.GetTrueRoleName(pc.PlayerId, false)}</b>)", UtilsName.GetPlayerColor(dareda, true), GetString($"{role}").Color(UtilsRoleText.GetRoleColor(role))));
        }
        else
        {
            UtilsGameLog.AddGameLog("Guess", string.Format(GetString("guesssuccess"), UtilsName.GetPlayerColor(pc, true) + $"(<b>{UtilsRoleText.GetTrueRoleName(pc.PlayerId, false)}</b>)", UtilsName.GetPlayerColor(dp, true) + $"(<b>{UtilsRoleText.GetTrueRoleName(dp.PlayerId, false)}</b>)"));
        }

        _ = new LateTask(() =>
        {
            string send;
            if (pc == dp)
            {
                send = string.Format(GetString("Rgobaku"), UtilsName.GetPlayerColor(pc, true), UtilsName.GetPlayerColor(dareda, true), GetString($"{role}").Color(UtilsRoleText.GetRoleColor(role)));
            }
            else
            {
                send = string.Format(GetString("RMeetingKill"), UtilsName.GetPlayerColor(pc, true), UtilsName.GetPlayerColor(dp, true));
            }
            foreach (var spl in PlayerCatch.AllPlayerControls.Where(pc => !pc.IsAlive())) Utils.SendMessage(send, spl.PlayerId, GetString("RMSKillTitle"));
        }, 2.0f, "Reikai Guess Msg");
    }

    private static bool CheckTargetRoles(PlayerControl target, CustomRoles role)
    {
        bool result = !target.Is(role);

        switch (target.GetCustomRole())
        {
            case CustomRoles.Engineer:
                if (role == CustomRoles.Engineer) result = false;
                break;
            case CustomRoles.Scientist:
                if (role == CustomRoles.Scientist) result = false;
                break;
            case CustomRoles.Tracker:
                if (role == CustomRoles.Tracker) result = false;
                break;
            case CustomRoles.Noisemaker:
                if (role == CustomRoles.Noisemaker) result = false;
                break;
            case CustomRoles.Detective:
                if (role == CustomRoles.Detective) result = false;
                break;
            case CustomRoles.Impostor:
                if (role == CustomRoles.Impostor) result = false;
                break;
            case CustomRoles.Shapeshifter:
                if (role == CustomRoles.Shapeshifter) result = false;
                break;
            case CustomRoles.Phantom:
                if (role == CustomRoles.Phantom) result = false;
                break;
            case CustomRoles.Viper:
                if (role == CustomRoles.Viper) result = false;
                break;
            case CustomRoles.Judge:
                if (role == CustomRoles.Judge) result = false;
                break;
        }

        return result;
    }

    public static TextMeshPro NameText(this PlayerControl p) => p.cosmetics.nameText;
    public static TextMeshPro NameText(this PoolablePlayer p) => p.cosmetics.nameText;

    /* [未使用] チャットでのゲッサーはゲーム内コマンド無効化により使えないため
    private static bool MsgToPlayerAndRole(string msg, out byte id, out CustomRoles role, out string error)
    {
        id = byte.MaxValue;
        string[] args = msg.Split(' ');

        if (args[0] != "/cmd" || args.Length <= 1)
        {
            role = CustomRoles.NotAssigned;
            id = byte.MaxValue;
            error = "";
            return false;
        }
        args = args.Skip(1).ToArray();

        var result = args.Length < 2 ? "" : args[1];
        msg = args.Length < 3 ? "" : args[2];

        if (int.TryParse(result, out int num))
        {
            id = Convert.ToByte(num);
        }
        else if (result.Contains("レッド") || result.Contains("赤") || result.ToLower().Contains("red"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Red)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("ブルー") || result.Contains("青") || result.ToLower().Contains("blue"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Blue)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("ライム") || (result.Contains("黄") && result.Contains("緑")) || result.ToLower().Contains("lime"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Lime)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("グリーン") || result.Contains("緑") || result.ToLower().Contains("green"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Green)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("ピンク") || result.Contains("桃") || result.ToLower().Contains("pink"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Pink)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("オレンジ") || result.Contains("橙") || result.ToLower().Contains("orange"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Orange)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("イエロー") || result.Contains("黄") || result.ToLower().Contains("yellow"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Yellow)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("ブラック") || result.Contains("黒") || result.ToLower().Contains("black"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Black)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("ホワイト") || result.Contains("白") || result.ToLower().Contains("white"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.white)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("紫") || result.ToLower().Contains("purple") || result.Contains("パープル"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Purple)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("ブラウン") || result.Contains("茶") || result.ToLower().Contains("brown"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Brown)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("シアン") || result.Contains("水") || result.ToLower().Contains("cyan"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Cyan)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("小豆") || result.Contains("マルーン") || result.ToLower().Contains("maroon"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Maroon)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("薄桃") || result.Contains("ローズ") || result.ToLower().Contains("rose"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Rose)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("ばなーぬ") || result.ToLower().Contains("banana") || result.Contains("バナナ"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Banana)
                    id = pc.PlayerId;
            }
        }
        else if (result.Contains("灰") || result.Contains("グレ－") || result.ToLower().Contains("gray"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Gray)
                    id = pc.PlayerId;
            }
        }
        else if (result.ToLower().Contains("tan") || result.Contains("タン"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Tan)
                    id = pc.PlayerId;
            }
        }
        else if (result.ToLower().Contains("coral") || result.Contains("珊瑚") || result.Contains("コーラル"))
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc.cosmetics.ColorId == (int)ModColors.PlayerColor.Coral)
                    id = pc.PlayerId;
            }
        }
        else
        {
            id = byte.MaxValue;
            error = GetString("GuessError1");
            role = new();
            return false;
        }

        //判断选择的玩家是否合理
        PlayerControl target = PlayerCatch.GetPlayerById(id);
        if (target == null || target.Data.IsDead)
        {
            error = GetString("GuessError2");
            role = new();
            return false;
        }

        if (!UtilsRoleInfo.GetRoleByInputName(msg, out role, true))
        {
            error = GetString("GuessError1");
            return false;
        }

        error = string.Empty;
        return true;
    }
    */

    public static string ChangeNormal2Vanilla(CustomRoles role)
    {
        switch (role)
        {
            case CustomRoles.Engineer:
                role = CustomRoles.Engineer;
                break;
            case CustomRoles.Scientist:
                role = CustomRoles.Scientist;
                break;
            case CustomRoles.Tracker:
                role = CustomRoles.Tracker;
                break;
            case CustomRoles.Noisemaker:
                role = CustomRoles.Noisemaker;
                break;
            case CustomRoles.Detective:
                role = CustomRoles.Detective;
                break;
            case CustomRoles.Impostor:
                role = CustomRoles.Impostor;
                break;
            case CustomRoles.Shapeshifter:
                role = CustomRoles.Shapeshifter;
                break;
            case CustomRoles.Phantom:
                role = CustomRoles.Phantom;
                break;
            case CustomRoles.Viper:
                role = CustomRoles.Viper;
                break;
            case CustomRoles.Judge:
                role = CustomRoles.Judge;
                break;
        }

        return GetString(Enum.GetName(typeof(CustomRoles), role)).TrimStart('*').ToLower().Trim().Replace(" ", string.Empty).RemoveHtmlTags();
    }
}

/// <summary>
/// わかば村: ゲッサー系の役職(ゲッサー・イビルゲッサー)
/// </summary>
public interface IGuesser
{
    /// <summary>1試合に推測できる回数</summary>
    int GuessLimit { get; }
    /// <summary>1会議に推測できる回数</summary>
    int MeetingGuessLimit { get; }
}

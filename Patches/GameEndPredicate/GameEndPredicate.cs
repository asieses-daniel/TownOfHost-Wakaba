using HarmonyLib;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Neutral;

namespace TownOfHost;

public abstract class GameEndPredicate
{
    /// <summary>ゲームの終了条件をチェックし、CustomWinnerHolderに値を格納します。</summary>
    /// <params name="reason">バニラのゲーム終了処理に使用するGameOverReason</params>
    /// <returns>ゲーム終了の条件を満たしているかどうか</returns>
    public abstract bool CheckForEndGame(out GameOverReason reason);

    /// <summary>GameData.TotalTasksとCompletedTasksをもとにタスク勝利が可能かを判定します。</summary>
    public virtual bool CheckGameEndByTask(out GameOverReason reason)
    {
        reason = GameOverReason.ImpostorsByKill;
        if (Options.DisableTaskWin.GetBool() || TaskState.InitialTotalTasks == 0 || Fox.BlockTaskWin()) return false;

        if (GameData.Instance.TotalTasks <= GameData.Instance.CompletedTasks)
        {
            reason = GameOverReason.CrewmatesByTask;
            CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Crewmate, byte.MaxValue);
            return true;
        }
        return false;
    }
    /// <summary>ShipStatus.Systems内の要素をもとにサボタージュ勝利が可能かを判定します。</summary>
    public virtual bool CheckGameEndBySabotage(out GameOverReason reason)
    {
        reason = GameOverReason.ImpostorsByKill;
        if (ShipStatus.Instance.Systems == null) return false;
        if (GameStates.IsMeeting || GameStates.CalledMeeting) return false;

        // TryGetValueは使用不可
        var systems = ShipStatus.Instance.Systems;
        LifeSuppSystemType LifeSupp;
        if (systems.ContainsKey(SystemTypes.LifeSupp) && // サボタージュ存在確認
            (LifeSupp = systems[SystemTypes.LifeSupp].TryCast<LifeSuppSystemType>()) != null && // キャスト可能確認
            LifeSupp.Countdown < 0f) // タイムアップ確認
        {
            // 酸素サボタージュ
            if (Options.ChangeSabotageWinRole.GetBool())
            {
                var pc = PlayerCatch.GetPlayerById(Main.LastSab);
                var role = pc.GetCustomRole();

                switch (role)
                {
                    case CustomRoles.Jackal:
                    case CustomRoles.JackalHadouHo:
                        CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Jackal, byte.MaxValue);
                        CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Jackal);
                        CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Jackaldoll);
                        CustomWinnerHolder.WinnerRoles.Add(CustomRoles.JackalHadouHo);
                        CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Tama);
                        if (Options.OptionSabotageFinAllKill.GetBool())
                            PlayerCatch.AllAlivePlayerControls.Do(pc =>
                            {
                                if (pc.Is(CountTypes.Jackal) is false)
                                {
                                    pc.GetPlayerState().DeathReason = CustomDeathReason.Kill;
                                    pc.RpcMurderPlayer(pc);
                                }
                            });
                        break;
                    default:
                        CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Impostor, byte.MaxValue);
                        if (Options.OptionSabotageFinAllKill.GetBool())
                            PlayerCatch.AllAlivePlayerControls.Do(pc =>
                            {
                                if (pc.Is(CustomRoleTypes.Impostor) is false)
                                {
                                    pc.GetPlayerState().DeathReason = CustomDeathReason.Kill;
                                    pc.RpcMurderPlayer(pc);
                                }
                            });
                        break;
                }
                reason = GameOverReason.ImpostorsBySabotage;
                Main.IsActiveSabotage = false;
                LifeSupp.Countdown = 10000f;
                return true;
            }
            CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Impostor, byte.MaxValue);
            Main.IsActiveSabotage = false;
            reason = GameOverReason.ImpostorsBySabotage;
            LifeSupp.Countdown = 10000f;
            return true;
        }

        ISystemType sys = null;
        if (systems.ContainsKey(SystemTypes.Reactor)) sys = systems[SystemTypes.Reactor];
        else if (systems.ContainsKey(SystemTypes.Laboratory)) sys = systems[SystemTypes.Laboratory];
        else if (systems.ContainsKey(SystemTypes.HeliSabotage)) sys = systems[SystemTypes.HeliSabotage];
        ICriticalSabotage critical;
        if (sys != null && // サボタージュ存在確認
            (critical = sys.TryCast<ICriticalSabotage>()) != null && // キャスト可能確認
            critical.Countdown < 0f) // タイムアップ確認
        {
            // リアクターサボタージュ
            if (Options.ChangeSabotageWinRole.GetBool())
            {
                var pc = PlayerCatch.GetPlayerById(Main.LastSab);
                var role = pc.GetCustomRole();

                switch (role)
                {
                    case CustomRoles.Jackal:
                    case CustomRoles.JackalHadouHo:
                        CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Jackal, byte.MaxValue);
                        CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Jackal);
                        CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Jackaldoll);
                        CustomWinnerHolder.WinnerRoles.Add(CustomRoles.JackalHadouHo);
                        CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Tama);
                        if (Options.OptionSabotageFinAllKill.GetBool())
                            PlayerCatch.AllAlivePlayerControls.Do(pc =>
                            {
                                if (pc.Is(CountTypes.Jackal) is false)
                                {
                                    pc.GetPlayerState().DeathReason = CustomDeathReason.Kill;
                                    pc.RpcMurderPlayer(pc);
                                }
                            });
                        break;
                    default:
                        CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Impostor, byte.MaxValue);
                        if (Options.OptionSabotageFinAllKill.GetBool())
                            PlayerCatch.AllAlivePlayerControls.Do(pc =>
                            {
                                if (pc.Is(CustomRoleTypes.Impostor) is false)
                                {
                                    pc.GetPlayerState().DeathReason = CustomDeathReason.Kill;
                                    pc.RpcMurderPlayer(pc);
                                }
                            });
                        break;
                }
                Main.IsActiveSabotage = false;
                reason = GameOverReason.ImpostorsBySabotage;
                critical.ClearSabotage();
                return true;
            }
            CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Impostor, byte.MaxValue);
            Main.IsActiveSabotage = false;
            reason = GameOverReason.ImpostorsBySabotage;
            critical.ClearSabotage();
            return true;
        }

        return false;
    }
}
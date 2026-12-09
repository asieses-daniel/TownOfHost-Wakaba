using TownOfHost.Roles;
using TownOfHost.Roles.Core;
// ===== ゲーム終了条件 =====
// 通常ゲーム用
namespace TownOfHost
{
    class NormalGameEndPredicate : GameEndPredicate
    {
        public override bool CheckForEndGame(out GameOverReason reason)
        {
            reason = GameOverReason.ImpostorsByKill;
            if (CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return false;
            if (CheckGameEndByLivingPlayers(out reason)) return true;
            if (CheckGameEndByTask(out reason)) return true;
            if (CheckGameEndBySabotage(out reason)) return true;

            return false;
        }

        public bool CheckGameEndByLivingPlayers(out GameOverReason reason)
        {
            reason = GameOverReason.ImpostorsByKill;

            int Imp = 0;
            int Jackal = 0;
            int Crew = 0;
            int Remotekiller = 0;
            int FoxAndCrew = 0;
            int MadBetrayer = 0;

            foreach (var pc in PlayerCatch.AllAlivePlayerControls)
            {
                switch (pc.GetCountTypes())
                {
                    case CountTypes.Fox:
                    case CountTypes.Crew: Crew++; FoxAndCrew++; break;
                    case CountTypes.Impostor: Imp++; break;
                    case CountTypes.Jackal: Jackal++; break;
                }
            }
            // ジャッカルが全滅しても、昇格待ちのサイドキックが生きていればジャッカル陣営として数える
            if (Jackal == 0 && CustomRoles.Jackal.IsPresent())
                foreach (var player in PlayerCatch.AllAlivePlayerControls)
                {
                    if (player.Is(CustomRoles.Jackaldoll) && Roles.Neutral.JackalDoll.BossAndSidekicks.ContainsKey(player.PlayerId))
                    {
                        Jackal++;
                        Crew--;
                        FoxAndCrew--;
                        break;
                    }
                }

            if (Imp == 0 && FoxAndCrew == 0 && Jackal == 0 && Remotekiller == 0 && MadBetrayer == 0) //全滅
            {
                reason = GameOverReason.ImpostorsByKill;
                CustomWinnerHolder.ResetAndSetWinner(CustomWinner.None);
            }
            else if (Lovers.CheckPlayercountWin())
            {
                reason = GameOverReason.ImpostorsByKill;
            }
            else if (Jackal == 0 && Remotekiller == 0 && MadBetrayer == 0 && FoxAndCrew <= Imp) //インポスター勝利
            {
                reason = GameOverReason.ImpostorsByKill;
                CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Impostor, byte.MaxValue);
            }
            else if (Imp == 0 && Remotekiller == 0 && MadBetrayer == 0 && FoxAndCrew <= Jackal) //ジャッカル勝利
            {
                reason = GameOverReason.ImpostorsByKill;
                CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Jackal, byte.MaxValue);
                CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Jackal);
                CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Jackaldoll);
                CustomWinnerHolder.WinnerRoles.Add(CustomRoles.JackalHadouHo);
                CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Tama);
            }
            else if (Jackal == 0 && Remotekiller == 0 && MadBetrayer == 0 && Imp == 0) //クルー勝利
            {
                reason = GameOverReason.CrewmatesByVote;
                CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Crewmate, byte.MaxValue);
            }
            else return false; //勝利条件未達成

            return true;
        }
    }
}
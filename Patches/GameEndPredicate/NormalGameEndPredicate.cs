using System.Linq;

using TownOfHost.Roles;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Impostor;
using TownOfHost.Roles.Neutral;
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
            // [未使用] 削除済みの役職（グリムリーパー）専用のため
            // int GrimReaper = 0;
            int MilkyWay = 0;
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
                    // [未使用] 該当するカウントタイプの役職が存在しないため
                    // case CountTypes.Remotekiller: Remotekiller++; break;
                    // case CountTypes.GrimReaper: GrimReaper++; break;
                    // case CountTypes.MilkyWay: MilkyWay++; break;
                }
            }

            if (Imp == 0 && FoxAndCrew == 0 && Jackal == 0 && Remotekiller == 0 && MilkyWay == 0 && MadBetrayer == 0) //全滅
            {
                reason = GameOverReason.ImpostorsByKill;
                CustomWinnerHolder.ResetAndSetWinner(CustomWinner.None);
            }
            else if (Lovers.CheckPlayercountWin())
            {
                reason = GameOverReason.ImpostorsByKill;
            }
            // [未使用] 削除済みの役職（グリムリーパー）専用のため
            // else if (Imp == 1 && Crew == 0 && GrimReaper == 1)//死神勝利(1)
            // {
            //     reason = GameOverReason.ImpostorsByKill;
            //     CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.GrimReaper, byte.MaxValue);
            //     CustomWinnerHolder.WinnerRoles.Add(CustomRoles.GrimReaper);
            //     CustomWinnerHolder.NeutralWinnerIds.Add(PlayerCatch.AllPlayerControls
            //         .FirstOrDefault(pc => pc.GetCustomRole() is CustomRoles.GrimReaper)?.PlayerId ?? byte.MaxValue);
            // }
            else if (Jackal == 0 && Remotekiller == 0 && MilkyWay == 0 && MadBetrayer == 0 && FoxAndCrew <= Imp) //インポスター勝利
            {
                reason = GameOverReason.ImpostorsByKill;
                CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Impostor, byte.MaxValue);
            }
            else if (Imp == 0 && Remotekiller == 0 && MilkyWay == 0 && MadBetrayer == 0 && FoxAndCrew <= Jackal) //ジャッカル勝利
            {
                reason = GameOverReason.ImpostorsByKill;
                CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Jackal, byte.MaxValue);
                CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Jackal);
                // [未使用] 削除済みの役職（ジャッカル派生）のため
                // CustomWinnerHolder.WinnerRoles.Add(CustomRoles.JackalMafia);
                // CustomWinnerHolder.WinnerRoles.Add(CustomRoles.JackalAlien);
                // CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Jackaldoll);
                // CustomWinnerHolder.WinnerRoles.Add(CustomRoles.JackalWolf);
            }
            // [未使用] 削除済みの役職（リモートキラー・グリムリーパー・ベガ/アルタイル・マッドベトレイヤー）専用のため
            // else if (Imp == 0 && Jackal == 0 && MilkyWay == 0 && MadBetrayer == 0 && FoxAndCrew <= Remotekiller)
            // {
            //     reason = GameOverReason.ImpostorsByKill;
            //     CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Remotekiller, byte.MaxValue);
            //     CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Remotekiller);
            //     CustomWinnerHolder.NeutralWinnerIds.Add(PlayerCatch.AllPlayerControls
            //         .FirstOrDefault(pc => pc.GetCustomRole() is CustomRoles.Remotekiller)?.PlayerId ?? byte.MaxValue);
            // }
            // else if (Jackal == 0 && Imp == 0 && GrimReaper == 1 && Remotekiller == 0 && MilkyWay == 0 && MadBetrayer == 0)//死神勝利(2)
            // {
            //     reason = GameOverReason.ImpostorsByKill;
            //     CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.GrimReaper, byte.MaxValue);
            //     CustomWinnerHolder.WinnerRoles.Add(CustomRoles.GrimReaper);
            //     CustomWinnerHolder.NeutralWinnerIds.Add(PlayerCatch.AllPlayerControls
            //         .FirstOrDefault(pc => pc.GetCustomRole() is CustomRoles.GrimReaper)?.PlayerId ?? byte.MaxValue);
            // }
            // else if (Imp == 0 && Jackal == 0 && Remotekiller == 0 && MadBetrayer == 0 && FoxAndCrew <= MilkyWay)
            // {
            //     reason = GameOverReason.ImpostorsByKill;
            //     CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.MilkyWay, byte.MaxValue);
            //     CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Vega);
            //     CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Altair);
            // }
            // else if (Imp == 0 && Jackal == 0 && Remotekiller == 0 && MilkyWay == 0 && FoxAndCrew <= MadBetrayer)
            // {
            //     reason = GameOverReason.ImpostorsByKill;
            //     CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.MadBetrayer, byte.MaxValue);
            //     CustomWinnerHolder.WinnerRoles.Add(CustomRoles.MadBetrayer);
            // }
            else if (Jackal == 0 && Remotekiller == 0 && MadBetrayer == 0 && MilkyWay == 0 && Imp == 0) //クルー勝利
            {
                reason = GameOverReason.CrewmatesByVote;
                CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Crewmate, byte.MaxValue);
            }
            else return false; //勝利条件未達成

            return true;
        }
    }
}
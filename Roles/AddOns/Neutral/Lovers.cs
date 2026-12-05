using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Hazel;
using TownOfHost.Attributes;
using TownOfHost.Roles;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Neutral;
using static TownOfHost.Options;

namespace TownOfHost;

class Lovers
{
    public static List<byte> HaveLoverDontTaskPlayers = new();
    public static List<PlayerControl> MaMadonnaLoversPlayers = new();
    public static bool isMadonnaLoversDead = false;
    public static (byte OneLove, byte BelovedId, bool doublelove) OneLovePlayer = new();
    public static bool isOneLoveDead;
    public static OptionItem OneLoveSolowin3players;
    public static OptionItem OneLoveRoleAddwin;
    public static OptionItem OneLoveLoversrect;
    public static OptionItem LoverSetRole;
    public static AssignOptionItem LoversRole1;
    public static OptionItem AssingImpostor;
    public static OptionItem AssingMadmate;
    public static OptionItem AssingCrewmate;
    public static OptionItem AssingNeutral;
    static CustomRoles[] remove =
    {
        CustomRoles.Limiter,
        CustomRoles.Madonna,
        CustomRoles.King,
        CustomRoles.GM,
        CustomRoles.Vega,
        CustomRoles.Altair,
        CustomRoles.PureLover
    };
    public static void SetLoversOptions()
    {
        new ColorLovers(CustomRoles.Lovers, 20100);
    }
    [Attributes.GameModuleInitializer]
    public static void Reset()
    {
        Main.meetingdeadlist = new();
        ColorLovers.Alldatas.Values.Do(data => data.Reset());
        HaveLoverDontTaskPlayers.Clear();
        MaMadonnaLoversPlayers.Clear();
        OneLovePlayer = (byte.MaxValue, byte.MaxValue, false);
        isOneLoveDead = false;
        isMadonnaLoversDead = false;
    }
    public static void RPCSetLovers(MessageReader reader)
    {
        CustomRoles role = (CustomRoles)reader.ReadInt32();

        if (ColorLovers.Alldatas.TryGetValue(role, out var data))
        {
            var count = reader.ReadInt32();
            data.LoverPlayer.Clear();
            for (int i = 0; i < count; i++)
            {
                var targetid = reader.ReadByte();
                data.LoverPlayer.Add(targetid.GetPlayerControl());
                HaveLoverDontTaskPlayers.Add(targetid);
            }
        }
    }
    public static void AssignLoversRoles(int RawCount = -1)
    {
        //全部初期化
        OneLovePlayer = (byte.MaxValue, byte.MaxValue, false);

        var allPlayers = new List<PlayerControl>();
        var rand = IRandom.Instance;

        foreach (var player in PlayerCatch.AllPlayerControls)
        {
            if (player.Is(CustomRoles.GM)) continue;
            if (player.Is(CustomRoles.Madonna)) continue;
            if (player.Is(CustomRoles.Limiter)) continue;
            if (player.Is(CustomRoles.King)) continue;
            if (player.Is(CustomRoles.Vega)) continue;
            if (player.Is(CustomRoles.Altair)) continue;
            if (player.Is(CustomRoles.PureLover)) continue;
            allPlayers.Add(player);
        }

        ColorLovers.Alldatas.Do(data => data.Value.AssingSetRole());
        ColorLovers.Alldatas.Do(data => data.Value.AssingOther());
        ColorLovers.Alldatas.Do(data => data.Value.AssingCheck());

        allPlayers = allPlayers.Where(x => !x.IsLovers()).ToList();
        isOneLoveDead = true;
    }
    public static void OneLoveSuicide(byte deathId = 0x7f, bool isExiled = false)
    {
        if (isOneLoveDead == false)
        {
            var (Love, target, d) = OneLovePlayer;
            if (Love == byte.MaxValue || target == byte.MaxValue) return;

            if (d)//両片思い
            {
                foreach (var loversPlayer in PlayerCatch.AllPlayerControls.Where(pc => pc.Is(CustomRoles.OneLove)))
                {
                    if (!loversPlayer.Data.IsDead && loversPlayer.PlayerId != deathId) continue;
                    //isExiled |= AntiBlackout.voteresult?.Exiled ?? byte.MaxValue == loversPlayer.PlayerId || Main.AfterMeetingDeathPlayers.ContainsKey(loversPlayer.PlayerId) || Main.meetingdeadlist.Contains(loversPlayer.PlayerId) || GameStates.IsMeeting;
                    isExiled |= ExtendedPlayerControl.GetDeadBodys().Contains(loversPlayer.Data) is false;//死体が存在していない

                    isOneLoveDead = true;
                    foreach (var partnerPlayer in PlayerCatch.AllPlayerControls.Where(pc => pc.Is(CustomRoles.OneLove)))
                    {
                        if (loversPlayer.PlayerId == partnerPlayer.PlayerId) continue;
                        if (partnerPlayer.PlayerId != deathId && !partnerPlayer.Data.IsDead)
                        {
                            PlayerState.GetByPlayerId(partnerPlayer.PlayerId).DeathReason = CustomDeathReason.FollowingSuicide;
                            if (isExiled)
                            {
                                MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.FollowingSuicide, partnerPlayer.PlayerId);
                                ReportDeadBodyPatch.IgnoreBodyids[loversPlayer.PlayerId] = false;
                            }
                            else
                                partnerPlayer.RpcMurderPlayer(partnerPlayer, true);
                        }
                    }
                }
            }
            else//片思い
            {
                var pc = PlayerCatch.GetPlayerById(target);
                var my = PlayerCatch.GetPlayerById(Love);
                if (!pc.Data.IsDead && pc.PlayerId != deathId) return;

                isOneLoveDead = true;
                if (my.PlayerId != deathId && !my.Data.IsDead)
                {
                    PlayerState.GetByPlayerId(my.PlayerId).DeathReason = CustomDeathReason.FollowingSuicide;
                    //isExiled |= AntiBlackout.voteresult?.Exiled ?? byte.MaxValue == pc.PlayerId || Main.AfterMeetingDeathPlayers.ContainsKey(pc.PlayerId) || Main.meetingdeadlist.Contains(pc.PlayerId) || GameStates.IsMeeting;
                    isExiled |= ExtendedPlayerControl.GetDeadBodys().Contains(pc.Data) is false;
                    if (isExiled)
                    {
                        MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.FollowingSuicide, my.PlayerId);
                        ReportDeadBodyPatch.IgnoreBodyids[my.PlayerId] = false;
                    }
                    else
                        my.RpcMurderPlayer(my, true);
                }
            }
        }
    }
    public static void MadonnLoversSuicide(byte deathId = 0x7f, bool isExiled = false)
    {
        if (CustomRoles.Madonna.IsPresent() && isMadonnaLoversDead == false)
        {
            foreach (var MadonnaLoversPlayer in MaMadonnaLoversPlayers)
            {
                if (!MadonnaLoversPlayer.Data.IsDead && MadonnaLoversPlayer.PlayerId != deathId) continue;
                //isExiled |= AntiBlackout.voteresult?.Exiled ?? byte.MaxValue == MadonnaLoversPlayer.PlayerId || Main.AfterMeetingDeathPlayers.ContainsKey(MadonnaLoversPlayer.PlayerId) || Main.meetingdeadlist.Contains(MadonnaLoversPlayer.PlayerId) || GameStates.IsMeeting;
                isExiled |= ExtendedPlayerControl.GetDeadBodys().Contains(MadonnaLoversPlayer.Data) is false;//死体が存在していない

                isMadonnaLoversDead = true;
                foreach (var partnerPlayer in MaMadonnaLoversPlayers)
                {
                    if (MadonnaLoversPlayer.PlayerId == partnerPlayer.PlayerId) continue;
                    if (partnerPlayer.PlayerId != deathId && !partnerPlayer.Data.IsDead)
                    {
                        PlayerState.GetByPlayerId(partnerPlayer.PlayerId).DeathReason = CustomDeathReason.FollowingSuicide;
                        if (isExiled)
                        {
                            MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.FollowingSuicide, partnerPlayer.PlayerId);
                            ReportDeadBodyPatch.IgnoreBodyids[MadonnaLoversPlayer.PlayerId] = false;
                        }
                        else
                            partnerPlayer.RpcMurderPlayer(partnerPlayer, true);
                    }
                }
            }
        }
    }
    public static void LoverDisconnected(PlayerControl player)
    {
        var one = PlayerCatch.AllPlayerControls.Where(x => x.Is(CustomRoles.OneLove));
        if (CustomRoles.OneLove.IsPresent() && one.Any())
        {
            if (player.PlayerId == OneLovePlayer.OneLove || player.PlayerId == OneLovePlayer.BelovedId)
            {
                foreach (var pc in one)
                {
                    isOneLoveDead = true;
                    OneLovePlayer = (byte.MaxValue, byte.MaxValue, false);
                    PlayerState.GetByPlayerId(pc.PlayerId).RemoveSubRole(CustomRoles.OneLove);
                }
            }
        }

        if (player.Is(CustomRoles.MadonnaLovers) && !player.Data.IsDead)
        {
            isMadonnaLoversDead = true;
            foreach (var lv in MaMadonnaLoversPlayers)
            {
                lv.GetPlayerState().RemoveSubRole(CustomRoles.MadonnaLovers);
            }
            MaMadonnaLoversPlayers.Clear();
        }

        foreach (var data in ColorLovers.Alldatas.Values)
        {
            data.Disconnected(player);
        }
    }
    public static void LoversSoloWin(ref GameOverReason reason)
    {
        foreach (var data in ColorLovers.Alldatas.Values)
        {
            data.SoloWin(ref reason);
        }

        if (CustomWinnerHolder.WinnerTeam is not CustomWinner.MadonnaLovers && MaMadonnaLoversPlayers.Count > 0 && (MaMadonnaLoversPlayers.ToArray().All(p => p.IsAlive()) || MaMadonnaLoversPlayers.Any(pc => CustomWinnerHolder.NeutralWinnerIds.Contains(pc.PlayerId))))
        {
            if (CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.MadonnaLovers, byte.MaxValue))
            {
                PlayerCatch.AllPlayerControls
                .Where(p => p.Is(CustomRoles.MadonnaLovers) && p.IsAlive())
                .Do(p =>
                {
                    CustomWinnerHolder.WinnerIds.Add(p.PlayerId);
                    CustomWinnerHolder.CantWinPlayerIds.Remove(p.PlayerId);
                });
                reason = GameOverReason.ImpostorsByKill;
            }
        }
    }
    public static void LoversAddWin()
    {
        ColorLovers.Alldatas.Do(data => data.Value.AddWin());
        if (false && CustomWinnerHolder.WinnerTeam != CustomWinner.MadonnaLovers
        && MaMadonnaLoversPlayers.Count > 0 && MaMadonnaLoversPlayers.Count > 0 && (MaMadonnaLoversPlayers.ToArray().All(p => p.IsAlive()) || MaMadonnaLoversPlayers.Any(pc => CustomWinnerHolder.NeutralWinnerIds.Contains(pc.PlayerId))))
        {
            CustomWinnerHolder.AdditionalWinnerRoles.Add(CustomRoles.MadonnaLovers);
            PlayerCatch.AllPlayerControls
                .Where(p => p.Is(CustomRoles.MadonnaLovers))
                .Do(p =>
                {
                    CustomWinnerHolder.WinnerIds.Add(p.PlayerId);
                    CustomWinnerHolder.CantWinPlayerIds.Remove(p.PlayerId);
                });
        }
    }
    //これに関してはゲーム終了勝利開始だから複数同時発生する訳がない...ハズ。
    public static bool CheckPlayercountWin()
    {
        foreach (var data in ColorLovers.Alldatas.Values)
        {
            if (data.CheckCountWin()) return true;
        }
        if (PlayerCatch.AllAlivePlayerControls.All(p => p.Is(CustomRoles.MadonnaLovers)) ||
        false)
        {
            CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.MadonnaLovers, byte.MaxValue);
            PlayerCatch.AllPlayerControls
            .Where(p => p.Is(CustomRoles.MadonnaLovers) && p.IsAlive())
            .Do(p =>
            {
                CustomWinnerHolder.WinnerIds.Add(p.PlayerId);
                CustomWinnerHolder.CantWinPlayerIds.Remove(p.PlayerId);
            });
            return true;
        }
        return false;
    }
}

using System.Collections.Generic;
using HarmonyLib;
using Hazel;
using TownOfHost.Roles.Core;

namespace TownOfHost;

class Lovers
{
    public static List<byte> HaveLoverDontTaskPlayers = new();
    public static (byte OneLove, byte BelovedId, bool doublelove) OneLovePlayer = new();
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
        OneLovePlayer = (byte.MaxValue, byte.MaxValue, false);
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

        var rand = IRandom.Instance;

        ColorLovers.Alldatas.Do(data => data.Value.AssingSetRole());
        ColorLovers.Alldatas.Do(data => data.Value.AssingOther());
        ColorLovers.Alldatas.Do(data => data.Value.AssingCheck());
    }

    //         if (d)//両片思い
    //                 isExiled |= ExtendedPlayerControl.GetDeadBodys().Contains(loversPlayer.Data) is false;//死体が存在していない

    //                         else
    //         else//片思い

    //                 else

    //                     else
    public static void LoverDisconnected(PlayerControl player)
    {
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
    }
    public static void LoversAddWin()
    {
        ColorLovers.Alldatas.Do(data => data.Value.AddWin());
    }
    //これに関してはゲーム終了勝利開始だから複数同時発生する訳がない...ハズ。
    public static bool CheckPlayercountWin()
    {
        foreach (var data in ColorLovers.Alldatas.Values)
        {
            if (data.CheckCountWin()) return true;
        }
        return false;
    }
}

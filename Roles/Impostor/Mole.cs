using UnityEngine;
using AmongUs.GameOptions;
using Hazel;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor
{
    public sealed class Mole : RoleBase, IImpostor
    {
        public static readonly SimpleRoleInfo RoleInfo =
            SimpleRoleInfo.Create(
                typeof(Mole),
                player => new Mole(player),
                CustomRoles.Mole,
                () => RoleTypes.Impostor,
                CustomRoleTypes.Impostor,
                5800,
                null,
                "ml",
                OptionSort: (6, 1)
            );
        public Mole(PlayerControl player)
        : base(
            RoleInfo,
            player
        )
        {
            ventcount = 0;
        }
        int ventcount;
        public override bool CanVentMoving(PlayerPhysics physics, int ventId) => false;
        public override bool OnEnterVent(PlayerPhysics physics, int ventId)
        {
            ventcount++;
            _ = new LateTask(() =>
            {
                if (ventcount > 1)
                {
                    ventcount--;
                    return;//2つ以上溜まっている場合は処理無し。
                }
                ventcount--;
                // もうベントから出ている・会議が呼ばれたなら移さない(出た人をまたベントに入れてしまう・Modなしの人の画面が暗転する)。
                // 中にいるかは「ベントに入った記録」で見る。ホストの画面の inVent は、キルの直後に入るとホスト以外の人では「中にいない」のままになるので使わない
                if (!Player.IsAlive() || !CoEnterVentPatch.VentPlayers.ContainsKey(Player.PlayerId)
                    || GameStates.CalledMeeting || GameStates.IsMeeting) return;
                //簡単の方がええやろ(拗)
                int chance = IRandom.Instance.Next(0, ShipStatus.Instance.AllVents.Count);
                var to = ShipStatus.Instance.AllVents[chance];
                // 位置は確実に届く送り方で送る(後の EnterVent より先に届くように)。
                // 立つ位置はゲームがベントに入るときに歩いていく位置と同じにする(ずれていると Mod なしの人の画面で歩き出して、画面が勝手に動く)
                Player.RpcSnapToForced((Vector2)to.transform.position + (Vector2)to.Offset - Player.Collider.offset, SendOption.Reliable);
                // Mod なしの本人の画面でも「今いるベント」を移動先にして、外に出されないようにする(先に位置を移してから送る)
                if (AmongUsClient.Instance.AmHost && !Player.AmOwner && !Player.IsModClient())
                {
                    var sender = CustomRpcSender.Create("Mole Move", SendOption.Reliable);
                    sender.AutoStartRpc(Player.MyPhysics.NetId, RpcCalls.EnterVent, Player.GetClientId())
                        .Write(w => w.WritePacked(to.Id)).EndRpc();
                    sender.EndMessage();
                    sender.SendMessage();
                }
                if (Patches.ISystemType.VentilationSystemUpdateSystemPatch.NowVentId.ContainsKey(Player.PlayerId))
                {
                    Patches.ISystemType.VentilationSystemUpdateSystemPatch.NowVentId[Player.PlayerId] = (byte)ShipStatus.Instance.AllVents[chance].Id;
                }
                // ホスト本人と MOD を入れた本人の画面でも「今いるベント」を移動先にする
                if (AmongUsClient.Instance.AmHost && Player.AmOwner) Modules.VentMoveHelper.SetLocalCurrentVent(Player, to.Id, showArrows: false);
                else if (AmongUsClient.Instance.AmHost && Player.IsModClient())
                {
                    using var moved = CreateSender();
                    moved.Writer.Write(to.Id);
                }
            }, 0.7f, $"TP-{ventcount}", null);
            return true;
        }
        public override void ReceiveRPC(MessageReader reader)
        {
            Modules.VentMoveHelper.SetLocalCurrentVent(Player, reader.ReadInt32(), showArrows: false);
        }
        public bool OverrideImpVentButton(out string text)
        {
            text = "Mole_Vent";
            return true;
        }
    }
}

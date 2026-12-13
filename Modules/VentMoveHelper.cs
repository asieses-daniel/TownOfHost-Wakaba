using System.Linq;

namespace TownOfHost.Modules;

/// <summary>
/// わかば村: ベントの中にいるまま別のベントへ移されたとき(モグラ・ベントウォーカー)、
/// 自分の画面の「今いるベント」を移動先に変える。変えないと、離れたベントにいるとみなされて外に出されてしまう。<br/>
/// ホスト本人はその場で、MOD を入れた本人は役職の RPC を受け取ったときに呼ぶ(Mod なしの人には EnterVent を送っている)
/// </summary>
public static class VentMoveHelper
{
    /// <param name="showArrows">移動先のベントの矢印を出すか。矢印での移動ができない役職(ベントウォーカー)は false にする</param>
    public static void SetLocalCurrentVent(PlayerControl player, int ventId, bool showArrows = true)
    {
        if (player == null || !player.AmOwner || !player.inVent || ShipStatus.Instance == null) return;
        var vent = ShipStatus.Instance.AllVents.FirstOrDefault(v => v != null && v.Id == ventId);
        if (vent == null) return;
        var current = Vent.currentVent;
        if (current != null && current != vent) current.SetButtons(false);
        Vent.currentVent = vent;
        if (showArrows) vent.SetButtons(true);
    }
}

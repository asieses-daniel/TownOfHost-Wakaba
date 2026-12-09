using UnityEngine;

namespace TownOfHost.Modules;

/// <summary>
/// わかば村: プレイヤーが左右どちらを向いているかを、ホストが位置の動きから記録する。<br/>
/// Among Us は向き(FlipX)を通信で送らず、各画面が届いた位置の動きから推測している。
/// そのため、止まった瞬間の位置の補正などで、ホストの画面だけ向きが逆になることがある。
/// ここでは、一定の距離その向きへ動いたときだけ向きを変えることで、細かい揺れを無視する。
/// </summary>
public sealed class FacingTracker
{
    /// <summary>この距離以上その向きへ動いたら、向きを変える</summary>
    const float TurnDistance = 0.1f;
    /// <summary>1 回の更新でこれより大きく動いたら瞬間移動(ベント・スナップ等)とみなし、向きは変えない</summary>
    const float TeleportDistance = 1.0f;

    readonly PlayerControl player;
    bool hasLast;
    Vector2 lastPos;
    /// <summary>今の向きの側で一番進んだ x 座標</summary>
    float edgeX;

    public bool FacingLeft { get; private set; }

    public FacingTracker(PlayerControl player)
    {
        this.player = player;
        FacingLeft = player.cosmetics.FlipX;
    }

    /// <summary>会議の後など、位置が大きく変わるときに呼ぶ</summary>
    public void Reset() => hasLast = false;

    /// <summary>ホストで毎フレーム呼ぶ</summary>
    public void Update()
    {
        // ホスト本人は、自分の画面の向きが正確
        if (player.AmOwner)
        {
            FacingLeft = player.cosmetics.FlipX;
            return;
        }
        var pos = player.GetTruePosition();
        if (!hasLast || Vector2.Distance(pos, lastPos) > TeleportDistance)
        {
            hasLast = true;
            lastPos = pos;
            edgeX = pos.x;
            return;
        }
        lastPos = pos;

        if (FacingLeft)
        {
            if (pos.x < edgeX) edgeX = pos.x;
            else if (pos.x - edgeX >= TurnDistance) { FacingLeft = false; edgeX = pos.x; }
        }
        else
        {
            if (pos.x > edgeX) edgeX = pos.x;
            else if (edgeX - pos.x >= TurnDistance) { FacingLeft = true; edgeX = pos.x; }
        }
    }
}

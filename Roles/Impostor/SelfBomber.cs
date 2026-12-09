using System.Linq;
using AmongUs.GameOptions;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

/// <summary>
/// 自爆魔<br/>
/// EndlessHostRoles (https://github.com/Gurge44/EndlessHostRoles, GPL-3.0) の Bomber を移植した。<br/>
/// TOHW にはすでに別の「爆弾魔(Bomber)」があるので、中の名前は SelfBomber にしている。<br/>
/// 移植時に、ペットでの発動・ニューカー(強化版)・EHR 独自の仕組み(実績・効果音)は外している。<br/>
/// ファントムボタンを押すとその場で爆発し、範囲内のプレイヤーをまとめてキルする。
/// </summary>
public sealed class SelfBomber : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(SelfBomber),
            player => new SelfBomber(player),
            CustomRoles.SelfBomber,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            40500,
            SetUpOptionItem,
            "sb",
            OptionSort: (3, 13),
            from: From.EndlessHostRoles
        );

    public SelfBomber(PlayerControl player)
        : base(RoleInfo, player)
    {
        Radius = OptionRadius.GetFloat();
        CanKill = OptionCanKill.GetBool();
        KillCooldown = OptionKillCooldown.GetFloat();
        BombCooldown = OptionBombCooldown.GetFloat();
        CooldownsResetEachOther = OptionCooldownsResetEachOther.GetBool();
        ImpostorsSurvive = OptionImpostorsSurvive.GetBool();
        DiesInExplosion = OptionDiesInExplosion.GetBool();
    }

    static OptionItem OptionRadius;
    static OptionItem OptionCanKill;
    static OptionItem OptionKillCooldown;
    static OptionItem OptionBombCooldown;
    static OptionItem OptionCooldownsResetEachOther;
    static OptionItem OptionImpostorsSurvive;
    static OptionItem OptionDiesInExplosion;
    static float Radius;
    static bool CanKill;
    static float KillCooldown;
    static float BombCooldown;
    static bool CooldownsResetEachOther;
    static bool ImpostorsSurvive;
    static bool DiesInExplosion;

    enum OptionName
    {
        SelfBomberRadius,
        SelfBomberCanKill,
        SelfBomberBombCooldown,
        SelfBomberCooldownsResetEachOther,
        SelfBomberImpostorsSurvive,
        SelfBomberDiesInExplosion,
    }

    static void SetUpOptionItem()
    {
        OptionRadius = FloatOptionItem.Create(RoleInfo, 10, OptionName.SelfBomberRadius, new(0.5f, 5f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Multiplier);
        OptionCanKill = BooleanOptionItem.Create(RoleInfo, 11, OptionName.SelfBomberCanKill, true, false);
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 12, GeneralOption.KillCooldown, OptionBaseCoolTime, 40f, false, OptionCanKill)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCooldownsResetEachOther = BooleanOptionItem.Create(RoleInfo, 13, OptionName.SelfBomberCooldownsResetEachOther, false, false, OptionCanKill);
        OptionBombCooldown = FloatOptionItem.Create(RoleInfo, 14, OptionName.SelfBomberBombCooldown, new(5f, 180f, 0.5f), 40f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionImpostorsSurvive = BooleanOptionItem.Create(RoleInfo, 15, OptionName.SelfBomberImpostorsSurvive, true, false);
        // EHR の初期値は「死なない」だが、自爆魔なので初期値は「死ぬ」にしている
        OptionDiesInExplosion = BooleanOptionItem.Create(RoleInfo, 16, OptionName.SelfBomberDiesInExplosion, true, false);
    }

    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = BombCooldown;
    public float CalculateKillCooldown() => KillCooldown;
    bool IKiller.CanUseKillButton() => CanKill && Player.IsAlive();

    bool IUsePhantomButton.IsPhantomRole => true;
    /// <summary>通常キルで爆弾のクールダウンもリセットするか(「お互いにリセット」の設定)</summary>
    bool IUsePhantomButton.IsresetAfterKill => CanKill && CooldownsResetEachOther;

    public override string GetAbilityButtonText() => GetString("SelfBomberAbility");

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        // 爆発しても、通常キルのクールダウンは「お互いにリセット」の設定のときだけリセットする
        AdjustKillCooldown = false;
        ResetCooldown = true;
        if (!Player.IsAlive()) return;
        Explode();
    }

    void Explode()
    {
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} explode", "SelfBomber");
        // 爆発したことが全員に分かるように、全員の画面を光らせる
        Utils.AllPlayerKillFlash();

        var myPos = Player.GetTruePosition();
        // ループ中のキルで生存者一覧が変わるので、先に配列へ写してから回す
        foreach (var target in PlayerCatch.AllAlivePlayerControls.ToArray())
        {
            if (target == null || target.PlayerId == Player.PlayerId || !target.IsAlive()) continue;
            if (target.inVent) continue;
            if (ImpostorsSurvive && target.GetCustomRole().IsImpostor()) continue;
            if (UnityEngine.Vector2.Distance(myPos, target.GetTruePosition()) > Radius) continue;
            // 見た目は相手がその場で倒れる形にする(自爆魔がキルした形にすると、相手の位置へ瞬間移動してしまう)
            CustomRoleManager.OnCheckMurder(Player, target, target, target, true, Killpower: 3, deathReason: CustomDeathReason.Bombed);
        }

        if (DiesInExplosion)
        {
            // 巻き込んだキルの処理が終わってから、自分も死ぬ
            _ = new LateTask(() =>
            {
                if (!Player.IsAlive() || GameStates.IsMeeting) return;
                PlayerState.GetByPlayerId(Player.PlayerId).DeathReason = CustomDeathReason.Bombed;
                Player.RpcMurderPlayerV2(Player);
            }, 0.2f, "SelfBomberSuicide", true);
            return;
        }

        if (CanKill && CooldownsResetEachOther)
        {
            Main.AllPlayerKillCooldown[Player.PlayerId] = KillCooldown;
            Player.SetKillCooldown(KillCooldown);
        }
    }
}

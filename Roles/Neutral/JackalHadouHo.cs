using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using HarmonyLib;
using Hazel;
using UnityEngine;

using TownOfHost.Attributes;
using TownOfHost.Modules;
using TownOfHost.Roles.AddOns.Common;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Neutral;

/// <summary>
/// 波動砲ジャッカル / 弾<br/>
/// 元ネタ: SuperNewRoles の WaveCannonJackal。<br/>
/// TownOfHost-Pko (https://github.com/satokazoku/TownOfHost-Pko, GPL-3.0) の JackalHadouHo / Tama を移植した。<br/>
/// 移植時に、ペットでのモード切り替え・サドンデスモード・地蔵・Pko 独自の役職との連動・ボタン画像は外している。<br/>
/// サイドキックを作るまでは、キルボタンのシングルクリックでサイドキック、ダブルクリックで通常キルになる。
/// </summary>
public sealed class JackalHadouHo : RoleBase, ILNKiller, IUsePhantomButton, IDoubleTrigger
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(JackalHadouHo),
            player => new JackalHadouHo(player),
            CustomRoles.JackalHadouHo,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Neutral,
            40300,
            SetUpOptionItem,
            "jhh",
            "#00b4eb",
            (0, 1),
            true,
            countType: CountTypes.Jackal,
            from: From.SuperNewRoles
        );

    public JackalHadouHo(PlayerControl player)
        : base(RoleInfo, player, () => HasTask.False)
    {
        KillCooldown = OptionKillCooldown.GetFloat();
        Cooldown = OptionCoolDown.GetFloat();
        ChargeTime = OptionChargeTime.GetFloat();
        SuperChargeTime = OptionSuperChargeTime.GetFloat();
        BeamTime = OptionBeamTime.GetFloat();
        SuperBeamTime = OptionSuperBeamTime.GetFloat();
        SelfDestructOnMiss = OptionSelfDestructOnMiss.GetBool();
        KillJackal = OptionKillJackal.GetBool();
        CanVent = OptionCanVent.GetBool();
        CanSabotage = OptionCanSabotage.GetBool();
        HasImpostorVision = OptionHasImpostorVision.GetBool();
        CanSideKick = OptionCanMakeSidekick.GetBool();

        IsCharging = false;
        IsSuperCharging = false;
        chargeTimer = 0f;
        superChargeTimer = 0f;
        PlayerSpeed = 0f;
        ShowBeamMark = false;
        HasHit = false;
        IsFiring = false;
        IsLoaded = false;
        IsSuperBeam = false;
        _prevCharging = false;
        _prevSuperCharging = false;
        _prevBeamMark = false;

        CustomRoleManager.LowerOthers.Add(GetLowerTextOthers);
    }

    /// <summary>弾から昇格した波動砲ジャッカル(この人たちはサイドキックできない)</summary>
    public static readonly HashSet<byte> PromotedIds = new();
    [GameModuleInitializer]
    public static void ResetPromoted() => PromotedIds.Clear();

    /// <summary>ジャッカル陣営(ジャッカル・ジャッカルドール・波動砲ジャッカル・弾)か</summary>
    public static bool IsJackalTeam(PlayerControl pc)
        => pc.Is(CountTypes.Jackal) || pc.GetCustomRole() is CustomRoles.Jackal or CustomRoles.Jackaldoll or CustomRoles.JackalHadouHo or CustomRoles.Tama;

    /// <summary>ジャッカル陣営の色(サイドキックしたら、お互いの名前をこの色にする)</summary>
    const string JackalColor = "00b4eb";
    /// <summary>ビームの当たり判定の幅(ビームの中心線からの距離)</summary>
    const float BeamHalfWidth = 1.3f;
    const float SuperBeamHalfWidth = 4.0f;

    public bool IsCharging;
    public bool IsSuperCharging;
    float chargeTimer;
    float superChargeTimer;
    float PlayerSpeed;
    public bool ShowBeamMark;
    bool HasHit;
    bool BeamFacingLeft;
    bool IsFiring = false;
    public bool CanSideKick;
    public bool IsLoaded;
    public bool IsSuperBeam;
    bool _prevCharging;
    bool _prevSuperCharging;
    bool _prevBeamMark;

    static OptionItem OptionKillCooldown;
    static float KillCooldown;
    static OptionItem OptionCoolDown;
    static float Cooldown;
    static OptionItem OptionChargeTime;
    static float ChargeTime;
    static OptionItem OptionSuperChargeTime;
    static float SuperChargeTime;
    static OptionItem OptionBeamTime;
    static float BeamTime;
    static OptionItem OptionSuperBeamTime;
    static float SuperBeamTime;
    static OptionItem OptionSelfDestructOnMiss;
    static bool SelfDestructOnMiss;
    static OptionItem OptionKillJackal;
    static bool KillJackal;
    static OptionItem OptionCanVent;
    static bool CanVent;
    static OptionItem OptionCanSabotage;
    static bool CanSabotage;
    static OptionItem OptionHasImpostorVision;
    static bool HasImpostorVision;
    static OptionItem OptionCanMakeSidekick;
    static OptionItem OptionKillFlash;
    static OptionItem OptionResetOnKill;
    static OptionItem OptionTamaLoadCooldown;
    static OptionItem OptionTamaCanLoad;
    static OptionItem OptionTamaCanVent;
    static OptionItem OptionTamaVentCooldown;
    static OptionItem OptionTamaVentMaxTime;
    static OptionItem OptionTamaCanVentMove;
    static OptionItem OptionTamaCountAsJackalKiller;
    static OptionItem OptionImpostorCanSidekick;
    static OptionItem OptionSidekickCanSeeOldImpostorTeammates;
    static OptionItem OptionImpostorCanSeeNameColor;
    static OptionItem OptionSidekickPromotion;
    static OptionItem OptionTamaCountAsKillerOnlyWhenPromotionEnabled;

    enum OptionName
    {
        JackalHadouHoChargeTime,
        JackalHadouHoSuperChargeTime,
        JackalHadouHoBeamTime,
        JackalHadouHoSuperBeamTime,
        JackalHadouHoSelfDestruct,
        JackalHadouHoKillJackal,
        JackalHadouHoImpostorCanSidekick,
        JackalHadouHoSidekickCanSeeOldImpostorTeammates,
        JackalHadouHoImpostorCanSeeNameColor,
        JackalHadouHoSidekickPromotion,
        HadouHoHitKillFlash,
        HadouHoResetOnKill,
        TamaOption,
        TamaCanLoad,
        TamaLoadCooldown,
        TamaCountAsJackalKiller,
        TamaCountAsKillerOnlyWhenPromotionEnabled,
    }

    public static float GetTamaLoadCooldown() => OptionTamaLoadCooldown?.GetFloat() ?? 10f;
    public static bool GetTamaCanLoad() => OptionTamaCanLoad?.GetBool() ?? true;
    public static bool GetTamaCanVent() => OptionTamaCanVent?.GetBool() ?? false;
    public static float GetTamaVentCooldown() => OptionTamaVentCooldown?.GetFloat() ?? 0f;
    public static float GetTamaVentMaxTime() => OptionTamaVentMaxTime?.GetFloat() ?? 0f;
    public static bool GetTamaCanVentMove() => OptionTamaCanVentMove?.GetBool() ?? false;
    public static bool GetTamaCountAsJackalKiller() => OptionTamaCountAsJackalKiller?.GetBool() ?? false;
    public static bool GetTamaCountAsKillerOnlyWhenPromotionEnabled() => OptionTamaCountAsKillerOnlyWhenPromotionEnabled?.GetBool() ?? false;
    public static bool GetSidekickPromotion() => OptionSidekickPromotion?.GetBool() ?? false;

    static void SetUpOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCoolDown = FloatOptionItem.Create(RoleInfo, 11, GeneralOption.Cooldown, OptionBaseCoolTime, 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionChargeTime = FloatOptionItem.Create(RoleInfo, 12, OptionName.JackalHadouHoChargeTime, new(0.5f, 10f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSuperChargeTime = FloatOptionItem.Create(RoleInfo, 13, OptionName.JackalHadouHoSuperChargeTime, new(0.5f, 15f, 0.5f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionBeamTime = FloatOptionItem.Create(RoleInfo, 14, OptionName.JackalHadouHoBeamTime, new(0.5f, 10f, 0.5f), 3f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSuperBeamTime = FloatOptionItem.Create(RoleInfo, 15, OptionName.JackalHadouHoSuperBeamTime, new(0.5f, 15f, 0.5f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSelfDestructOnMiss = BooleanOptionItem.Create(RoleInfo, 16, OptionName.JackalHadouHoSelfDestruct, false, false);
        OptionKillJackal = BooleanOptionItem.Create(RoleInfo, 17, OptionName.JackalHadouHoKillJackal, false, false);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 18, GeneralOption.CanVent, true, false);
        OptionCanSabotage = BooleanOptionItem.Create(RoleInfo, 19, GeneralOption.CanUseSabotage, false, false);
        OptionHasImpostorVision = BooleanOptionItem.Create(RoleInfo, 20, GeneralOption.ImpostorVision, true, false);
        OptionKillFlash = BooleanOptionItem.Create(RoleInfo, 36, OptionName.HadouHoHitKillFlash, true, false);
        // 38 から先は付属役職の設定(RoleAddAddons)が自動で番号を使うので、離れた番号にしている
        OptionResetOnKill = BooleanOptionItem.Create(RoleInfo, 90, OptionName.HadouHoResetOnKill, false, false);
        OptionCanMakeSidekick = BooleanOptionItem.Create(RoleInfo, 21, GeneralOption.CanCreateSideKick, true, false);
        // 22 は Pko の「サイドキックのクールダウン」(会議でのサイドキック用)が使っていた番号なので空けておく
        OptionImpostorCanSidekick = BooleanOptionItem.Create(RoleInfo, 23, OptionName.JackalHadouHoImpostorCanSidekick, false, false, OptionCanMakeSidekick);
        OptionSidekickCanSeeOldImpostorTeammates = BooleanOptionItem.Create(RoleInfo, 24, OptionName.JackalHadouHoSidekickCanSeeOldImpostorTeammates, false, false, OptionImpostorCanSidekick);
        OptionImpostorCanSeeNameColor = BooleanOptionItem.Create(RoleInfo, 34, OptionName.JackalHadouHoImpostorCanSeeNameColor, false, false, OptionImpostorCanSidekick);
        OptionSidekickPromotion = BooleanOptionItem.Create(RoleInfo, 35, OptionName.JackalHadouHoSidekickPromotion, false, false, OptionCanMakeSidekick);

        ObjectOptionitem.Create(RoleInfo, 25, OptionName.TamaOption, true, null);
        OptionTamaCanLoad = BooleanOptionItem.Create(RoleInfo, 26, OptionName.TamaCanLoad, true, false);
        OptionTamaLoadCooldown = FloatOptionItem.Create(RoleInfo, 27, OptionName.TamaLoadCooldown, new(0f, 60f, 0.5f), 10f, false, OptionTamaCanLoad)
            .SetValueFormat(OptionFormat.Seconds);
        OptionTamaCanVent = BooleanOptionItem.Create(RoleInfo, 28, GeneralOption.CanVent, false, false);
        OptionTamaVentCooldown = FloatOptionItem.Create(RoleInfo, 29, GeneralOption.Cooldown, new(0f, 180f, 0.5f), 0f, false, OptionTamaCanVent)
            .SetValueFormat(OptionFormat.Seconds);
        OptionTamaVentMaxTime = FloatOptionItem.Create(RoleInfo, 30, GeneralOption.EngineerInVentCooldown, new(0f, 180f, 0.5f), 0f, false, OptionTamaCanVent)
            .SetZeroNotation(OptionZeroNotation.Infinity)
            .SetValueFormat(OptionFormat.Seconds);
        OptionTamaCanVentMove = BooleanOptionItem.Create(RoleInfo, 31, "MadmateCanMovedByVent", false, false, OptionTamaCanVent);
        OptionTamaCountAsJackalKiller = BooleanOptionItem.Create(RoleInfo, 32, OptionName.TamaCountAsJackalKiller, false, false);
        OptionTamaCountAsKillerOnlyWhenPromotionEnabled = BooleanOptionItem.Create(RoleInfo, 33, OptionName.TamaCountAsKillerOnlyWhenPromotionEnabled, false, false, OptionTamaCountAsJackalKiller);

        ObjectOptionitem.Create(RoleInfo, 37, "AddonOption", true, null).SetOptionName(() => "Sidekick Setting");
        RoleAddAddons.Create(RoleInfo, 38, NeutralKiller: true);
    }

    public float CalculateKillCooldown() => KillCooldown;
    public bool CanUseSabotageButton() => CanSabotage;
    public bool CanUseImpostorVentButton() => CanVent;
    public override bool CanClickUseVentButton => CanVent;
    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
    {
        if (IsCharging || IsSuperCharging || ShowBeamMark) return false;
        return CanVent;
    }
    public override bool CanVentMoving(PlayerPhysics physics, int ventId) => CanVent;
    public override void Add()
    {
        PlayerSpeed = Main.AllPlayerSpeed[Player.PlayerId];
        CanSideKick = !PromotedIds.Contains(Player.PlayerId) && OptionCanMakeSidekick.GetBool();
        Player.AddDoubleTrigger();
        Facing = new FacingTracker(Player);
    }
    /// <summary>向いている向き(ホストの画面の向きは逆になることがあるので、位置の動きから記録する)</summary>
    FacingTracker Facing;

    public override void OnDestroy()
    {
        CustomRoleManager.LowerOthers.Remove(GetLowerTextOthers);

        if (IsCharging || IsSuperCharging || ShowBeamMark || IsFiring)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = PlayerSpeed;
            Player.MarkDirtySettings();
            if (AmongUsClient.Instance.AmHost)
            {
                Player.SyncSettings();
            }
            IsCharging = false;
            IsSuperCharging = false;
            ShowBeamMark = false;
            IsFiring = false;
            SetRoleTextHeight(false);
        }
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(HasImpostorVision);
        AURoleOptions.PhantomCooldown = Cooldown;
    }

    public override bool CanUseAbilityButton() => !IsSuperCharging && !IsSuperBeam;

    bool IUsePhantomButton.IsPhantomRole => true;
    /// <summary>通常キルをしたときに、波動砲(ファントムボタン)のクールダウンもリセットするか</summary>
    bool IUsePhantomButton.IsresetAfterKill => OptionResetOnKill.GetBool();

    /// <summary>この人をサイドキック(弾に)できるか</summary>
    bool CanSidekickTarget(PlayerControl target)
    {
        if (IsJackalTeam(target)) return false;
        var role = target.GetCustomRole();
        if (role.IsImpostor() && !OptionImpostorCanSidekick.GetBool()) return false;
        return true;
    }

    /// <summary>サイドキックを作るまでは、シングルクリック/ダブルクリックを見分ける</summary>
    bool IDoubleTrigger.CheckAction => CanSideKick;
    /// <summary>シングルクリック: サイドキックする(キルはしない)</summary>
    public bool SingleAction(PlayerControl killer, PlayerControl target)
    {
        if (!target.IsAlive()) return false;
        DoSideKick(target);
        return false;
    }
    /// <summary>ダブルクリック: 通常キル</summary>
    public bool DoubleAction(PlayerControl killer, PlayerControl target) => true;

    public void SetLoaded(bool loaded)
    {
        IsLoaded = loaded;
        SendRpc();
        if (loaded)
        {
            Utils.SendMessage(GetString("JackalHadouHoLoaded"), Player.PlayerId);
            UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
        }
    }

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = false;
        ResetCooldown = false;

        if (IsFiring || ShowBeamMark || !Player.IsAlive() || IsCharging || IsSuperCharging) return;

        IsFiring = true;
        // 撃つ向きはチャージを始めた時点で決める(チャージ中の★と、撃つビームの向きをそろえる)
        BeamFacingLeft = Facing.FacingLeft;
        SendBeamDirection(BeamFacingLeft);
        if (IsLoaded)
        {
            IsSuperCharging = true;
            superChargeTimer = 0f;
            Utils.AllPlayerKillFlash();
            StartSuperChargeFlashLoop();
        }
        else
        {
            IsCharging = true;
            chargeTimer = 0f;
            Utils.AllPlayerKillFlash();
        }

        // チャージ中は動けず、通常キルもできない
        Main.AllPlayerSpeed[Player.PlayerId] = Main.MinSpeed;
        Player.MarkDirtySettings();
        Main.AllPlayerKillCooldown[Player.PlayerId] = 60f;
        Player.SetKillCooldown(60f);
        Player.SyncSettings();
        _ = new LateTask(() => { Player.SyncSettings(); }, 0.1f, "JackalHadouHoKillTimer", true);
        _prevCharging = IsCharging;
        _prevSuperCharging = IsSuperCharging;
        _prevBeamMark = ShowBeamMark;
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        SendRpc();
    }

    /// <summary>超チャージ中は 0.5 秒ごとに全員の画面を光らせる</summary>
    void StartSuperChargeFlashLoop()
    {
        const float flashInterval = 0.5f;
        int count = (int)(SuperChargeTime / flashInterval);
        for (int i = 1; i <= count; i++)
        {
            float t = i * flashInterval;
            _ = new LateTask(() =>
            {
                if (!Player.IsAlive() || !IsSuperCharging) return;
                if (GameStates.IsMeeting || GameStates.CalledMeeting) return;
                Utils.AllPlayerKillFlash();
            }, t, "JHHSuperChargeFlash", true);
        }
    }

    /// <summary>ビームの文字と重ならないように、役職名の表示を隠す/戻す</summary>
    void SetRoleTextHeight(bool beaming)
    {
        var t = Player.cosmetics.nameText.transform.Find("RoleText");
        if (t == null) return;
        var tmp = t.GetComponent<TMPro.TextMeshPro>();
        if (tmp == null) return;
        if (beaming) tmp.text = "<alpha=#00>　</alpha>";
        else tmp.enabled = true;
        var pos = t.localPosition;
        t.localPosition = new Vector3(pos.x, 0.35f, pos.z);
    }

    private void ResetAllState()
    {
        IsCharging = false;
        IsSuperCharging = false;
        ShowBeamMark = false;
        chargeTimer = 0f;
        superChargeTimer = 0f;
        HasHit = false;
        IsFiring = false;
        IsSuperBeam = false;
        _prevCharging = false;
        _prevSuperCharging = false;
        _prevBeamMark = false;
        Main.AllPlayerSpeed[Player.PlayerId] = PlayerSpeed;
        Player.MarkDirtySettings();
        Player.SyncSettings();
        SetRoleTextHeight(false);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (player.AmOwner && Is(player))
            AURoleOptions.PhantomCooldown = Cooldown;

        if (IsCharging) chargeTimer += Time.fixedDeltaTime;
        if (IsSuperCharging) superChargeTimer += Time.fixedDeltaTime;

        if (!AmongUsClient.Instance.AmHost) return;

        // チャージ中・発射中は向きを固定する
        if (GameStates.IsInTask && Player.IsAlive() && !IsCharging && !IsSuperCharging && !ShowBeamMark) Facing.Update();

        if (MeetingHud.Instance != null)
        {
            if (IsCharging || IsSuperCharging || ShowBeamMark || IsFiring)
            {
                ResetAllState();
                UtilsNotifyRoles.NotifyRoles();
                SendRpc();
            }
            return;
        }

        if (!Player.IsAlive() && (IsCharging || IsSuperCharging || ShowBeamMark))
        {
            ResetAllState();
            UtilsNotifyRoles.NotifyRoles();
            SendRpc();
            return;
        }

        bool changed = (IsCharging != _prevCharging) || (IsSuperCharging != _prevSuperCharging) || (ShowBeamMark != _prevBeamMark);
        if (changed)
        {
            _prevCharging = IsCharging;
            _prevSuperCharging = IsSuperCharging;
            _prevBeamMark = ShowBeamMark;
            UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        }

        if (ShowBeamMark && Player.IsAlive()) ApplyBeamHit();
        if (IsCharging && chargeTimer >= ChargeTime) FireBeam();
        if (IsSuperCharging && superChargeTimer >= SuperChargeTime) FireSuperBeam();
    }

    void FireBeam()
    {
        if (!Player.IsAlive()) return;
        Utils.AllPlayerKillFlash();
        IsCharging = false; chargeTimer = 0f;
        HasHit = false; ShowBeamMark = true; IsSuperBeam = false;
        SetRoleTextHeight(true);
        _prevCharging = false; _prevBeamMark = true;
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        SendRpc();
        ApplyBeamHit();
        _ = new LateTask(() => FinishBeam(), BeamTime, "JHHBeamEnd", true);
    }

    void FireSuperBeam()
    {
        if (!Player.IsAlive() || !IsSuperCharging) return;
        Utils.AllPlayerKillFlash();
        IsSuperCharging = false; superChargeTimer = 0f;
        HasHit = false; ShowBeamMark = true; IsLoaded = false; IsSuperBeam = true;

        // 超波動砲は、装填した弾を消費する(弾は死亡する)
        foreach (var pc in PlayerCatch.AllAlivePlayerControls)
        {
            if (pc.GetRoleClass() is Tama tama && tama.OwnerId == Player.PlayerId)
            {
                PlayerState.GetByPlayerId(pc.PlayerId).DeathReason = CustomDeathReason.Sacrifice;
                pc.RpcExileV3();
                PlayerState.GetByPlayerId(pc.PlayerId).SetDead();
                UtilsGameLog.AddGameLog("JackalHadouHo", string.Format(GetString("JackalHadouHoLogTamaUsed"), UtilsName.GetPlayerColor(pc, true)));
                break;
            }
        }

        SetRoleTextHeight(true);
        _prevSuperCharging = false; _prevBeamMark = true;
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        SendRpc();
        ApplyBeamHit();
        _ = new LateTask(() => FinishBeam(), SuperBeamTime, "JHHSuperBeamEnd", true);
    }

    void FinishBeam()
    {
        ShowBeamMark = false; _prevBeamMark = false; IsSuperBeam = false;
        SetRoleTextHeight(false);
        Main.AllPlayerSpeed[Player.PlayerId] = PlayerSpeed;
        Player.MarkDirtySettings();

        if (!Player.IsAlive())
        {
            IsFiring = false;
            UtilsNotifyRoles.NotifyRoles(); SendRpc(); return;
        }
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        SendRpc();

        if (!HasHit && SelfDestructOnMiss)
        {
            PlayerState.GetByPlayerId(Player.PlayerId).DeathReason = CustomDeathReason.Suicide;
            Player.RpcMurderPlayerV2(Player);
            IsFiring = false; return;
        }

        // 撃ち終わったら、通常キルと波動砲の両方のクールダウンをリセットする
        _ = new LateTask(() =>
        {
            if (!Player.IsAlive()) { IsFiring = false; return; }

            Main.AllPlayerKillCooldown[Player.PlayerId] = KillCooldown;
            Player.SetKillCooldown(KillCooldown);

            if (PlayerControl.LocalPlayer != null && Is(PlayerControl.LocalPlayer))
                AURoleOptions.PhantomCooldown = Cooldown;
            Player.RpcResetAbilityCooldown(Sync: true);
            UtilsNotifyRoles.NotifyRoles(OnlyMeName: true);
            _ = new LateTask(() => { IsFiring = false; }, 0.3f, "JHHResetFiring", true);
        }, 0.2f, "JHHResetKillCool", true);
    }

    void ApplyBeamHit()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        var myPos = Player.GetTruePosition();
        Vector2 dir = BeamFacingLeft ? Vector2.left : Vector2.right;
        float halfWidth = IsSuperBeam ? SuperBeamHalfWidth : BeamHalfWidth;
        int killPower = IsSuperBeam ? 10 : 3;
        // ループ中のキルで生存者一覧が変わるので、先に配列へ写してから回す
        foreach (var target in PlayerCatch.AllAlivePlayerControls.ToArray())
        {
            if (target is null) continue;
            if (!Player.IsAlive()) break;
            if (target.PlayerId == Player.PlayerId) continue;
            if (!target.IsAlive()) continue;
            if (!KillJackal && IsJackalTeam(target)) continue;
            var toTarget = target.GetTruePosition() - myPos;
            float dot = Vector2.Dot(toTarget, dir);
            if (dot <= 0) continue;
            if ((toTarget - dir * dot).magnitude > halfWidth) continue;
            // 見た目は相手がその場で倒れる形にする(波動砲ジャッカルがキルした形にすると、相手の位置へ瞬間移動してしまう)
            CustomRoleManager.OnCheckMurder(Player, target, target, target, true, Killpower: killPower, deathReason: CustomDeathReason.Evaporation);
            if (OptionKillFlash.GetBool())
            {
                Player.KillFlash();
            }
            HasHit = true;
            UtilsGameLog.AddGameLog("JackalHadouHo", $"{GetString(IsSuperBeam ? "JackalHadouHoLogSuperBeam" : "JackalHadouHoLogBeam")} {UtilsName.GetPlayerColor(Player, true)} ═> {UtilsName.GetPlayerColor(target, true)}");
        }
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        ResetAllState(); UtilsNotifyRoles.NotifyRoles(ForceLoop: true); SendRpc();
    }

    public override void OnStartMeeting()
    {
        ResetAllState();
        Facing?.Reset();
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (!Player.IsAlive()) return;

        if (PlayerControl.LocalPlayer != null && Is(PlayerControl.LocalPlayer))
            AURoleOptions.PhantomCooldown = Cooldown;
        Player.RpcResetAbilityCooldown();

        Main.AllPlayerKillCooldown[Player.PlayerId] = KillCooldown;
        Player.SetKillCooldown(KillCooldown);
    }

    private void DoSideKick(PlayerControl target)
    {
        if (!CanSideKick) return;
        if (!CanSidekickTarget(target) || PromotedIds.Contains(Player.PlayerId))
        {
            Utils.SendMessage(GetString("JackalHadouHoSkCannot"), Player.PlayerId);
            return;
        }
        CanSideKick = false;
        // 波動砲ジャッカル本人にはガードの演出を出さない(出すとキルボタンのクールダウンが戻ってしまう)。
        // 本人には、相手の名前がジャッカル陣営の色になることでサイドキックできたと分かる
        target.RpcProtectedMurderPlayer(Player);
        target.RpcProtectedMurderPlayer(target);
        target.RpcSetCustomRole(CustomRoles.Tama, log: null);
        if (target.GetRoleClass() is Tama tama) tama.SetOwner(Player.PlayerId);
        if (!Utils.RoleSendList.Contains(target.PlayerId)) Utils.RoleSendList.Add(target.PlayerId);

        // 波動砲ジャッカルと弾は、お互いの名前をジャッカル陣営の色にする
        SetSameNameColor(Player, target);
        SetSameNameColor(target, Player);

        if (OptionSidekickCanSeeOldImpostorTeammates.GetBool())
        {
            var state = PlayerState.GetByPlayerId(target.PlayerId);
            foreach (var imp in PlayerCatch.AllPlayerFirstTypes.Where(x => x.Value is CustomRoleTypes.Impostor))
            {
                if (state.TargetColorData.ContainsKey(imp.Key)) NameColorManager.Remove(target.PlayerId, imp.Key);
                NameColorManager.Add(target.PlayerId, imp.Key, "ffffff");
            }
        }
        if (OptionImpostorCanSeeNameColor.GetBool())
        {
            foreach (var imp in PlayerCatch.AllPlayerFirstTypes.Where(x => x.Value is CustomRoleTypes.Impostor))
            {
                var impostorstate = PlayerState.GetByPlayerId(imp.Key);
                if (impostorstate.TargetColorData.ContainsKey(target.PlayerId)) NameColorManager.Remove(imp.Key, target.PlayerId);
                NameColorManager.Add(imp.Key, target.PlayerId, "ffffff");
            }
        }

        UtilsGameLog.AddGameLog("SideKick",
            string.Format(GetString("log.Sidekick"),
            UtilsName.GetPlayerColor(target, true) + $"({UtilsRoleText.GetTrueRoleName(target.PlayerId)})",
            UtilsName.GetPlayerColor(Player, true)));

        UtilsOption.MarkEveryoneDirtySettings();

        // サイドキックしても、通常キルと波動砲のクールダウンはリセットしない
        SendRpc(); UtilsNotifyRoles.NotifyRoles();
    }

    /// <summary>seer から見た target の名前を、ジャッカル陣営の色にする</summary>
    static void SetSameNameColor(PlayerControl seer, PlayerControl target)
    {
        var state = PlayerState.GetByPlayerId(seer.PlayerId);
        if (state.TargetColorData.ContainsKey(target.PlayerId)) NameColorManager.Remove(seer.PlayerId, target.PlayerId);
        NameColorManager.Add(seer.PlayerId, target.PlayerId, JackalColor);
    }

    // RPC の先頭 1 バイトで種類を見分ける (0: 状態, 1: ビームの向き)
    public void SendRpc()
    {
        using var sender = CreateSender();
        sender.Writer.Write((byte)0);
        sender.Writer.Write(IsCharging);
        sender.Writer.Write(IsSuperCharging);
        sender.Writer.Write(ShowBeamMark);
        sender.Writer.Write(CanSideKick);
        sender.Writer.Write(IsLoaded);
        sender.Writer.Write(IsSuperBeam);
    }

    void SendBeamDirection(bool left)
    {
        using var sender = CreateSender();
        sender.Writer.Write((byte)1);
        sender.Writer.Write(left);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        if (reader.ReadByte() == 1)
        {
            BeamFacingLeft = reader.ReadBoolean();
            return;
        }
        // 弾だった頃の RPC が昇格後に届いた場合は長さが足りないので無視する
        if (reader.BytesRemaining < 6) return;
        var wasCharging = IsCharging;
        var wasSuperCharging = IsSuperCharging;
        var wasBeamMark = ShowBeamMark;
        IsCharging = reader.ReadBoolean();
        IsSuperCharging = reader.ReadBoolean();
        ShowBeamMark = reader.ReadBoolean();
        CanSideKick = reader.ReadBoolean();
        IsLoaded = reader.ReadBoolean();
        IsSuperBeam = reader.ReadBoolean();

        // チャージ開始時はホストと同じくタイマーを 0 から
        if (!wasCharging && IsCharging) chargeTimer = 0f;
        if (!wasSuperCharging && IsSuperCharging) superChargeTimer = 0f;
        // 発射が終わったら隠していた役職名を戻す
        if (wasBeamMark && !ShowBeamMark) SetRoleTextHeight(false);
    }

    public override bool GetTemporaryName(ref string name, ref bool NoMarker, bool isForMeeting, PlayerControl seer, PlayerControl seen = null)
    {
        seen ??= seer;
        if (!Player.IsAlive() || isForMeeting) return false;
        string myColor = "#" + ColorUtility.ToHtmlStringRGB(Palette.PlayerColors[Player.Data.DefaultOutfit.ColorId]);

        // チャージ中: 撃つ向きの側に大きな★を出す
        if ((IsCharging || IsSuperCharging) && seen.PlayerId == Player.PlayerId)
        {
            bool fl = BeamFacingLeft;
            string bigStar = $"<size=800%><color={myColor}>★</color></size>";
            string blank = "　　　";
            name = "<line-height=1200%>\n" + (fl ? bigStar + blank : blank + bigStar) + "</line-height>";
            NoMarker = true; return true;
        }

        if (seen == seer && Is(seer) && !seer.IsModClient() && (IsCharging || IsSuperCharging || ShowBeamMark))
        {
            if (ShowBeamMark && seen.PlayerId == Player.PlayerId) { BuildBeamName(ref name, myColor, false); NoMarker = true; return true; }
            return false;
        }

        // 発射中: 名前を大きな「★━━━」に差し替えてビームに見せる
        if (ShowBeamMark && seen.PlayerId == Player.PlayerId)
        {
            SetRoleTextHeight(true);
            BuildBeamName(ref name, myColor, true);
            NoMarker = true; return true;
        }
        return false;
    }

    void BuildBeamName(ref string name, string myColor, bool wider)
    {
        SetRoleTextHeight(true);
        bool fl = BeamFacingLeft;
        string star = $"<voffset=0.35em><size=800%><color={myColor}>★</color></size></voffset>";

        string beam = IsSuperBeam ? "<#f00>━━━━━</color>" : "<#00CFFF>━━━━━━━</color>";
        string finalBeam = IsSuperBeam ? beam : beam + beam;

        string blank = IsSuperBeam ? "<size=1800%>　</size>" : "<size=1200%>　</size>";
        string sB = fl ? star + blank : blank + star;
        string lB = fl ? finalBeam + sB : sB + finalBeam;

        string hugeBlank = "<alpha=#00>" + new string('　', IsSuperBeam ? 1 : 10) + "</alpha>";

        string ls;
        if (IsSuperBeam)
            ls = wider ? "<line-height=15000%>\n" : "<line-height=11000%>\n";
        else
            ls = wider ? "<line-height=5300%>\n" : "<line-height=4300%>\n";

        string ss = IsSuperBeam ? "<size=15000%>" : "<size=5000%>";
        string se = "</size></line-height>";

        name = fl
            ? ls + $"{ss}{lB}{se}{ss}{hugeBlank}{se}"
            : ls + $"{ss}{hugeBlank}{se}{ss}{lB}{se}";
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seen.PlayerId != seer.PlayerId || isForMeeting || !Player.IsAlive() || !Is(seer)) return "";
        string size = isForHud ? "" : "<size=60%>";

        if (IsSuperCharging)
        {
            var r = Mathf.Max(0f, SuperChargeTime - superChargeTimer);
            return $"{(isForHud ? "" : "<size=100%>")}<color=#ff0000>{string.Format(GetString("JackalHadouHoSuperCharging"), r.ToString("F1"))}</color>";
        }
        if (IsCharging)
        {
            var rem = Mathf.Max(0f, ChargeTime - chargeTimer);
            return $"{(isForHud ? "" : "<size=100%>")}<color=#ff0000>{string.Format(GetString("HadouHoCharging"), rem.ToString("F1"))}</color>";
        }
        if (ShowBeamMark) return "";

        if (IsLoaded) return $"{size}<color=#00b4eb>{GetString("JackalHadouHoLowerLoaded")}</color>";
        if (CanSideKick) return $"{size}<color=#ff0000>{GetString("JackalHadouHoLowerTextSk")}</color>";
        return $"{size}<color=#ff0000>{GetString("HadouHoLowerText")}</color>";
    }

    /// <summary>ほかの人の画面の下にも、チャージの残り秒数を出す</summary>
    public string GetLowerTextOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seen != seer || isForMeeting || !Player.IsAlive()) return "";
        if (IsSuperCharging && seer.PlayerId != Player.PlayerId)
            return $"\n<size=100%><color=#ff0000>{string.Format(GetString("JackalHadouHoSuperCharging"), (int)Mathf.Max(0f, SuperChargeTime - superChargeTimer))}</color></size>";
        if (IsCharging && seer.PlayerId != Player.PlayerId)
            return $"\n<size=100%><color=#ff0000>{string.Format(GetString("HadouHoCharging"), (int)Mathf.Max(0f, ChargeTime - chargeTimer))}</color></size>";
        return "";
    }

    public override string GetAbilityButtonText() => GetString(IsLoaded ? "JackalHadouHoSuperAbility" : "HadouHoAbility");

    public bool OverrideKillButtonText(out string text)
    {
        text = GetString("Sidekick");
        return CanSideKick;
    }

    /// <summary>はしごに乗ったら、チャージや発射を取りやめる</summary>
    void CancelBeam()
    {
        bool wasSuper = IsSuperCharging || IsSuperBeam;
        float remain = wasSuper ? SuperChargeTime - superChargeTimer : ChargeTime - chargeTimer;
        IsCharging = false;
        IsSuperCharging = false;
        ShowBeamMark = false; _prevBeamMark = false; IsSuperBeam = false;
        _prevCharging = false; _prevSuperCharging = false;
        SetRoleTextHeight(false);
        Main.AllPlayerSpeed[Player.PlayerId] = PlayerSpeed;
        Player.MarkDirtySettings();
        if (!Player.IsAlive())
        {
            IsFiring = false;
            UtilsNotifyRoles.NotifyRoles(); SendRpc(); return;
        }
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        SendRpc();
        var waittime = (wasSuper ? SuperBeamTime : BeamTime) + Mathf.Max(0f, remain);
        _ = new LateTask(() => { IsFiring = false; }, waittime, "JHHCancel", true);
    }

    [HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.ClimbLadder))]
    class JackalHadouHoLadderPatch
    {
        public static void Postfix(PlayerPhysics __instance)
        {
            if (!AmongUsClient.Instance.AmHost) return;
            if (__instance.myPlayer.GetRoleClass() is JackalHadouHo jhh && (jhh.ShowBeamMark || jhh.IsCharging || jhh.IsSuperCharging))
                jhh.CancelBeam();
        }
    }
}

/// <summary>
/// 弾(波動砲ジャッカルのサイドキック)<br/>
/// 波動砲ジャッカルにキルボタンを押すと装填でき、装填すると波動砲ジャッカルが超波動砲を撃てる。
/// 装填している間は波動砲ジャッカルにくっついて動き、超波動砲を撃つと消費される(死亡する)。
/// </summary>
public sealed class Tama : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Tama),
            player => new Tama(player),
            CustomRoles.Tama,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Neutral,
            40400,
            null,
            "bul",
            "#00b4eb",
            (1, 5),
            from: From.SuperNewRoles,
            isDesyncImpostor: true,
            countType: CountTypes.Crew
        );

    public Tama(PlayerControl player)
    : base(RoleInfo, player, () => HasTask.False)
    {
        OwnerId = byte.MaxValue;
        hasLoaded = false;
        isLoading = false;
        ApplyJackalKillerCount();
    }

    public byte OwnerId;
    public bool hasLoaded;
    bool isLoading;
    int snapFrame = 0;

    public void SetOwner(byte ownerId)
    {
        OwnerId = ownerId;
        SendRPC();
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(true);
        AURoleOptions.EngineerCooldown = JackalHadouHo.GetTamaVentCooldown();
        AURoleOptions.EngineerInVentMaxTime = JackalHadouHo.GetTamaVentMaxTime();
    }

    public float CalculateKillCooldown() => JackalHadouHo.GetTamaLoadCooldown();

    public bool CanUseKillButton()
    {
        if (!JackalHadouHo.GetTamaCanLoad()) return false;
        return Player.IsAlive() && !hasLoaded && !isLoading && IsOwnerAlive();
    }
    private void ApplyJackalKillerCount()
    {
        var shouldCount = JackalHadouHo.GetTamaCountAsJackalKiller()
            && (!JackalHadouHo.GetTamaCountAsKillerOnlyWhenPromotionEnabled() || JackalHadouHo.GetSidekickPromotion());
        MyState.SetCountType(shouldCount ? CountTypes.Jackal : CountTypes.Crew);
    }

    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => JackalHadouHo.GetTamaCanVent();
    public override bool CanVentMoving(PlayerPhysics physics, int ventId) => JackalHadouHo.GetTamaCanVentMove();

    private bool IsOwnerAlive()
    {
        if (OwnerId == byte.MaxValue) return false;
        var owner = PlayerCatch.GetPlayerById(OwnerId);
        return owner != null && owner.IsAlive();
    }

    /// <summary>キルボタンは「装填」に使う(キルはしない)</summary>
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        info.DoKill = false;
        if (!JackalHadouHo.GetTamaCanLoad()) return;

        var (_, target) = info.AttemptTuple;
        if (hasLoaded || isLoading) return;
        if (target.PlayerId != OwnerId) return;

        isLoading = true;
        hasLoaded = true;

        var owner = PlayerCatch.GetPlayerById(OwnerId);
        if (owner?.GetRoleClass() is JackalHadouHo jhh)
            jhh.SetLoaded(true);

        SendRPC();
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
        Utils.SendMessage(GetString("TamaLoaded"), Player.PlayerId);
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
    {
        if (!JackalHadouHo.GetTamaCanLoad()) return $"<color=#5e5e5e>{GetString("TamaProgressCannotLoad")}</color>";
        if (hasLoaded) return $"<color=#00b4eb>{GetString("TamaProgressLoaded")}</color>";
        return $"<color=#5e5e5e>{GetString("TamaProgressNotLoaded")}</color>";
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (!Is(seer) || seer.PlayerId != seen.PlayerId || isForMeeting || !Player.IsAlive()) return "";
        string size = isForHud ? "" : "<size=60%>";

        if (!JackalHadouHo.GetTamaCanLoad())
            return $"{size}<color=#5e5e5e>{GetString("TamaLowerCannotLoad")}</color>";
        if (hasLoaded)
            return $"{size}<color=#00b4eb>{GetString("TamaLowerLoaded")}</color>";
        if (!IsOwnerAlive())
            return $"{size}<color=#5e5e5e>{GetString("TamaLowerOwnerDead")}</color>";
        return $"{size}<color=#00b4eb>{GetString("TamaLowerText")}</color>";
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        ApplyJackalKillerCount();

        if (!AmongUsClient.Instance.AmHost) return;
        if (!GameStates.IsInTask) return;
        if (OwnerId == byte.MaxValue) return;

        var owner = PlayerCatch.GetPlayerById(OwnerId);

        if (!player.IsAlive() && hasLoaded)
        {
            hasLoaded = false;
            isLoading = false;
            if (owner?.GetRoleClass() is JackalHadouHo jhh)
                jhh.SetLoaded(false);
            SendRPC();
            return;
        }

        // ご主人がいなくなったら、設定に応じて波動砲ジャッカルに昇格する
        if (player.IsAlive() && (owner == null || !owner.IsAlive() || owner.GetCustomRole() != CustomRoles.JackalHadouHo))
        {
            OwnerId = byte.MaxValue;
            if (!JackalHadouHo.GetSidekickPromotion())
            {
                SendRPC();
                return;
            }

            MyState.SetCountType(CountTypes.Jackal);
            if (!Utils.RoleSendList.Contains(Player.PlayerId))
                Utils.RoleSendList.Add(Player.PlayerId);
            JackalHadouHo.PromotedIds.Add(Player.PlayerId);
            // 役職を変える前に弾の RPC を送る(変えた後だと波動砲ジャッカルが読んでしまう)
            SendRPC();
            Player.RpcSetCustomRole(CustomRoles.JackalHadouHo, true);
            // 昇格した波動砲ジャッカルはサイドキックできないことを MOD クライアントにも送る
            var promoted = Player;
            if (promoted.GetRoleClass() is JackalHadouHo newJhh) newJhh.SendRpc();
            _ = new LateTask(() =>
            {
                if (promoted.GetRoleClass() is JackalHadouHo lateJhh) lateJhh.SendRpc();
            }, 0.5f, "JHHPromotedSync", true);
            UtilsNotifyRoles.NotifyRoles();
            return;
        }

        if (!hasLoaded) return;
        if (owner == null || !owner.IsAlive() || !player.IsAlive()) return;

        // 装填している間は、波動砲ジャッカルにくっついて動く
        snapFrame++;
        if (snapFrame % 3 == 0)
        {
            var targetPos = owner.transform.position;
            player.NetTransform.SnapTo(targetPos);

            ushort sid = (ushort)(player.NetTransform.lastSequenceId + 2U);
            var writer = AmongUsClient.Instance.StartRpcImmediately(
                player.NetTransform.NetId, (byte)RpcCalls.SnapTo, SendOption.None);
            NetHelpers.WriteVector2(targetPos, writer);
            writer.Write(sid);
            AmongUsClient.Instance.FinishRpcImmediately(writer);
        }
    }

    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (hasLoaded || isLoading)
        {
            hasLoaded = false;
            isLoading = false;
            var owner = PlayerCatch.GetPlayerById(OwnerId);
            if (owner?.GetRoleClass() is JackalHadouHo jhh)
                jhh.SetLoaded(false);
            SendRPC();
            UtilsNotifyRoles.NotifyRoles();
        }
    }

    public override void OverrideDisplayRoleNameAsSeer(PlayerControl seen, ref bool enabled, ref Color roleColor, ref string roleText, ref bool addon)
    {
        addon = false;
        if (seen.Is(CountTypes.Jackal)) enabled = true;
    }

    public override void OverrideDisplayRoleNameAsSeen(PlayerControl seer, ref bool enabled, ref Color roleColor, ref string roleText, ref bool addon)
    {
        addon = false;
        if (seer.Is(CountTypes.Jackal)) enabled = true;
    }

    public void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(OwnerId);
        sender.Writer.Write(hasLoaded);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        OwnerId = reader.ReadByte();
        hasLoaded = reader.ReadBoolean();
    }

    public bool OverrideKillButtonText(out string text)
    {
        text = GetString("TamaKillButtonText");
        return true;
    }
}

using System.Linq;
using AmongUs.GameOptions;
using HarmonyLib;
using Hazel;
using UnityEngine;

using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

/// <summary>
/// 波動砲<br/>
/// 元ネタ: SuperNewRoles の WaveCannon。<br/>
/// TownOfHost-Pko (https://github.com/satokazoku/TownOfHost-Pko, GPL-3.0) の HadouHo を移植した。<br/>
/// 移植時に、Pko 独自の仕組み(サドンデスモード・地蔵・専用キル処理・ボタン画像)は外している。<br/>
/// ファントムボタンを押すとチャージを始め、チャージが終わると向いている方向(左か右)へビームを撃ち、
/// 一直線上にいるプレイヤーをまとめてキルする。
/// </summary>
public sealed class HadouHo : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(HadouHo),
            player => new HadouHo(player),
            CustomRoles.HadouHo,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            40200,
            SetUpOptionItem,
            "hh",
            OptionSort: (3, 12),
            from: From.SuperNewRoles
        );

    public HadouHo(PlayerControl player)
        : base(RoleInfo, player)
    {
        KillCooldown = OptionKillCoolDown.GetFloat();
        Cooldown = OptionCoolDown.GetFloat();
        ChargeTime = OptionChargeTime.GetFloat();
        BeamTime = OptionBeamTime.GetFloat();
        SelfDestructOnMiss = OptionSelfDestructOnMiss.GetBool();
        KillImpostor = OptionKillImpostor.GetBool();
        IsCharging = false;
        chargeTimer = 0f;
        PlayerSpeed = 0f;
        ShowBeamMark = false;
        HasHit = false;
        IsFiring = false;
        _prevCharging = false;
        _prevBeamMark = false;
        _lastNotifySec = -1;
        CustomRoleManager.LowerOthers.Add(GetLowerTextOthers);
    }

    /// <summary>ビームの当たり判定の幅(ビームの中心線からの距離)</summary>
    const float BeamHalfWidth = 1.3f;

    public bool IsCharging;
    float chargeTimer;
    float PlayerSpeed;
    public bool ShowBeamMark;
    bool HasHit;
    bool BeamFacingLeft;
    bool IsFiring = false;
    bool spawnCooldownStarted = false;
    bool _prevCharging;
    bool _prevBeamMark;
    /// <summary>名前を最後に更新したときのチャージ残り秒数(1秒ごとに更新するため)</summary>
    int _lastNotifySec;
    static OptionItem OptionCoolDown;
    static float Cooldown;
    static OptionItem OptionKillCoolDown;
    static float KillCooldown;
    static OptionItem OptionChargeTime;
    static float ChargeTime;
    static OptionItem OptionBeamTime;
    static float BeamTime;
    static OptionItem OptionSelfDestructOnMiss;
    static bool SelfDestructOnMiss;
    static OptionItem OptionKillImpostor;
    static OptionItem OptionKillFlash;
    static OptionItem OptionResetOnKill;
    static bool KillImpostor;
    enum OptionName { HadouHoChargeTime, HadouHoSelfDestruct, HadouHoKillImpostor, HadouHoBeamTime, HadouHoHitKillFlash, HadouHoResetOnKill }

    static void SetUpOptionItem()
    {
        OptionKillCoolDown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, OptionBaseCoolTime, 30f, false).SetValueFormat(OptionFormat.Seconds);
        OptionCoolDown = FloatOptionItem.Create(RoleInfo, 11, GeneralOption.Cooldown, OptionBaseCoolTime, 30f, false).SetValueFormat(OptionFormat.Seconds);
        OptionChargeTime = FloatOptionItem.Create(RoleInfo, 12, OptionName.HadouHoChargeTime, new(0.5f, 10f, 0.5f), 3f, false).SetValueFormat(OptionFormat.Seconds);
        OptionBeamTime = FloatOptionItem.Create(RoleInfo, 13, OptionName.HadouHoBeamTime, new(0.5f, 10f, 0.5f), 3f, false).SetValueFormat(OptionFormat.Seconds);
        OptionSelfDestructOnMiss = BooleanOptionItem.Create(RoleInfo, 14, OptionName.HadouHoSelfDestruct, false, false);
        OptionKillImpostor = BooleanOptionItem.Create(RoleInfo, 15, OptionName.HadouHoKillImpostor, true, false);
        OptionKillFlash = BooleanOptionItem.Create(RoleInfo, 16, OptionName.HadouHoHitKillFlash, true, false);
        OptionResetOnKill = BooleanOptionItem.Create(RoleInfo, 17, OptionName.HadouHoResetOnKill, false, false);
    }

    public override void Add()
    {
        PlayerSpeed = Main.AllPlayerSpeed[Player.PlayerId];
        spawnCooldownStarted = false;
        Facing = new FacingTracker(Player);
    }
    /// <summary>向いている向き(ホストの画面の向きは逆になることがあるので、位置の動きから記録する)</summary>
    FacingTracker Facing;
    public override void OnDestroy()
    {
        CustomRoleManager.LowerOthers.Remove(GetLowerTextOthers);

        if (IsCharging || ShowBeamMark || IsFiring)
        {
            Main.AllPlayerSpeed[Player.PlayerId] = PlayerSpeed;
            Player.MarkDirtySettings();
            if (AmongUsClient.Instance.AmHost)
            {
                Player.SyncSettings();
            }
            IsCharging = false;
            ShowBeamMark = false;
            IsFiring = false;
            SetRoleTextHeight(false);
        }
    }

    public override void ApplyGameOptions(IGameOptions opt) => AURoleOptions.PhantomCooldown = Cooldown;
    public float CalculateKillCooldown() => KillCooldown;

    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
    {
        // チャージ中・発射中はベントに入れない
        if (IsCharging || ShowBeamMark) return false;
        return true;
    }
    bool IUsePhantomButton.IsPhantomRole => true;
    /// <summary>通常キルをしたときに、波動砲(ファントムボタン)のクールダウンもリセットするか</summary>
    bool IUsePhantomButton.IsresetAfterKill => OptionResetOnKill.GetBool();

    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = false;
        ResetCooldown = false;
        if (IsFiring || ShowBeamMark || !Player.IsAlive() || IsCharging) return;

        IsFiring = true;
        IsCharging = true;
        chargeTimer = 0f;
        _lastNotifySec = (int)ChargeTime;
        // 撃つ向きはチャージを始めた時点で決める(チャージ中の★と、撃つビームの向きをそろえる)
        BeamFacingLeft = Facing.FacingLeft;
        SendBeamDirection(BeamFacingLeft);
        // チャージ中は動けず、通常キルもできない
        Main.AllPlayerSpeed[Player.PlayerId] = Main.MinSpeed;
        Player.MarkDirtySettings();
        Utils.AllPlayerKillFlash();
        Main.AllPlayerKillCooldown[Player.PlayerId] = 60f;
        Player.SetKillCooldown(60f);
        _ = new LateTask(() => { Player.SyncSettings(); }, 0.1f, "HadouHoKillTimer", true);
        Player.SyncSettings();
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        _prevCharging = true;
        _prevBeamMark = false;
        SendRpc();
    }

    /// <summary>ビームの文字と重ならないように、役職名の表示を隠す/戻す</summary>
    void SetRoleTextHeight(bool beaming)
    {
        var t = Player.cosmetics.nameText.transform.Find("RoleText");
        if (t == null) return;
        var rt = t.GetComponent<TMPro.TextMeshPro>();
        if (rt == null) return;
        if (beaming) rt.text = "<alpha=#00>　</alpha>";
        else rt.enabled = true;
        var pos = t.localPosition;
        t.localPosition = new Vector3(pos.x, 0.35f, pos.z);
    }

    private void ResetState()
    {
        IsCharging = false;
        ShowBeamMark = false;
        IsFiring = false;
        chargeTimer = 0f;
        HasHit = false;
        _prevCharging = false;
        _prevBeamMark = false;
        Main.AllPlayerSpeed[Player.PlayerId] = PlayerSpeed;
        Player.MarkDirtySettings();
        SetRoleTextHeight(false);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost)
        {
            // MODクライアントもチャージ残り秒数を自分で進める
            if (IsCharging && MeetingHud.Instance == null && chargeTimer < ChargeTime)
                chargeTimer = Mathf.Min(chargeTimer + Time.fixedDeltaTime, ChargeTime);
            return;
        }

        if (!spawnCooldownStarted && Player.IsAlive() && !GameStates.Intro && GameStates.IsInTask && !GameStates.IsMeeting)
        {
            spawnCooldownStarted = true;
            Player.RpcResetAbilityCooldown(Sync: true);
        }

        // チャージ中・発射中は向きを固定する
        if (GameStates.IsInTask && Player.IsAlive() && !IsCharging && !ShowBeamMark) Facing.Update();

        if (MeetingHud.Instance != null)
        {
            if (IsCharging || ShowBeamMark || IsFiring)
            {
                ResetState();
                UtilsNotifyRoles.NotifyRoles();
                SendRpc();
            }
            return;
        }

        if (!Player.IsAlive() && (IsCharging || ShowBeamMark))
        {
            ResetState();
            UtilsNotifyRoles.NotifyRoles();
            SendRpc();
            return;
        }

        bool changed = (IsCharging != _prevCharging) || (ShowBeamMark != _prevBeamMark);
        if (changed)
        {
            _prevCharging = IsCharging;
            _prevBeamMark = ShowBeamMark;
            UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        }

        if (ShowBeamMark && Player.IsAlive()) ApplyBeamHit();
        if (IsCharging)
        {
            chargeTimer += Time.fixedDeltaTime;
            if (chargeTimer >= ChargeTime) FireBeam();
            else
            {
                // バニラ視点の残り秒数を1秒ごとに更新する
                int remain = (int)(ChargeTime - chargeTimer);
                if (remain != _lastNotifySec)
                {
                    _lastNotifySec = remain;
                    UtilsNotifyRoles.NotifyRoles(OnlyMeName: true);
                }
            }
        }
    }

    void FireBeam()
    {
        if (!Player.IsAlive()) return;
        Utils.AllPlayerKillFlash();
        IsCharging = false; chargeTimer = 0f; HasHit = false; ShowBeamMark = true;
        SetRoleTextHeight(true);
        _prevCharging = false;
        _prevBeamMark = true;
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        SendRpc();
        ApplyBeamHit();

        _ = new LateTask(() =>
        {
            ShowBeamMark = false; _prevBeamMark = false;
            SetRoleTextHeight(false);
            Main.AllPlayerSpeed[Player.PlayerId] = PlayerSpeed;
            Player.MarkDirtySettings();

            if (!Player.IsAlive())
            {
                IsFiring = false;
                UtilsNotifyRoles.NotifyRoles(); SendRpc(); return;
            }
            UtilsNotifyRoles.NotifyRoles(ForceLoop: true); SendRpc();

            if (!HasHit && SelfDestructOnMiss)
            {
                PlayerState.GetByPlayerId(Player.PlayerId).DeathReason = CustomDeathReason.Suicide;
                Player.RpcMurderPlayerV2(Player); IsFiring = false; return;
            }
            _ = new LateTask(() =>
            {
                if (!Player.IsAlive()) { IsFiring = false; return; }
                Main.AllPlayerKillCooldown[Player.PlayerId] = KillCooldown;
                Player.SetKillCooldown(KillCooldown);
                Player.RpcResetAbilityCooldown(Sync: true);
                UtilsNotifyRoles.NotifyRoles(OnlyMeName: true);
                _ = new LateTask(() => { IsFiring = false; }, 0.3f, "HadouHoResetFiring", true);
            }, 0.2f, "HadouHoResetKillCool", true);
        }, BeamTime, "HadouHoBeamEnd", true);
    }
    void ApplyBeamHit()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        var myPos = Player.GetTruePosition();
        Vector2 dir = BeamFacingLeft ? Vector2.left : Vector2.right;
        // ループ中のキルで生存者一覧が変わるので、先に配列へ写してから回す
        foreach (var target in PlayerCatch.AllAlivePlayerControls.ToArray())
        {
            if (target is null) continue;
            if (!Player.IsAlive()) break;
            if (target.PlayerId == Player.PlayerId) continue;
            if (!target.IsAlive()) continue;
            if (!KillImpostor && target.GetCustomRole().IsImpostor()) continue;
            var toTarget = target.GetTruePosition() - myPos;
            float dot = Vector2.Dot(toTarget, dir);
            if (dot <= 0) continue;
            var perp = toTarget - dir * dot;
            if (perp.magnitude > BeamHalfWidth) continue;
            // 見た目は相手がその場で倒れる形にする(波動砲がキルした形にすると、相手の位置へ瞬間移動してしまう)
            CustomRoleManager.OnCheckMurder(Player, target, target, target, true, Killpower: 3, deathReason: CustomDeathReason.Evaporation);
            if (OptionKillFlash.GetBool())
            {
                Player.KillFlash();
            }
            HasHit = true;
        }
    }
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        ResetState();
        Player.SyncSettings();
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true); SendRpc();
    }

    public override void OnStartMeeting()
    {
        ResetState();
        Player.SyncSettings();
        Facing?.Reset();
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        AURoleOptions.PhantomCooldown = Cooldown;
        Player.RpcResetAbilityCooldown();
    }

    // RPC の先頭 1 バイトで種類を見分ける (0: 状態, 1: ビームの向き)
    void SendRpc()
    {
        using var sender = CreateSender();
        sender.Writer.Write((byte)0);
        sender.Writer.Write(IsCharging);
        sender.Writer.Write(ShowBeamMark);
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
        bool oldCharging = IsCharging;
        bool oldBeamMark = ShowBeamMark;
        IsCharging = reader.ReadBoolean();
        ShowBeamMark = reader.ReadBoolean();
        // チャージ開始(または終了)でタイマーを戻す
        if (oldCharging != IsCharging) chargeTimer = 0f;
        if (oldCharging != IsCharging || oldBeamMark != ShowBeamMark)
            UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
    }

    public override bool GetTemporaryName(ref string name, ref bool NoMarker, bool isForMeeting, PlayerControl seer, PlayerControl seen = null)
    {
        seen ??= seer;
        if (!Player.IsAlive() || isForMeeting) return false;
        string myColor = "#" + ColorUtility.ToHtmlStringRGB(Palette.PlayerColors[Player.Data.DefaultOutfit.ColorId]);

        // チャージ中: 撃つ向きの側に大きな★を出す
        if (IsCharging && seen.PlayerId == Player.PlayerId)
        {
            bool fl = BeamFacingLeft;
            string bigStar = $"<size=800%><color={myColor}>★</color></size>";
            string blank = "　　　";
            name = "<line-height=1200%>\n" + (fl ? bigStar + blank : blank + bigStar) + "</line-height>";
            NoMarker = true; return true;
        }

        if (seen == seer && Is(seer) && !seer.IsModClient() && (IsCharging || ShowBeamMark))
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
        string beam = "<#00CFFF>━━━━━━━</color>";
        string blank = "<size=1200%>　</size>";
        string sB = fl ? star + blank : blank + star;
        string lB = fl ? beam + beam + sB : sB + beam + beam;
        string hugeBlank = "<alpha=#00>　　　　　　　　　　</alpha>";
        string ls = wider ? "<line-height=5300%>\n" : "<line-height=4300%>\n";
        string ss = "<size=5000%>", se = "</size></line-height>";
        name = fl
            ? ls + $"{ss}{lB}{se}{ss}{hugeBlank}{se}"
            : ls + $"{ss}{hugeBlank}{se}{ss}{lB}{se}";
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seen.PlayerId != seer.PlayerId || isForMeeting || !Player.IsAlive()) return "";
        if (!IsCharging) return $"{(isForHud ? "" : "<size=60%>")}<color=#ff0000>{GetString("HadouHoLowerText")}</color>";
        return $"{(isForHud ? "" : "<size=100%>")}<color=#ff0000>{string.Format(GetString("HadouHoCharging"), (ChargeTime - chargeTimer).ToString("F1"))}</color>";
    }

    /// <summary>ほかの人の画面の下にも、波動砲のチャージ残り秒数を出す</summary>
    public string GetLowerTextOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seen != seer || isForMeeting || !Player.IsAlive()) return "";
        if (IsCharging && seer.PlayerId != Player.PlayerId)
            return $"\n<size=100%><color=#ff0000>{string.Format(GetString("HadouHoCharging"), (int)(ChargeTime - chargeTimer))}</color></size>";
        return "";
    }

    public override string GetAbilityButtonText() => GetString("HadouHoAbility");

    /// <summary>はしごに乗ったら、チャージや発射を取りやめる</summary>
    public void CancelBeam()
    {
        IsCharging = false;
        ShowBeamMark = false;
        _prevCharging = false;
        _prevBeamMark = false;
        SetRoleTextHeight(false);
        Main.AllPlayerSpeed[Player.PlayerId] = PlayerSpeed;
        Player.MarkDirtySettings();
        if (!Player.IsAlive())
        {
            IsFiring = false;
            UtilsNotifyRoles.NotifyRoles(); SendRpc(); return;
        }
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true); SendRpc();
        var waittime = BeamTime + (ChargeTime - chargeTimer);
        _ = new LateTask(() => { IsFiring = false; }, waittime, "HadouHoCancel", true);
    }

    [HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.ClimbLadder))]
    class HadouHoLadderPatch
    {
        public static void Postfix(PlayerPhysics __instance)
        {
            if (!AmongUsClient.Instance.AmHost) return;
            if (__instance.myPlayer.GetRoleClass() is HadouHo hadouHo && (hadouHo.ShowBeamMark || hadouHo.IsCharging))
                hadouHo.CancelBeam();
        }
    }
}

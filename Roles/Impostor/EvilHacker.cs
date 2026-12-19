using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Hazel;

using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

/// <summary>
/// イビルハッカー（インポスター）
/// タスク中は常にアドミン情報（部屋ごとの人数）が自分の名前の下に表示され、1秒ごとに更新される。
/// 名前の書き換えはホストが行うため、Modを入れていない参加者でも見える。
/// Modを入れている場合は、画面下の情報欄に表示される。
/// 会議が始まると、その時点のアドミン情報がチャットでも届く。
/// 一番上には、誰もいなくても会議ボタンのある部屋を◎付きで出す。
/// クライアントMOD表示でModを入れている場合は文字を出さず、マップを開くとアドミンの人数表示が重なる(ClientModAdminMapPatch)。
/// </summary>
public sealed class EvilHacker : RoleBase, IImpostor, IKillFlashSeeable
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(EvilHacker),
            player => new EvilHacker(player),
            CustomRoles.EvilHacker,
            () => AmongUs.GameOptions.RoleTypes.Impostor,
            CustomRoleTypes.Impostor,
            3100,
            SetupOptionItems,
            "eh",
            OptionSort: (2, 0),
            from: From.TheOtherRoles
        );
    public EvilHacker(PlayerControl player)
    : base(
        RoleInfo,
        player
    )
    {
        canSeeDeadMark = OptionCanSeeDeadMark.GetBool();
        canSeeImpostorMark = OptionCanSeeImpostorMark.GetBool();
        canSeeKillFlash = OptionCanSeeKillFlash.GetBool();
        canSeeMurderRoom = OptionCanSeeMurderRoom.GetBool();

        CustomRoleManager.OnMurderPlayerOthers.Add(HandleMurderRoomNotify);
        instances.Add(this);
    }
    public override void OnDestroy()
    {
        instances.Remove(this);
    }

    private static OptionItem OptionCanSeeDeadMark;
    private static OptionItem OptionCanSeeImpostorMark;
    private static OptionItem OptionCanSeeKillFlash;
    private static OptionItem OptionCanSeeMurderRoom;
    private enum OptionName
    {
        EvilHackerCanSeeDeadMark,
        EvilHackerCanSeeImpostorMark,
        EvilHackerCanSeeKillFlash,
        EvilHackerCanSeeMurderRoom,
    }
    private static bool canSeeDeadMark;
    private static bool canSeeImpostorMark;
    private static bool canSeeKillFlash;
    private static bool canSeeMurderRoom;

    private static HashSet<EvilHacker> instances = new(1);

    private HashSet<MurderNotify> activeNotifies = new(2);

    /// <summary>名前の下に表示している常時アドミン情報</summary>
    private string liveAdminText = "";
    /// <summary>次に常時アドミン情報を更新する時刻</summary>
    private float nextLiveAdminUpdate;

    private static void SetupOptionItems()
    {
        OptionCanSeeDeadMark = BooleanOptionItem.Create(RoleInfo, 10, OptionName.EvilHackerCanSeeDeadMark, true, false);
        OptionCanSeeImpostorMark = BooleanOptionItem.Create(RoleInfo, 11, OptionName.EvilHackerCanSeeImpostorMark, true, false);
        OptionCanSeeKillFlash = BooleanOptionItem.Create(RoleInfo, 12, OptionName.EvilHackerCanSeeKillFlash, false, false);
        OptionCanSeeMurderRoom = BooleanOptionItem.Create(RoleInfo, 13, OptionName.EvilHackerCanSeeMurderRoom, false, false, OptionCanSeeKillFlash);
    }
    /// <summary>相方がキルした部屋を通知する設定がオンなら各プレイヤーに通知を行う</summary>
    private static void HandleMurderRoomNotify(MurderInfo info)
    {
        if (canSeeMurderRoom)
        {
            foreach (var evilHacker in instances)
            {
                evilHacker.OnMurderPlayer(info);
            }
        }
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        // 会議中は常時アドミンを消し、会議後すぐに作り直す
        liveAdminText = "";
        nextLiveAdminUpdate = 0f;

        if (AddOns.Common.Amnesia.CheckAbilityreturn(Player)) return;
        if (!Player.IsAlive())
        {
            return;
        }
        // 会議開始時点のアドミン情報を作り直して送る
        var entries = GetVisibleEntries(AdminProvider.CalculateAdmin(checkmeeting: true));
        var messagebuilder = new StringBuilder(512);
        foreach (var entry in entries)
        {
            messagebuilder.Append(FormatEntry(entry, compact: false)).Append('\n');
        }
        var message = messagebuilder.Length > 0 ? messagebuilder.ToString() : GetString("EvilHackerAdminEmpty");
        var title = Utils.ColorString(Color.green, GetString("LastAdminInfo"));

        _ = new LateTask(() =>
        {
            if (GameStates.IsInGame)
            {
                Utils.SendMessage(message, Player.PlayerId, title);
                MeetingHudPatch.StartPatch.meetingsends.Add((Player.PlayerId, message, title));
            }
        }, 4f, "EvilHacker Admin Message");
        return;
    }
    private void OnMurderPlayer(MurderInfo info)
    {
        // 生きてる間に相方のキルでキルフラが鳴った場合に通知を出す
        if (!Player.IsAlive() || !(CheckKillFlash(info) == true) || info.AttemptKiller == Player)
        {
            return;
        }
        RpcCreateMurderNotify(info.AttemptTarget.GetPlainShipRoom()?.RoomId ?? SystemTypes.Hallway);
    }
    private void RpcCreateMurderNotify(SystemTypes room)
    {
        CreateMurderNotify(room);
        if (AmongUsClient.Instance.AmHost)
        {
            using var sender = CreateSender();
            sender.Writer.Write((byte)room);
        }
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        CreateMurderNotify((SystemTypes)reader.ReadByte());
    }
    /// <summary>
    /// 名前の下にキル発生通知を出す
    /// </summary>
    /// <param name="room">キルが起きた部屋</param>
    private void CreateMurderNotify(SystemTypes room)
    {
        activeNotifies.Add(new()
        {
            CreatedAt = DateTime.Now,
            Room = room,
        });
        if (AmongUsClient.Instance.AmHost)
        {
            UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
        }
    }
    public override void OnFixedUpdate(PlayerControl player)
    {
        // 計算はホストと、Modを入れたイビルハッカー本人だけが行う
        if (!AmongUsClient.Instance.AmHost && Player != PlayerControl.LocalPlayer)
        {
            return;
        }
        if (GameStates.Intro || GameStates.CalledMeeting || GameStates.IsMeeting) return;

        UpdateLiveAdmin();

        if (activeNotifies.Count <= 0)
        {
            return;
        }
        // NotifyRolesを実行するかどうかのフラグ
        var doNotifyRoles = false;
        // 古い通知があれば削除
        foreach (var notify in activeNotifies.ToArray())
        {
            if (DateTime.Now - notify.CreatedAt > NotifyDuration)
            {
                activeNotifies.Remove(notify);
                doNotifyRoles = true;
            }
        }
        if (doNotifyRoles && AmongUsClient.Instance.AmHost)
        {
            UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
        }
    }
    /// <summary>
    /// 常時アドミン情報を0.25秒ごとに作り直し、変わっていれば名前を更新する
    /// </summary>
    private void UpdateLiveAdmin()
    {
        if (Time.time < nextLiveAdminUpdate) return;
        nextLiveAdminUpdate = Time.time + LiveAdminInterval;

        // クライアントMOD表示で MOD を入れているイビルハッカーは、文字ではなくマップのアドミン表示で見る(ClientModAdminMapPatch)
        var text = Player.IsAlive() && !AddOns.Common.Amnesia.CheckAbilityreturn(Player) && !Options.UseClientModUI(Player) ? BuildLiveAdminText() : "";
        if (text == liveAdminText) return;
        liveAdminText = text;

        // Modなしのイビルハッカーにはホストが名前を書き換えて届ける(Mod入りは自分の画面下に表示される)
        if (AmongUsClient.Instance.AmHost)
        {
            // 変わるたびに送るので、自分の名前だけを送り直して通信を軽くする
            UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
        }
    }
    /// <summary>名前の下に出す短いアドミン表示(3部屋ごとに改行)</summary>
    private static string BuildLiveAdminText()
    {
        // 通信妨害中でも見える(本物のアドミンとは違う、イビルハッカーの強み)
        var entries = GetVisibleEntries(AdminProvider.CalculateAdmin());
        if (entries.Count == 0)
        {
            return $"<#9aa4b5>{GetString("EvilHackerAdminEmpty")}</color>";
        }
        var builder = new StringBuilder("<#8cffff>");
        for (var i = 0; i < entries.Count; i++)
        {
            if (i > 0) builder.Append(i % 3 == 0 ? "\n" : "  ");
            builder.Append(FormatEntry(entries[i], compact: true));
        }
        builder.Append("</color>");
        return builder.ToString();
    }
    /// <summary>
    /// 先頭に会議ボタンのある部屋(誰もいなくても出す)、続けて誰かがいる部屋を人数の多い順に並べる
    /// </summary>
    private static List<AdminProvider.AdminEntry> GetVisibleEntries(SortedDictionary<SystemTypes, AdminProvider.AdminEntry> admins)
    {
        var buttonRoom = GetButtonRoom();
        var list = admins.Values
            .Where(entry => entry.TotalPlayers > 0 && entry.Room != buttonRoom)
            .OrderByDescending(entry => entry.TotalPlayers)
            .ThenBy(entry => (int)entry.Room)
            .ToList();
        if (buttonRoom is SystemTypes room && admins.TryGetValue(room, out var buttonEntry))
        {
            list.Insert(0, buttonEntry);
        }
        return list;
    }
    /// <summary>今のマップで会議ボタンがある部屋</summary>
    private static SystemTypes? GetButtonRoom()
        => (MapNames)Main.NormalOptions.MapId switch
        {
            MapNames.Skeld or MapNames.Dleks or MapNames.MiraHQ => SystemTypes.Cafeteria,
            MapNames.Polus => SystemTypes.Office,
            MapNames.Airship or MapNames.Fungle => SystemTypes.MeetingRoom,
            _ => null,
        };
    /// <summary>
    /// 1部屋分の表示を作る
    /// </summary>
    /// <param name="compact">trueなら名前の下用の短い表記、falseならチャット用の表記</param>
    private static string FormatEntry(AdminProvider.AdminEntry entry, bool compact)
    {
        var builder = new StringBuilder(32);
        // 会議ボタンのある部屋には先頭にボタンマークを付ける
        if (entry.Room == GetButtonRoom())
        {
            builder.Append(ButtonMark);
        }
        // インポスターがいるなら星マークを付ける
        if (canSeeImpostorMark && entry.NumImpostors > 0)
        {
            builder.Append(ImpostorMark);
        }
        // 部屋名と合計プレイヤー数を表記
        builder.Append(DestroyableSingleton<TranslationController>.Instance.GetString(entry.Room));
        builder.Append(compact ? "" : ": ");
        builder.Append(entry.TotalPlayers);
        // 死体があったら死体の数を書く
        if (canSeeDeadMark && entry.NumDeadBodies > 0)
        {
            builder.Append('(').Append(GetString("Deadbody"));
            builder.Append('×').Append(entry.NumDeadBodies).Append(')');
        }
        return builder.ToString();
    }
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        // クライアントMOD表示の MOD 入りの本人には文字のアドミンを出さない(マップで見る)
        if (isForMeeting || seer != Player || seen != Player || liveAdminText == "" || Options.UseClientModUI(seer))
        {
            return "";
        }
        return isForHud ? liveAdminText : $"<size=60%>{liveAdminText}</size>";
    }
    public override string GetSuffix(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (!canSeeMurderRoom || seer != Player || seen != Player || activeNotifies.Count <= 0)
        {
            return base.GetSuffix(seer, seen, isForMeeting);
        }
        var roomNames = activeNotifies.Select(notify => DestroyableSingleton<TranslationController>.Instance.GetString(notify.Room));
        return Utils.ColorString(Color.green, $"{GetString("MurderNotify")}: {string.Join(", ", roomNames)}");
    }
    public bool? CheckKillFlash(MurderInfo info) =>
        canSeeKillFlash && !info.IsSuicide && !info.IsAccident && info.AttemptKiller.IsTeammate(Player);

    public static readonly string ImpostorMark = "★".Color(Palette.ImpostorRed);
    /// <summary>会議ボタンのある部屋の印(赤い丸ボタン)</summary>
    public static readonly string ButtonMark = "◎".Color(Palette.ImpostorRed);
    /// <summary>常時アドミン情報を更新する間隔(秒)</summary>
    private const float LiveAdminInterval = 0.25f;
    /// <summary>相方がキルしたときに名前の下に通知を表示する長さ</summary>
    private static readonly TimeSpan NotifyDuration = TimeSpan.FromSeconds(10);

    public readonly struct MurderNotify
    {
        /// <summary>通知が作成された時間</summary>
        public DateTime CreatedAt { get; init; }
        /// <summary>キルが起きた部屋</summary>
        public SystemTypes Room { get; init; }
    }
}

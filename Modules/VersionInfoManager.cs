using System;
using System.Text.Json;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace TownOfHost.Modules;

[HarmonyPatch]
class VersionInfoManager
{
    public static Dictionary<string, VersionInfo> Versions { get; protected set; }
    public static VersionInfo version { get; protected set; }
    public static VersionInfo allversion { get; protected set; }
    public static bool isChecked = false;
    public static bool BlockVanillaSaver = false;
    private static bool IsSupported = true;
    private static ulong CustomFlags = 0;

    [HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start)), HarmonyPostfix, HarmonyPriority(Priority.Last)]
    public static void StartPostfix(MainMenuManager __instance)
    {
        if (__instance == null) return;

        if (version == null || allversion == null) return;

        string infoText = "";

        if (!version.HighestSupportedVersion.IsNullOrWhiteSpace()
        || !allversion.HighestSupportedVersion.IsNullOrWhiteSpace())
        {
            if (Version.TryParse(version.HighestSupportedVersion, out var highestSupported))
            {
                IsSupported = Version.Parse(Application.version) <= highestSupported;
                Logger.Info($"app: {Version.Parse(Application.version)} support: {highestSupported}", "ver");
            }
        }

        //オンライン無効化
        if (version.NotAvailableOnline is true
        || allversion.NotAvailableOnline is true)
        {
            infoText = Main.UseingJapanese ? "現在MODを導入してオンラインでプレイすることができません" : "Currently, you cannot Create Room with MODs installed.";

            __instance.PlayOnlineButton.gameObject.SetActive(false);
            __instance.playLocalButton.transform.SetLocalX(0);
        }
        if (version.Unavailable is true
        || allversion.Unavailable is true
        || !IsSupported || Options.LoadError)
        {
            infoText = Main.UseingJapanese ? "現在MODを導入してプレイすることができません" : "Currently, you cannot play with MODs installed.";

            __instance.PlayOnlineButton.gameObject.SetActive(false);
            __instance.playLocalButton.gameObject.SetActive(false);
            __instance.freePlayButton.gameObject.SetActive(false);
            __instance.howToPlayButton.transform.localPosition += new Vector3(-1, 0, 0);
        }
        if (!IsSupported) infoText += Main.UseingJapanese ? "\n・サポートされていません。" : "\n・UnSupport.";
        if (Options.LoadError) infoText += Main.UseingJapanese ? "\n・エラーが発生しています。" : "\n・LoadError.";
        if (version.BlockPublicRoom.HasValue
        || allversion.BlockPublicRoom.HasValue)
        {
            ModUpdater.BlockPublicRoom = version.BlockPublicRoom.Value || allversion.BlockPublicRoom.Value;
        }
        if (version.BlockVanillaSaver.HasValue
        || allversion.BlockVanillaSaver.HasValue)
        {
            BlockVanillaSaver = version.BlockVanillaSaver.Value || allversion.BlockVanillaSaver.Value;
        }

        if (!version.AnnounceText.IsNullOrWhiteSpace())//allversion使用不可
        {
            var announceText = new GameObject("ModAnnounceText").AddComponent<TextMeshPro>();

            announceText.transform.SetParent(CredentialsPatch.TohkLogo.transform);
            announceText.transform.localPosition = new(0f, 1f, 0f);
            announceText.fontSize =
            announceText.fontSizeMax =
            announceText.fontSizeMin = 3;
            announceText.color = Color.white;
            announceText.alignment = TextAlignmentOptions.Center;
            announceText.gameObject.SetActive(true);

            announceText.text = version.AnnounceText;
        }

        var text = new GameObject("ModInfoText").AddComponent<TextMeshPro>();

        text.transform.SetParent(__instance.gameModeButtons.transform);
        text.transform.localPosition = new(6.8f, 0, 0);
        text.fontSize =
        text.fontSizeMax =
        text.fontSizeMin = 2;
        text.color = Color.red;
        text.text = infoText;
        text.gameObject.SetActive(true);

        if (isChecked && !IsSupported)
        {
            __instance.StartCoroutine(UpdateText(text).WrapToIl2Cpp());
        }

        if (version.CustomFlags != null)//allversion不可
        {
            ulong bits = 0;
            foreach (var kv in version.CustomFlags)
            {
                if (kv.Value && kv.Key >= 0 && kv.Key < 64)
                    bits |= 1UL << kv.Key;
            }
            CustomFlags = bits;
        }
    }

    private static IEnumerator UpdateText(TextMeshPro infoText)
    {
        var baseText = $"\n\n\n{(Main.UseingJapanese ? "このAmongUsのバージョンには対応してないよ!!\nアップデートしてね!!" : "This version of Among Us isn't supported!!\nPlease update!!")}";
        baseText += "\n                                                                                    <size=4><#ffffff>hite>";
        string[] omake =
        [
        "（´・ω・｀）",
        "  ?(･ω･`｡)",
        "  (´-ω- `)",
        " zzz(-_- )",
        ];

        foreach (var text in omake)
        {
            infoText.text = $"{baseText}{text}";
            yield return new WaitForSeconds(300f);
        }
    }

    // public static void SendBugInfo(int? index = null, byte sendTo = byte.MaxValue)//allversion不可
    //     //バグ一覧がまだない
    //     //idが入力されていない or idが無効

    /// <summary>カスタムなフラグを取得 </summary> <param name="id">0から63まで</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static bool GetCustomFlag(int id) => ((CustomFlags >> id) & 1UL) != 0;

    public class VersionInfo
    {
        public bool? BlockPublicRoom { get; set; }
        public bool? Unavailable { get; set; }
        public bool? NotAvailableOnline { get; set; }
        public string AnnounceText { get; set; }
        public string HighestSupportedVersion { get; set; }
        public bool DisableRoomJoin { get; set; }
        public bool DisableMM { get; set; }
        public bool? BlockVanillaSaver { get; set; }

        public List<EventData> Events { get; set; }
        public Dictionary<int, bool> CustomFlags { get; set; } //intは0から63まで

        public class EventData
        {
            public int RoleId { get; set; }
            public EventPeriod Period { get; set; }
            public class EventPeriod
            {
                public int Month { get; set; }
                public int StartDay { get; set; }
                public int EndDay { get; set; }
                public bool IsActive => DateTime.Now.Month == this.Month
                                && DateTime.Now.Day >= this.StartDay
                                && DateTime.Now.Day <= this.EndDay;
            }
        }
    }
}

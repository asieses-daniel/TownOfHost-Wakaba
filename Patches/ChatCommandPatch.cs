using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using Hazel;
using HarmonyLib;
using Assets.CoreScripts;

using TownOfHost.Modules.ChatManager;
using static TownOfHost.Utils;
using static TownOfHost.UtilsRoleText;
using static TownOfHost.UtilsRoleInfo;
using static TownOfHost.Translator;
using TownOfHost.Patches;
using TownOfHost.Roles.AddOns.Common;

namespace TownOfHost
{
    [HarmonyPatch(typeof(ChatController), nameof(ChatController.SendChat))]
    class ChatCommands
    {
        public static List<string> ChatHistory = new();
        public static bool Prefix(ChatController __instance)
        {
            __instance.timeSinceLastMessage = 3f;
            if (ChatManager.IsForceSend) return false;

            // クイックチャットなら横流し
            if (__instance.quickChatField.Visible) return true;

            // 入力欄に何も書かれてなければブロック
            if (__instance.freeChatField.textArea.text == "")
            {
                return false;
            }
            if (UrlFinder.TryFindUrl(__instance.freeChatField.textArea.text.ToCharArray(), out int _, out int _))
            {
                __instance.AddChatWarning(DestroyableSingleton<TranslationController>.Instance.GetString(StringNames.FreeChatLinkWarning));
                __instance.timeSinceLastMessage = 3f;
                __instance.freeChatField.textArea.Clear();
                return false;
            }
            var text = __instance.freeChatField.textArea.text;
            // TOHW: ゲーム内コマンドは使えない(「/」で始まる文は送らない)
            if (text.StartsWith("/"))
            {
                __instance.AddChatWarning(GetString("Error.CommandDisabled"));
                __instance.freeChatField.textArea.Clear();
                return false;
            }
            // TOHW: ホストがゲッサーの番号を入力したときは送信しない
            if (AmongUsClient.Instance.AmHost && GuessManager.OnChat(PlayerControl.LocalPlayer, text))
            {
                __instance.freeChatField.textArea.Clear();
                return false;
            }
            if (ChatHistory.Count == 0 || ChatHistory[^1] != text) ChatHistory.Add(text);
            ChatControllerUpdatePatch.CurrentHistorySelection = ChatHistory.Count;
            Logger.Info(text, "SendChat");
            ChatManager.SendMessage(PlayerControl.LocalPlayer, text);

            if (ChatControllerUpdatePatch.IsQuickChatOnly)
            {
                __instance.freeChatField.textArea.Clear();
                return false;
            }
            if (AmongUsClient.Instance.AmHost && GameStates.IsLobby)
            {
                SendChat(text);
                __instance.freeChatField.textArea.Clear();
                return false;
            }
            return true;
        }
        #region  OnReceiveChat
        public static void OnReceiveChat(PlayerControl player, string text, out bool canceled, bool Isclient = false)
        {
            canceled = false;
            if (!AmongUsClient.Instance.AmHost)
            {
                if (text.StartsWith("/cmd"))
                {
                    canceled = true;
                }
                return;
            }
            // TOHW: Mod ありの人のチャットも、ほかの人と同じく SendChat で届く(Mod ありの人専用の受け口はない)ので、ここで分けない

            if (text.IsSystemMessage() || player.Data.PlayerName.IsSystemMessage()) return;//システムメッセージなら処理しない
            // TOHW: ゲッサーの番号の入力
            if (GuessManager.OnChat(player, text))
            {
                canceled = true;
                return;
            }
            // ホスト以外の発言 (PlayerId 0 がホストとは限らない)
            if (player.OwnerId != AmongUsClient.Instance.HostId)
            {
                ChatManager.SendMessage(player, text);
            }

            // TOHW: ゲーム内コマンドは使えない
            if (text.StartsWith("/"))
            {
                if (text.StartsWith("/cmd")) canceled = true;
                SendMessage(GetString("Error.CommandDisabled"), player.PlayerId);
                return;
            }
        }
    }
    #endregion
    [HarmonyPatch(typeof(ChatController), nameof(ChatController.Update))]
    class ChatUpdatePatch
    {
        public static bool DoBlockChat = false;
        public static bool BlockSendName = false;
        public static void Postfix(ChatController __instance)
        {
            var timer = Main.MessageWait.Value < 0.2f && Utils.IsRestriction() ? 0.2f : Main.MessageWait.Value;
            if (!AmongUsClient.Instance.AmHost || Main.MessagesToSend.Count < 1 || ((Main.MessagesToSend[0].Item2 == byte.MaxValue) && timer > __instance.timeSinceLastMessage)) return;
            if (DoBlockChat) return;
            if (50 <= Main.MegCount) return;

            if (GameStates.IsLobby) ChatManager.SendmessageInLobby(__instance);
            else ChatManager.SendMessageInGame(__instance);
        }
    }
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSendChat))]
    class RpcSendChatPatch
    {
        public static bool Prefix(PlayerControl __instance, string chatText, ref bool __result)
        {
            if (string.IsNullOrWhiteSpace(chatText))
            {
                __result = false;
                return false;
            }
            int return_count = PlayerControl.LocalPlayer.name.Count(x => x == '\n');
            chatText = new StringBuilder(chatText).Insert(0, "\n", return_count).ToString();
            if (AmongUsClient.Instance.AmClient && DestroyableSingleton<HudManager>.Instance)
                DestroyableSingleton<HudManager>.Instance.Chat.AddChat(__instance, chatText);
            if (chatText.Contains("who", StringComparison.OrdinalIgnoreCase))
                DestroyableSingleton<UnityTelemetry>.Instance.SendWho();
            MessageWriter messageWriter = AmongUsClient.Instance.StartRpcImmediately(__instance.NetId, (byte)RpcCalls.SendChat, SendOption.None);
            messageWriter.Write(chatText);
            AmongUsClient.Instance.FinishRpcImmediately(messageWriter);
            __result = true;
            return false;
        }
    }
}

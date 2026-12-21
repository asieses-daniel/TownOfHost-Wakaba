using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using LogLevel = BepInEx.Logging.LogLevel;
using TownOfHost.Modules;

namespace TownOfHost
{
    class Webhook
    {
        public static void Send(string text)
        {
            if (Main.IsAndroid()) return;
            ClientOptionsManager.CheckOptions();
            if (ClientOptionsManager.WebhookUrl == "none" || !Main.UseWebHook.Value) return;
            HttpClient httpClient = new();
            Dictionary<string, string> strs = new()
            {
                { "content", text },
            };
            try
            {
                TaskAwaiter<HttpResponseMessage> awaiter = httpClient.PostAsync(
                    ClientOptionsManager.WebhookUrl, new FormUrlEncodedContent(strs)).GetAwaiter();
                awaiter.GetResult();
            }
            catch
            {
                Logger.Warn("WebHookの送信に失敗", nameof(Webhook));
            }
        }
        /// <summary>TOHW: 文字と、添付ファイル(文字のファイル)を 1 つのメッセージで送る</summary>
        public static void SendWithFile(string text, string fileName, string fileText)
        {
            if (Main.IsAndroid()) return;
            ClientOptionsManager.CheckOptions();
            if (ClientOptionsManager.WebhookUrl == "none" || !Main.UseWebHook.Value) return;
            try
            {
                HttpClient httpClient = new();
                using MultipartFormDataContent content = new();
                content.Add(new StringContent(text, System.Text.Encoding.UTF8), "content");
                var file = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(fileText));
                file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                content.Add(file, "file", fileName);
                httpClient.PostAsync(ClientOptionsManager.WebhookUrl, content).GetAwaiter().GetResult();
            }
            catch (Exception e)
            {
                Logger.Warn($"WebHookの送信に失敗: {e.Message}", nameof(Webhook));
            }
        }
        //参考元→https://github.com/Dolly1016/Nebula-Public/
        public static void SendResult(byte[] pngImage)
        {
            if (Main.IsAndroid()) return;
            ClientOptionsManager.CheckOptions();
            if (ClientOptionsManager.WebhookUrl == "none" || !Main.UseWebHook.Value) return;
            try
            {
                HttpClient httpClient = new();
                using MultipartFormDataContent content = new();
                content.Add(new ByteArrayContent(pngImage), "file", "image.png");
                var awaiter = httpClient.PostAsync(ClientOptionsManager.WebhookUrl, content).GetAwaiter();
                awaiter.GetResult();
                return;
            }
            catch (Exception e)
            {
                Logger.Info($"{e}", "SendResult");
            }
        }
    }

    class Alert
    {
    }

    class Logger
    {
        public static bool isEnable;
        public static List<string> disableList = new();
        public static List<string> sendToGameList = new();
        public static bool isDetail = false;
        public static bool isAlsoInGame = false;
        public static void Enable() => isEnable = true;
        public static void Disable() => isEnable = false;
        public static void Enable(string tag, bool toGame = false)
        {
            disableList.Remove(tag);
            if (toGame && !sendToGameList.Contains(tag)) sendToGameList.Add(tag);
            else sendToGameList.Remove(tag);
        }
        public static void Disable(string tag) { if (!disableList.Contains(tag)) disableList.Add(tag); }
        public static void seeingame(string text, bool isAlways = false)
        {
            if (!isEnable) return;
            if (DestroyableSingleton<HudManager>._instance) DestroyableSingleton<HudManager>.Instance.Notifier.AddDisconnectMessage(text);
        }
        private static void SendToFile(string text, LogLevel level = LogLevel.Info, string tag = "", bool escapeCRLF = true, int lineNumber = 0, string fileName = "")
        {
            if (!isEnable || disableList.Contains(tag)) return;
            var logger = Main.Logger;
            string t = DateTime.Now.ToString("HH:mm:ss:ff");
            if (sendToGameList.Contains(tag) || isAlsoInGame) seeingame($"[{tag}]{text}");
            if (escapeCRLF)
                text = text.Replace("\r", "\\r").Replace("\n", "\\n");
            string log_text = $"[{t}][{tag}]{text}";
            if (isDetail && DebugModeManager.AmDebugger)
            {
                StackFrame stack = new(2);
                string className = stack.GetMethod().ReflectedType.Name;
                string memberName = stack.GetMethod().Name;
                log_text = $"[{t}][{className}.{memberName}({Path.GetFileName(fileName)}:{lineNumber})][{tag}]{text}";
            }
            switch (level)
            {
                case LogLevel.Info:
                    logger.LogInfo(log_text);
                    break;
                case LogLevel.Warning:
                    logger.LogWarning(log_text);
                    break;
                case LogLevel.Error:
                    logger.LogError(log_text);
                    break;
                case LogLevel.Fatal:
                    logger.LogFatal(log_text);
                    break;
                case LogLevel.Message:
                    logger.LogMessage(log_text);
                    break;
                default:
                    logger.LogWarning("Error:Invalid LogLevel");
                    logger.LogInfo(log_text);
                    break;
            }
        }
        public static void Info(string text, string tag, bool escapeCRLF = true, [CallerLineNumber] int lineNumber = 0, [CallerFilePath] string fileName = "") =>
            SendToFile(text, LogLevel.Info, tag, escapeCRLF, lineNumber, fileName);
        public static void Warn(string text, string tag, bool escapeCRLF = true, [CallerLineNumber] int lineNumber = 0, [CallerFilePath] string fileName = "") =>
            SendToFile(text, LogLevel.Warning, tag, escapeCRLF, lineNumber, fileName);
        public static void Error(string text, string tag, bool escapeCRLF = false, [CallerLineNumber] int lineNumber = 0, [CallerFilePath] string fileName = "") =>
            SendToFile(text, LogLevel.Error, tag, escapeCRLF, lineNumber, fileName);
        public static void Fatal(string text, string tag, bool escapeCRLF = true, [CallerLineNumber] int lineNumber = 0, [CallerFilePath] string fileName = "") =>
            SendToFile(text, LogLevel.Fatal, tag, escapeCRLF, lineNumber, fileName);
        public static void Msg(string text, string tag, bool escapeCRLF = true, [CallerLineNumber] int lineNumber = 0, [CallerFilePath] string fileName = "") =>
            SendToFile(text, LogLevel.Message, tag, escapeCRLF, lineNumber, fileName);
        public static void Exception(Exception ex, string tag, [CallerLineNumber] int lineNumber = 0, [CallerFilePath] string fileName = "") =>
            SendToFile(ex.ToString(), LogLevel.Error, tag, false, lineNumber, fileName);

        public static void CurrentMethod([CallerLineNumber] int lineNumber = 0, [CallerFilePath] string fileName = "")
        {
            StackFrame stack = new(1);
            Logger.Msg($"\"{stack.GetMethod().ReflectedType.Name}.{stack.GetMethod().Name}\" Called in \"{Path.GetFileName(fileName)}({lineNumber})\"", "Method");
        }

        public static LogHandler Handler(string tag, bool escapeCRLF = true)
            => new(tag, escapeCRLF);
    }
}
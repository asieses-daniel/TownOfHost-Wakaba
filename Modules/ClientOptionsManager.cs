using System;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;

using TownOfHost.Attributes;

namespace TownOfHost
{
    public static class ClientOptionsManager
    {
        private static readonly string OPTIONS_FILE_PATH = Main.BaseDirectory + "/options.txt";
        /// <summary>わかば村: 配役設定(YouTube の概要欄用)の送信先の行</summary>
        private const string SettingsWebhookUrlLines = "// Role settings webhook (Wakaba) / 配役設定の送信先 default:none\nSettingsWebHookUrl:none\n";
        private static readonly string DEFAULT = "//default:none\nWebHookUrl:none\n" + SettingsWebhookUrlLines + "//default:50080\nYomiagePort:50080\n\n// Don't Change The Value. / この値を変更しないでください。\nverison:1";
        private static readonly int Version = 1;
        public static string WebhookUrl = "none";
        /// <summary>わかば村: 配役設定の送信先 URL</summary>
        public static string SettingsWebhookUrl = "none";
        public static string YomiagePort = "50080";
        [PluginModuleInitializer]
        public static void Init()
        {
            CreateIfNotExists();
            // わかば村: 起動時に読んで、配役設定の送信先の行がなければ足しておく
            try
            {
                CheckOptions();
            }
            catch (Exception ex)
            {
                Logger.Exception(ex, "OptionsManager");
            }
        }

        public static void CreateIfNotExists()
        {
            if (!File.Exists(OPTIONS_FILE_PATH))
            {
                try
                {
                    if (!Directory.Exists(Main.BaseDirectory)) Directory.CreateDirectory(Main.BaseDirectory);
                    if (File.Exists(Main.BaseDirectory + "/options.txt"))
                    {
                        File.Move(Main.BaseDirectory + "/options.txt", OPTIONS_FILE_PATH);
                    }
                    else
                    {
                        Logger.Info("Among Us.exeと同じフォルダにoptions.txtが見つかりませんでした。新規作成します。", "OptionsManager");
                        File.WriteAllText(OPTIONS_FILE_PATH, DEFAULT);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Exception(ex, "OptionsManager");
                }
            }
        }

        public static void CheckOptions()
        {
            CheckVersion();
            var hasSettingsWebhookUrl = false;
            string[] tmp = Array.Empty<string>();

            foreach (var text in File.ReadAllLines(OPTIONS_FILE_PATH, Encoding.GetEncoding("UTF-8")))
            {
                tmp = text.Split(":");
                if (tmp.Length > 1 && tmp[1] != "")
                {
                    if (tmp[0].ToLower() == "webhookurl")
                    {
                        var none = tmp.Skip(1).Join(delimiter: ":").ToLower() == "none";
                        WebhookUrl = none ? "none" : tmp.Skip(1).Join(delimiter: ":");
                    }
                    // わかば村: 配役設定の送信先(試合の結果などを送る WebHookUrl とは別)
                    if (tmp[0].ToLower() == "settingswebhookurl")
                    {
                        hasSettingsWebhookUrl = true;
                        var none = tmp.Skip(1).Join(delimiter: ":").ToLower() == "none";
                        SettingsWebhookUrl = none ? "none" : tmp.Skip(1).Join(delimiter: ":");
                    }
                    if (tmp[0].ToLower() == "yomiageport") YomiagePort = tmp.Skip(1).Join(delimiter: ":");
                }
            }

            // わかば村: 前に作った options.txt には配役設定の送信先の行がないので、足しておく(書いてある URL は消さない)
            if (!hasSettingsWebhookUrl)
            {
                SettingsWebhookUrl = "none";
                try
                {
                    File.AppendAllText(OPTIONS_FILE_PATH, "\n" + SettingsWebhookUrlLines, Encoding.GetEncoding("UTF-8"));
                }
                catch (Exception ex)
                {
                    Logger.Exception(ex, "OptionsManager");
                }
            }
        }
        public static void CheckVersion(StreamReader sr = null)
        {
            if (sr == null)
            {
                if (!File.Exists(OPTIONS_FILE_PATH))
                {
                    CreateIfNotExists();
                    return; //options.textがなかったらチェックしない
                }
                sr = new(OPTIONS_FILE_PATH, Encoding.GetEncoding("UTF-8"));
            }
            string text;
            string[] tmp = Array.Empty<string>();

            while ((text = sr.ReadLine()) != null)
            {
                tmp = text.Split(":");
                if (tmp.Length > 1 && tmp[1] != "")
                {
                    if (tmp[0].ToLower() == "verison")
                    {
                        if (tmp.Skip(1).Join(delimiter: ":") == $"{Version}")
                        {
                            // わかば村: 閉じないと、このあと options.txt に書き足せない
                            sr.Close();
                            return;
                        }
                        sr.Close();
                        Logger.Info("バージョンが違うからデフォ値で上書きするのだ！", "OptionsManager");
                        try
                        {
                            File.WriteAllText(OPTIONS_FILE_PATH, DEFAULT);
                        }
                        catch (Exception ex)
                        {
                            Logger.Exception(ex, "OptionsManager");
                        }
                        return;

                    }
                }
            }
            sr.Close();
            Logger.Info("バージョン情報ないなら帰れにゃ ﾊﾞｲﾊﾞｲ\\(^^)", "OptionsManager");
            try
            {
                File.WriteAllText(OPTIONS_FILE_PATH, DEFAULT);
            }
            catch (Exception ex)
            {
                Logger.Exception(ex, "OptionsManager");
            }
        }
    }
}

using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;

using TownOfHost.Modules.ChatManager;

namespace TownOfHost;

class Yomiage
// Memo
// 棒読みちゃんを起動していない時に
// 読み上げをONにしてチャットを送信すると
// クラッシュする。
{
    public static Dictionary<int, string> YomiageS = new();

    public static async Task Send(int color, string text = "")
    {
        if (Main.IsAndroid()) return;
        var te = text;
        text = text.RemoveHtmlTags();//Html消す
        if (ChatManager.CommandCheck(text)) return;// /から始まってるならスルー
        if (text != te) return;//htmlタグが入ってる場合は発言じゃないのでスルー
                               // HttpClientを作成
        using var httpClient = new HttpClient();
        try
        {
            ClientOptionsManager.CheckOptions();
            string url = $"http://localhost:{ClientOptionsManager.YomiagePort}/";
            if (YomiageS.ContainsKey(color))
            {
                string[] args = YomiageS[color].Split(' ');
                string y1 = args[0];
                string y2 = args[1];
                string y3 = args[2];
                string y4 = args[3];
                HttpResponseMessage response = await httpClient.GetAsync(url + "talk?text=" + text + "&voice=" + y1 + "&volume=" + y2 + "&speed=" + y3 + "&tone=" + y4);
            }
            else
            {
                HttpResponseMessage response = await httpClient.GetAsync(url + "talk?text=" + text);
            }
        }
        catch (HttpRequestException e)
        {
            // エラーが発生した場合はエラーメッセージを表示
            Logger.Info($"Error: {e.Message}", "yomiage");
            Logger.seeingame("エラーが発生したため、読み上げが無効になりました");
            Main.UseYomiage.Value = false;
        }
    }
}
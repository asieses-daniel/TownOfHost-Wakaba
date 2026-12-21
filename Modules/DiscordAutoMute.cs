using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;

using TownOfHost.Roles.Core;

namespace TownOfHost.Modules;

/// <summary>
/// TOHW: Among Us の生死と会議の状態に合わせて、Discord のサーバーミュート・スピーカーミュートを切り替える。[ホストのみ]<br/>
/// <br/>
/// ・タスク中: 生きている人はミュート+スピーカーミュート、死んだ人は話せる(死者どうしで会話)<br/>
/// ・会議中: 生きている人は話せる、死んだ人はミュート(聞くだけ)<br/>
/// ・ロビー・ゲーム終了後: 全員解除<br/>
/// <br/>
/// 紐づけは、設定画面の Discord パネルで行う。「更新」を押すと Discord のボイスチャンネルにいる人の一覧を取り、
/// ロビーにいる人と名前(サーバーのニックネーム・表示名・ユーザー名)が同じ人は自動で紐づける。
/// 一致しない人はパネルで手動で紐づける。紐づけは部屋にいる間残る。<br/>
/// Bot のトークンなどは TOH_WAKABA_DATA/DiscordAutoMute.json に置く(git の管理外。パネルのボタンから開ける)。<br/>
/// Discord とのやりとりは別のスレッドで行い、ゲームを止めない。
/// </summary>
public static class DiscordAutoMute
{
    const string ApiBase = "https://discord.com/api/v10";
    const string GatewayUrl = "wss://gateway.discord.gg/?v=10&encoding=json";
    const string LogTag = "DiscordAutoMute";

    public static string ConfigPath => Path.Combine(Main.BaseDirectory, "DiscordAutoMute.json");

    class Config
    {
        public string BotToken { get; set; } = "";
        /// <summary>2 個目以降の Bot のトークン(増やすと、ミュートを切り替える人を Bot ごとに分けて同時に送る)</summary>
        public List<string> BotTokens { get; set; } = new();
        public string GuildId { get; set; } = "";
        public string VoiceChannelId { get; set; } = "";
        /// <summary>使う Bot のトークン(BotToken と BotTokens をまとめたもの。1 個目で VC の一覧を取る)</summary>
        [JsonIgnore] public List<string> Tokens { get; set; } = new();
    }

    /// <summary>ボイスチャンネルにいる人</summary>
    public sealed class VcMember
    {
        public string Id;
        public string DisplayName;
        public HashSet<string> Names = new();
    }
    /// <summary>Among Us の人と Discord の人の紐づけ</summary>
    public sealed class Link
    {
        public string UserId;
        public string DisplayName;
        /// <summary>紐づけたときの Among Us の名前</summary>
        public string PlayerName;
        public bool Auto;
    }

    static readonly HttpClient httpClient = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>最後に「更新」したときの、ボイスチャンネルにいる人</summary>
    public static IReadOnlyList<VcMember> VcMembers => vcMembers;
    static List<VcMember> vcMembers = new();
    public static DateTime? LastRefresh { get; private set; }
    public static bool Refreshing { get; private set; }
    /// <summary>パネルを作り直すきっかけ(一覧や紐づけが変わるたびに増える)</summary>
    public static int Version { get; private set; }

    /// <summary>PlayerId → 紐づけ(ホストのメインスレッドだけで触る)</summary>
    public static readonly Dictionary<byte, Link> Links = new();
    /// <summary>
    /// 紐づけの本体。接続ごとの番号(ClientId)で覚える。<br/>
    /// PlayerId は試合のあとロビーに戻ったときに振り直されることがあるので、紐づけには使わない。
    /// Links は、今の PlayerId から引けるように毎回作り直す表
    /// </summary>
    static readonly Dictionary<int, Link> linksByClient = new();

    /// <summary>その人の接続ごとの番号。分からなければ null</summary>
    static int? ClientOf(byte playerId)
    {
        var pc = PlayerCatch.GetPlayerById(playerId);
        if (pc == null || pc.isDummy) return null;
        var client = pc.GetClient();
        return client?.Id;
    }

    /// <summary>今の PlayerId → 紐づけ の表(Links)を作り直す。変わったら Version を上げる</summary>
    static void RebuildLinks()
    {
        var next = new Dictionary<byte, Link>();
        if (linksByClient.Count > 0)
        {
            foreach (var pc in PlayerCatch.AllPlayerControls)
            {
                if (pc == null || pc.isDummy || pc.Data == null || pc.Data.Disconnected) continue;
                var client = pc.GetClient();
                if (client != null && linksByClient.TryGetValue(client.Id, out var link)) next[pc.PlayerId] = link;
            }
        }
        var changed = next.Count != Links.Count || next.Any(kv => !Links.TryGetValue(kv.Key, out var l) || l != kv.Value);
        if (!changed) return;
        Links.Clear();
        foreach (var (id, link) in next) Links[id] = link;
        Version++;
    }
    /// <summary>ロビーにいたときの Among Us の名前(ゲーム中は色の名前などに変わることがあるため)</summary>
    static readonly Dictionary<byte, string> lobbyNames = new();

    /// <summary>Discord のユーザー ID → 望む状態 (mute, deaf)</summary>
    static readonly ConcurrentDictionary<string, (bool mute, bool deaf)> desired = new();
    /// <summary>Discord のユーザー ID → 最後に反映した状態</summary>
    static readonly ConcurrentDictionary<string, (bool mute, bool deaf)> applied = new();
    /// <summary>別のスレッドから、メインスレッドでしてほしいこと</summary>
    static readonly ConcurrentQueue<Action> mainThread = new();

    static Config config;
    static bool warnedNoLinks;
    /// <summary>
    /// Discord で「死んだ人」として扱う人。会議に入ったときに確定する。<br/>
    /// タスク中にキルされた人・追放画面で道連れにされた人は、次の会議までは生きている人と同じ扱い(ミュート+スピーカーミュート)
    /// </summary>
    static readonly HashSet<byte> treatedDead = new();
    /// <summary>今の追放画面で追放された人(タスクに戻ったら死んだ扱いにする)</summary>
    static byte? pendingExiled;
    static float timer;

    /// <summary>設定画面のボタンから呼ぶ。ファイルがなければひな形を作り、メモ帳で開く</summary>
    public static void OpenConfigFile()
    {
        if (Main.IsAndroid()) return;
        try
        {
            if (!File.Exists(ConfigPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
                var template = JsonSerializer.Serialize(new Config(), new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(ConfigPath, template, new UTF8Encoding(false));
            }
            Process.Start("notepad.exe", $"\"{ConfigPath}\"");
        }
        catch (Exception ex)
        {
            Logger.Exception(ex, LogTag);
        }
    }

    static Config LoadConfig()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return null;
            var c = JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigPath));
            if (c == null || string.IsNullOrWhiteSpace(c.GuildId)) return null;
            c.Tokens = new[] { c.BotToken }.Concat(c.BotTokens ?? new())
                .Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()).Distinct().ToList();
            if (c.Tokens.Count == 0) return null;
            c.GuildId = c.GuildId.Trim();
            c.VoiceChannelId = (c.VoiceChannelId ?? "").Trim();
            return c;
        }
        catch (Exception ex)
        {
            Logger.Exception(ex, LogTag);
            return null;
        }
    }

    static bool Enabled => Options.DiscordAutoMute?.GetBool() == true;

    /// <summary>毎フレーム呼ばれる(0.2 秒ごとに状態を見る)</summary>
    [HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate))]
    static class UpdatePatch
    {
        public static void Postfix()
        {
            try
            {
                while (mainThread.TryDequeue(out var action)) action();
                PresetMenu.UpdateDiscordPanel();

                timer -= UnityEngine.Time.deltaTime;
                if (timer > 0f) return;
                timer = 0.1f;
                if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
                Tick();
            }
            catch (Exception ex)
            {
                Logger.Exception(ex, LogTag);
            }
        }
    }

    static void Tick()
    {
        if (GameStates.IsNotJoined)
        {
            // 部屋を出たら、紐づけを忘れて全員のミュートを解除する
            linksByClient.Clear();
            if (Links.Count > 0) { Links.Clear(); Version++; }
            lobbyNames.Clear();
            UnmuteAll();
            return;
        }

        RebuildLinks();
        bool inGame = GameStates.IsInGame && !GameStates.IsLobby;
        if (!inGame)
        {
            if (GameStates.IsLobby) UpdateLobby();
            warnedNoLinks = false;
            treatedDead.Clear();
            pendingExiled = null;
            UnmuteAll();
            return;
        }

        bool exiling = ExileController.Instance != null;
        bool meeting = GameStates.IsMeeting && !exiling;
        UpdateTreatedDead(meeting, exiling);

        if (!Enabled)
        {
            UnmuteAll();
            return;
        }
        if (Links.Count == 0)
        {
            if (!warnedNoLinks) Logger.seeingame(Translator.GetString("DiscordAutoMuteNoLinks"));
            warnedNoLinks = true;
            return;
        }
        if (config == null)
        {
            config = LoadConfig();
            UpdateBots(config);
        }
        if (config == null) return;

        foreach (var (playerId, link) in Links)
        {
            var pc = PlayerCatch.GetPlayerById(playerId);
            bool dead = treatedDead.Contains(playerId);
            (bool mute, bool deaf) state;
            if (pc == null || pc.Data == null || pc.Data.Disconnected) state = (false, false);
            // 会議中・追放画面: 生きている人は話せる、死んだ人はミュート(聞くだけ)
            else if (meeting || exiling) state = dead ? (true, false) : (false, false);
            // タスク中: 生きている人はミュート+スピーカーミュート、死んだ人は話せる
            else state = dead ? (false, false) : (true, true);
            SetDesired(link.UserId, state);
        }
    }

    /// <summary>
    /// 死んだ扱いの人を更新する。<br/>
    /// ・会議中: その時点で死んでいる人を死んだ扱いにする(タスク中のキル・会議中のキル)<br/>
    /// ・追放画面: 追放された人を覚えておき、タスクに戻ったら死んだ扱いにする。
    ///   道連れなどで追放画面中に死んだ人は、次の会議までは死んだ扱いにしない
    /// </summary>
    static void UpdateTreatedDead(bool meeting, bool exiling)
    {
        if (meeting)
        {
            // 会議のあとで死ぬ人(道連れなど)は、まだ死んだ扱いにしない
            foreach (var pc in PlayerCatch.AllPlayerControls)
                if (pc != null && !pc.IsAlive() && !Main.AfterMeetingDeathPlayers.ContainsKey(pc.PlayerId))
                    treatedDead.Add(pc.PlayerId);
            return;
        }
        if (exiling)
        {
            var exiled = AntiBlackout.OverrideExiledPlayer()
                ? ExileControllerWrapUpPatch.AntiBlackout_LastExiled
                : ExileController.Instance.initData?.networkedPlayer;
            if (exiled != null) pendingExiled = exiled.PlayerId;
            return;
        }
        if (pendingExiled is { } id)
        {
            treatedDead.Add(id);
            pendingExiled = null;
        }
    }

    /// <summary>ロビーにいる人の名前を覚え、抜けた人・入れ替わった人の紐づけを外す</summary>
    static void UpdateLobby()
    {
        var present = new HashSet<byte>();
        foreach (var pc in PlayerCatch.AllPlayerControls)
        {
            if (pc?.Data == null || pc.Data.Disconnected || string.IsNullOrEmpty(pc.Data.PlayerName)) continue;
            present.Add(pc.PlayerId);
            lobbyNames[pc.PlayerId] = pc.Data.PlayerName;
        }
        // 紐づけはここでは外さない(試合のあと、ほかの人はホストより遅れてロビーに戻ってくるため)。
        // 部屋を抜けたときに OnPlayerLeftPatch で外す
    }

    /// <summary>部屋を抜けた人の紐づけを外す(同じ PlayerId に別の人が入ることがあるため)</summary>
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerLeft))]
    static class OnPlayerLeftPatch
    {
        public static void Prefix([HarmonyArgument(0)] InnerNet.ClientData data)
        {
            try
            {
                if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
                if (data == null) return;
                if (linksByClient.TryGetValue(data.Id, out var link))
                {
                    linksByClient.Remove(data.Id);
                    // その人の Discord のミュートは解除しておく
                    SetDesired(link.UserId, (false, false));
                    Version++;
                }
                var pc = data.Character;
                if (pc != null) lobbyNames.Remove(pc.PlayerId);
                RebuildLinks();
            }
            catch (Exception ex)
            {
                Logger.Exception(ex, LogTag);
            }
        }
    }

    /// <summary>ロビーにいる人(パネルに並べる)。PlayerId と Among Us の名前</summary>
    public static List<(byte id, string name)> LobbyPlayers()
        => PlayerCatch.AllPlayerControls
            .Where(pc => pc?.Data != null && !pc.Data.Disconnected && !string.IsNullOrEmpty(pc.Data.PlayerName))
            .OrderBy(pc => pc.PlayerId)
            .Select(pc => (pc.PlayerId, lobbyNames.TryGetValue(pc.PlayerId, out var n) ? n : pc.Data.PlayerName))
            .ToList();

    public static bool IsInVc(string userId) => vcMembers.Any(m => m.Id == userId);

    /// <summary>手動で紐づける(member が null なら解除)</summary>
    public static void SetLink(byte playerId, string playerName, VcMember member)
    {
        if (ClientOf(playerId) is not { } clientId) return;
        if (member == null) linksByClient.Remove(clientId);
        else
        {
            // 同じ Discord の人がほかの人に紐づいていたら、そちらは外す
            foreach (var other in linksByClient.Where(kv => kv.Value.UserId == member.Id && kv.Key != clientId).Select(kv => kv.Key).ToArray())
                linksByClient.Remove(other);
            linksByClient[clientId] = new Link { UserId = member.Id, DisplayName = member.DisplayName, PlayerName = playerName, Auto = false };
        }
        RebuildLinks();
        Version++;
    }

    /// <summary>
    /// パネルの「名前が同じ人を紐づけ」から呼ぶ。
    /// まだ紐づいていない人のうち、名前が同じ VC の人がちょうど 1 人いれば紐づける
    /// </summary>
    public static void LinkByName()
    {
        if (LastRefresh == null)
        {
            Logger.seeingame(Translator.GetString("DiscordLinkNeedRefresh"));
            return;
        }
        int before = linksByClient.Count;
        foreach (var (playerId, name) in LobbyPlayers())
        {
            if (ClientOf(playerId) is not { } clientId) continue;
            if (linksByClient.ContainsKey(clientId)) continue;
            var key = Normalize(name);
            if (key.Length == 0) continue;
            var free = vcMembers.Where(m => !linksByClient.Values.Any(l => l.UserId == m.Id)).ToList();
            // まず名前がまったく同じ人、いなければ、片方の名前がもう片方の名前の始まりになっている人
            // (Among Us の名前は 10 文字までなので、長い Discord の名前は途中で切れているため)
            var matches = free.Where(m => m.Names.Contains(key)).ToList();
            if (matches.Count == 0 && key.Length >= 2)
                matches = free.Where(m => m.Names.Any(n => n.Length >= 2 && (n.StartsWith(key) || key.StartsWith(n)))).ToList();
            if (matches.Count != 1)
            {
                Logger.Info($"名前で紐づけられなかった: 候補 {matches.Count} 人", LogTag);
                continue;
            }
            linksByClient[clientId] = new Link { UserId = matches[0].Id, DisplayName = matches[0].DisplayName, PlayerName = name, Auto = true };
        }
        Logger.seeingame(string.Format(Translator.GetString("DiscordLinkByNameResult"), linksByClient.Count - before));
        RebuildLinks();
        Version++;
    }

    /// <summary>パネルから、自動ミュートのオン/オフを切り替える</summary>
    public static void ToggleEnabled()
    {
        Options.DiscordAutoMute.SetValue(Enabled ? 0 : 1);
        Version++;
    }

    public static bool IsEnabled => Enabled;

    /// <summary>パネルの「VCの一覧を更新」から呼ぶ。ボイスチャンネルにいる人の一覧を取り直す(紐づけはしない)</summary>
    public static void Refresh()
    {
        if (Refreshing) return;
        config = LoadConfig();
        UpdateBots(config);
        if (config == null)
        {
            Logger.seeingame(Translator.GetString("DiscordAutoMuteNoConfig"));
            return;
        }
        Refreshing = true;
        Version++;
        var cfg = config;
        var botList = bots;
        _ = Task.Run(async () =>
        {
            List<VcMember> result = null;
            try
            {
                await CheckBots(cfg, botList);
                result = await FetchVcMembers(cfg);
            }
            catch (Exception ex)
            {
                Logger.Exception(ex, LogTag);
            }
            mainThread.Enqueue(() =>
            {
                Refreshing = false;
                if (result == null)
                {
                    Logger.seeingame(Translator.GetString("DiscordAutoMuteFailed"));
                    Version++;
                    return;
                }
                vcMembers = result;
                LastRefresh = DateTime.Now;
                Version++;
            });
        });
    }

    /// <summary>失敗したときの返事から、パネルに出す理由を作る</summary>
    static string BotProblem(int code, string body)
    {
        if (code == 401) return Translator.GetString("DiscordBotBadToken");
        if (body.Contains("50013")) return Translator.GetString("DiscordBotNoPermission");
        if (code == 403 || code == 404) return Translator.GetString("DiscordBotNotInGuild");
        return $"{code}";
    }

    /// <summary>
    /// Bot ごとに、トークンが正しいか・サーバーに入っているかを確かめる(「VCの一覧を更新」のたびに呼ぶ)。<br/>
    /// ミュートの権限は、実際に切り替えたときに分かる
    /// </summary>
    static async Task CheckBots(Config cfg, List<Bot> list)
    {
        await Task.WhenAll(list.Select(async bot =>
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"{ApiBase}/guilds/{cfg.GuildId}");
                req.Headers.TryAddWithoutValidation("Authorization", $"Bot {bot.Token}");
                using var res = await httpClient.SendAsync(req);
                var body = await res.Content.ReadAsStringAsync();
                if (res.IsSuccessStatusCode)
                {
                    bot.Broken = false;
                    bot.CheckResult = "";
                }
                else if ((int)res.StatusCode != 429)
                {
                    bot.Broken = true;
                    bot.CheckResult = BotProblem((int)res.StatusCode, body);
                    Logger.Warn($"Bot{bot.Index + 1} が使えない: {(int)res.StatusCode} {body}", LogTag);
                }
            }
            catch (Exception ex)
            {
                Logger.Warn($"Bot{bot.Index + 1} を確かめられなかった: {ex.Message}", LogTag);
            }
        }));
    }

    /// <summary>パネルに出す Bot の状態(例: 「Bot: 1○ 2×(権限がない)」)</summary>
    public static string BotStatusText
    {
        get
        {
            var list = bots;
            if (list.Count == 0) return "";
            return "Bot: " + string.Join(" ", list.Select(b =>
                b.CheckResult == null ? $"{b.Index + 1}?"
                : b.Broken ? $"<#ff6060>{b.Index + 1}×({b.CheckResult})</color>"
                : $"<#60ff60>{b.Index + 1}○</color>"));
        }
    }

    static void UnmuteAll()
    {
        foreach (var userId in desired.Keys.ToArray()) SetDesired(userId, (false, false));
    }

    static void SetDesired(string userId, (bool mute, bool deaf) state)
    {
        if (desired.TryGetValue(userId, out var cur) && cur == state) return;
        desired[userId] = state;
        var bot = BotFor(userId);
        if (bot == null) return;
        EnsureWorker(bot);
        bot.Wake.Release();
    }

    /// <summary>ミュートを切り替える Bot 1 個分</summary>
    sealed class Bot
    {
        public string Token;
        public int Index;
        public readonly SemaphoreSlim Wake = new(0);
        public Task Worker;
        /// <summary>トークンが違う・サーバーにいない・権限がないなどで使えない(ほかの Bot が代わりに送る)</summary>
        public volatile bool Broken;
        /// <summary>確かめた結果(パネルに出す)。null はまだ確かめていない</summary>
        public volatile string CheckResult;
        /// <summary>Discord の回数制限で、次に送ってよい時刻</summary>
        public DateTime NextAllowedUtc;
    }
    static List<Bot> bots = new();
    /// <summary>Discord のユーザー ID → 担当の Bot の番号(一度決めたら変えない。同じ人の操作が入れ違わないように)</summary>
    static readonly ConcurrentDictionary<string, int> botOf = new();
    static int nextBot;

    /// <summary>設定のトークンに合わせて Bot を作り直す(トークンが変わっていなければそのまま)</summary>
    static void UpdateBots(Config cfg)
    {
        if (cfg == null) return;
        if (bots.Select(b => b.Token).SequenceEqual(cfg.Tokens)) return;
        bots = cfg.Tokens.Select((t, i) => new Bot { Token = t, Index = i }).ToList();
        botOf.Clear();
        nextBot = 0;
        Logger.Info($"Bot の数: {bots.Count}", LogTag);
    }

    static Bot BotFor(string userId)
    {
        var list = bots;
        if (list.Count == 0) return null;
        var index = botOf.GetOrAdd(userId, _ => Interlocked.Increment(ref nextBot) - 1);
        // 担当の Bot が使えないときは、次の使える Bot が代わりに送る(全部使えなければ担当のまま)
        for (var i = 0; i < list.Count; i++)
        {
            var bot = list[(index + i) % list.Count];
            if (!bot.Broken) return bot;
        }
        return list[index % list.Count];
    }

    static void EnsureWorker(Bot bot)
    {
        if (bot.Worker != null && !bot.Worker.IsCompleted) return;
        bot.Worker = Task.Run(() => WorkerLoop(bot));
    }

    /// <summary>
    /// 別のスレッドで、その Bot が担当する人のうち、望む状態と反映済みの状態が違う人をまとめて同時に切り替える
    /// </summary>
    static async Task WorkerLoop(Bot bot)
    {
        while (true)
        {
            await bot.Wake.WaitAsync();
            // トークンが変わって使われなくなった Bot は止める
            if (!bots.Contains(bot)) return;
            while (true)
            {
                var cfg = config;
                if (cfg == null) break;
                var pending = desired
                    .Where(kv => BotFor(kv.Key) == bot && (applied.TryGetValue(kv.Key, out var a) ? a : (false, false)) != kv.Value)
                    .ToList();
                if (pending.Count == 0) break;
                var sw = Stopwatch.StartNew();
                await Task.WhenAll(pending.Select(async kv =>
                {
                    await ApplyState(bot, cfg, kv.Key, kv.Value);
                    // この Bot が使えないと分かったら、反映済みにしない(ほかの Bot が送り直す)
                    if (bot.Broken) return;
                    // 失敗しても同じ人を何度も送り続けないよう、反映済みとして扱う(次に状態が変わったら、また送る)
                    applied[kv.Key] = kv.Value;
                }));
                Logger.Info($"Bot{bot.Index + 1}: {pending.Count}人を {sw.ElapsedMilliseconds}ms で切り替え", LogTag);
                if (bot.Broken)
                {
                    // 代わりの Bot を起こす
                    foreach (var other in bots.Where(b => !b.Broken))
                    {
                        EnsureWorker(other);
                        other.Wake.Release();
                    }
                    break;
                }
            }
        }
    }

    /// <summary>1 人のミュート・スピーカーミュートを切り替える。混みあっていたら待ってからやり直す</summary>
    static async Task<bool> ApplyState(Bot bot, Config cfg, string userId, (bool mute, bool deaf) state)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                var wait = bot.NextAllowedUtc - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait);
                using var req = new HttpRequestMessage(new HttpMethod("PATCH"), $"{ApiBase}/guilds/{cfg.GuildId}/members/{userId}");
                req.Headers.TryAddWithoutValidation("Authorization", $"Bot {bot.Token}");
                req.Content = new StringContent($"{{\"mute\":{(state.mute ? "true" : "false")},\"deaf\":{(state.deaf ? "true" : "false")}}}", Encoding.UTF8, "application/json");
                using var res = await httpClient.SendAsync(req);
                // 回数制限の残りが 0 なら、制限が戻るまで次を送らない
                if (res.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) && remaining.FirstOrDefault() == "0"
                    && res.Headers.TryGetValues("X-RateLimit-Reset-After", out var resetAfter)
                    && double.TryParse(resetAfter.FirstOrDefault(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sec))
                {
                    var next = DateTime.UtcNow.AddSeconds(sec);
                    if (next > bot.NextAllowedUtc) bot.NextAllowedUtc = next;
                }
                if (res.IsSuccessStatusCode) return true;
                var body = await res.Content.ReadAsStringAsync();
                if ((int)res.StatusCode == 429)
                {
                    var ms = RetryAfterMs(body);
                    Logger.Info($"Bot{bot.Index + 1}: 回数制限で {ms}ms 待つ", LogTag);
                    var next = DateTime.UtcNow.AddMilliseconds(ms);
                    if (next > bot.NextAllowedUtc) bot.NextAllowedUtc = next;
                    continue;
                }
                // 401: トークンが違う / 403: 権限がない(50013)・サーバーにいない / 10004: サーバーが見つからない
                var code = (int)res.StatusCode;
                if (code == 401 || (code == 403 && !body.Contains("40032")) || body.Contains("10004"))
                {
                    if (!bot.Broken)
                    {
                        bot.Broken = true;
                        bot.CheckResult = BotProblem(code, body);
                        Logger.Warn($"Bot{bot.Index + 1} が使えないので、ほかの Bot で送る: {code} {body}", LogTag);
                    }
                    return false;
                }
                // 40032: ボイスチャンネルにいない人。抜けた人などなので、何もしない
                if (!body.Contains("40032"))
                    Logger.Warn($"ミュートの切り替えに失敗: {(int)res.StatusCode} {body}", LogTag);
                return false;
            }
            catch (Exception ex)
            {
                Logger.Warn($"ミュートの切り替えに失敗: {ex.Message}", LogTag);
                await Task.Delay(500);
            }
        }
        return false;
    }

    static int RetryAfterMs(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("retry_after", out var ra))
                return Math.Max(100, (int)(ra.GetDouble() * 1000) + 50);
        }
        catch { }
        return 1000;
    }

    /// <summary>
    /// 名前を比べやすい形にする: 色などのタグを外し、全角・半角をそろえ、空白と記号を取り除き、小文字にする
    /// </summary>
    static string Normalize(string s)
    {
        s = System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]*>", "");
        s = s.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (char.IsWhiteSpace(ch) || char.IsPunctuation(ch) || char.IsSymbol(ch) || char.IsControl(ch)) continue;
            // ひらがなとカタカナを同じに扱う
            sb.Append(ch is >= 'ァ' and <= 'ヶ' ? (char)(ch - 0x60) : ch);
        }
        return sb.ToString();
    }

    /// <summary>
    /// ボイスチャンネルにいる人の一覧を取る。<br/>
    /// Discord と一度だけつなぎ(ゲートウェイ)、届いたサーバーの情報からボイスチャンネルの状態を読んだら切る。
    /// そのあと、一人ずつ名前を問い合わせる
    /// </summary>
    static async Task<List<VcMember>> FetchVcMembers(Config cfg)
    {
        var userIds = new List<string>();
        using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
        using (var ws = new ClientWebSocket())
        {
            await ws.ConnectAsync(new Uri(GatewayUrl), cts.Token);
            bool identified = false;
            while (true)
            {
                using var doc = await ReceiveJson(ws, cts.Token);
                if (doc == null) throw new Exception("Discord のゲートウェイが切れました");
                var root = doc.RootElement;
                int op = root.GetProperty("op").GetInt32();
                if (op == 10 && !identified)
                {
                    // HELLO が来たら名乗る (intents: GUILDS | GUILD_VOICE_STATES)
                    identified = true;
                    var identify = JsonSerializer.Serialize(new
                    {
                        op = 2,
                        d = new
                        {
                            token = cfg.Tokens[0],
                            intents = 1 | 128,
                            properties = new Dictionary<string, string> { ["os"] = "windows", ["browser"] = "TownOfHost-Wakaba", ["device"] = "TownOfHost-Wakaba" },
                        },
                    });
                    await ws.SendAsync(Encoding.UTF8.GetBytes(identify), WebSocketMessageType.Text, true, cts.Token);
                    continue;
                }
                if (op == 9) throw new Exception("Discord に Bot として入れませんでした(トークンを確認してください)");
                if (op != 0) continue;
                if (root.GetProperty("t").GetString() != "GUILD_CREATE") continue;
                var d = root.GetProperty("d");
                if (d.GetProperty("id").GetString() != cfg.GuildId) continue;
                if (d.TryGetProperty("voice_states", out var states))
                {
                    foreach (var vs in states.EnumerateArray())
                    {
                        if (!vs.TryGetProperty("channel_id", out var ch) || ch.ValueKind != JsonValueKind.String) continue;
                        if (cfg.VoiceChannelId.Length > 0 && ch.GetString() != cfg.VoiceChannelId) continue;
                        userIds.Add(vs.GetProperty("user_id").GetString());
                    }
                }
                break;
            }
            try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); } catch { }
        }

        var list = new List<VcMember>();
        foreach (var userId in userIds)
        {
            var member = await GetMember(cfg, userId);
            if (member != null) list.Add(member);
        }
        Logger.Info($"ボイスチャンネルにいる人: {list.Count}人", LogTag);
        return list;
    }

    static async Task<JsonDocument> ReceiveJson(ClientWebSocket ws, CancellationToken token)
    {
        var buffer = new byte[16 * 1024];
        using var ms = new MemoryStream();
        while (true)
        {
            var res = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), token);
            if (res.MessageType == WebSocketMessageType.Close) return null;
            ms.Write(buffer, 0, res.Count);
            if (res.EndOfMessage) break;
        }
        ms.Position = 0;
        return JsonDocument.Parse(ms);
    }

    /// <summary>サーバーのメンバー 1 人の名前(ニックネーム・表示名・ユーザー名)</summary>
    static async Task<VcMember> GetMember(Config cfg, string userId)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{ApiBase}/guilds/{cfg.GuildId}/members/{userId}");
            req.Headers.TryAddWithoutValidation("Authorization", $"Bot {cfg.Tokens[0]}");
            using var res = await httpClient.SendAsync(req);
            var body = await res.Content.ReadAsStringAsync();
            if ((int)res.StatusCode == 429) { await Task.Delay(RetryAfterMs(body)); continue; }
            if (!res.IsSuccessStatusCode)
            {
                Logger.Warn($"メンバーの取得に失敗: {(int)res.StatusCode} {body}", LogTag);
                return null;
            }
            using var doc = JsonDocument.Parse(body);
            var m = doc.RootElement;
            var user = m.GetProperty("user");
            var member = new VcMember { Id = userId };
            string Get(JsonElement e, string prop)
                => e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var nick = Get(m, "nick");
            var global = Get(user, "global_name");
            var username = Get(user, "username");
            member.DisplayName = nick ?? global ?? username ?? userId;
            foreach (var n in new[] { nick, global, username })
            {
                var key = Normalize(n);
                if (key.Length > 0) member.Names.Add(key);
            }
            return member;
        }
        return null;
    }
}

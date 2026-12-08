using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using AmongUs.GameOptions;
using TownOfHost.Roles.Core;

namespace TownOfHost.Modules;

/// <summary>
/// わかば村: ゲーム設定の「ゲーム・プリセット」画面で使う、ユーザーが追加・編集・削除できるプリセット<br/>
/// プリセットには、保存した時点の設定(Modの設定とバニラの設定)をまるごと記録する<br/>
/// ゲーム全体に効く設定(ゲームマスターなど、プリセットごとに分かれていない設定)は含めない<br/>
/// 中身は TOH_WAKABA_DATA/WakabaPresets.json に置く。Mod を更新してもこのファイルは消えないので、
/// 残しておけば(ほかのPCへコピーしても)いつでも読み込める。プリセット画面を開くたびに読み直す
/// </summary>
public static class WakabaPresetStore
{
    public const int MaxPresets = 6;
    public const string FileName = "WakabaPresets.json";
    /// <summary>プリセットのファイル(隠しフォルダの SaveData ではなく、見つけやすい場所に置く)</summary>
    private static FileInfo SaveFile => new(Path.Combine(Main.BaseDirectory, FileName));
    /// <summary>以前の置き場所</summary>
    private static FileInfo OldSaveFile => new(Path.Combine(Main.BaseDirectory, "SaveData", FileName));
    public static string FilePath => SaveFile.FullName;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // ファイルを開いたときに日本語の名前が読めるように
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    private static readonly LogHandler logger = Logger.Handler(nameof(WakabaPresetStore));

    public class PresetData
    {
        public string Name { get; set; }
        /// <summary>オプションID → 値(インデックス)</summary>
        public Dictionary<int, int> Options { get; set; } = new();
        /// <summary>アサインオプションID → 役職名(役職を消しても読み込めるよう、enum の値ではなく名前で持つ)</summary>
        public Dictionary<int, string[]> Assign { get; set; } = new();
        /// <summary>バニラの設定(Base64)</summary>
        public string Vanilla { get; set; }
    }

    private static List<PresetData> presets;
    public static IReadOnlyList<PresetData> Presets
    {
        get
        {
            EnsureLoaded();
            return (IReadOnlyList<PresetData>)presets ?? Array.Empty<PresetData>();
        }
    }

    /// <summary>ファイルから読み直す(ファイルを差し替えたときなど)</summary>
    public static void Reload()
    {
        presets = null;
        EnsureLoaded();
    }

    private static void EnsureLoaded()
    {
        if (presets != null) return;
        presets = new();
        var file = SaveFile;
        try
        {
            // 以前の置き場所(SaveData)にあれば移す
            var old = OldSaveFile;
            if (!file.Exists && old.Exists)
            {
                old.MoveTo(file.FullName);
                file.Refresh();
            }
            if (file.Exists)
            {
                var json = File.ReadAllText(file.FullName);
                var loaded = json.Trim().Length > 0 ? JsonSerializer.Deserialize<List<PresetData>>(json) : null;
                presets = (loaded ?? new()).Where(data => data != null).ToList();
                foreach (var data in presets)
                {
                    data.Name = string.IsNullOrWhiteSpace(data.Name) ? "プリセット" : data.Name;
                    data.Options ??= new();
                    data.Assign ??= new();
                }
                if (presets.Count > MaxPresets)
                {
                    logger.Warn($"プリセットが{presets.Count}個あるため、先頭の{MaxPresets}個だけ使います");
                    presets = presets.Take(MaxPresets).ToList();
                }
                return;
            }
        }
        catch (Exception ex)
        {
            // 読めないファイルは、上書きで消してしまわないよう別名で残しておく
            logger.Exception(ex);
            try
            {
                var backup = Path.Combine(file.DirectoryName, $"WakabaPresets_読めなかったファイル_{DateTime.Now:yyyyMMdd_HHmmss}.json");
                File.Move(file.FullName, backup);
                logger.Warn($"プリセットのファイルが読めなかったため {backup} に移しました");
            }
            catch (Exception moveEx)
            {
                logger.Exception(moveEx);
            }
            presets = new();
            return;
        }
        // 初めて使うときは、わかば村のレギュレーションを3つ入れておく(設定がまだ読み込まれていなければ次の機会に)
        if (!CreateDefaultPresets())
        {
            presets = null;
            return;
        }
        Save();
    }

    private static void Save()
    {
        try
        {
            var file = SaveFile;
            file.Directory?.Create();
            File.WriteAllText(file.FullName, JsonSerializer.Serialize(presets, JsonOptions));
        }
        catch (Exception ex)
        {
            logger.Exception(ex);
        }
    }

    /// <summary>プリセットに記録する対象のオプションか</summary>
    private static bool IsPresetOption(OptionItem option) => !option.IsSingleValue && option is not PresetOptionItem;

    /// <summary>今の設定を記録したプリセットを作る</summary>
    public static PresetData Capture(string name)
    {
        var data = new PresetData { Name = name };
        var presetId = OptionItem.CurrentPreset;
        foreach (var option in OptionItem.AllOptions)
        {
            if (!IsPresetOption(option)) continue;
            if (option is AssignOptionItem assign)
            {
                var roles = assign.RoleValues.TryGetValue(AssignOptionItem.Getpresetid(), out var list) ? list : new();
                data.Assign[option.Id] = roles.Select(role => role.ToString()).ToArray();
                continue;
            }
            data.Options[option.Id] = option.AllValues[presetId];
        }
        data.Vanilla = OptionSerializer.GenerateVanillaOptionsString();
        return data;
    }

    /// <summary>プリセットの設定を今の設定にする(ホストのみ)</summary>
    public static bool Apply(int index)
    {
        if (!AmongUsClient.Instance.AmHost) return false;
        var data = Presets.ElementAtOrDefault(index);
        if (data == null) return false;
        logger.Info($"プリセット{index + 1}を適用");

        var presetId = OptionItem.CurrentPreset;
        foreach (var option in OptionItem.AllOptions)
        {
            if (!IsPresetOption(option)) continue;
            if (option is AssignOptionItem assign)
            {
                if (!data.Assign.TryGetValue(option.Id, out var names)) continue;
                var roles = new List<CustomRoles>();
                foreach (var name in names)
                {
                    if (Enum.TryParse<CustomRoles>(name, out var role)) roles.Add(role);
                }
                assign.RoleValues[AssignOptionItem.Getpresetid()] = roles.Distinct().ToList();
                assign.Refresh();
                assign.SendRpc(true);
                continue;
            }
            // 保存した後に増えたオプションは今の値のままにする
            if (!data.Options.TryGetValue(option.Id, out var value)) continue;
            if (option.AllValues[presetId] == value) continue;
            // 値の変更イベント(まとめて設定するオプションなど)を起こさないよう、値を直接入れる
            option.AllValues[presetId] = value;
            option.Refresh();
        }
        if (!string.IsNullOrEmpty(data.Vanilla))
        {
            try
            {
                OptionSerializer.LoadVanillaOptionsString(data.Vanilla);
            }
            catch (Exception ex)
            {
                logger.Exception(ex);
            }
        }
        OptionShower.Update = true;
        OptionItem.SyncAllOptions();
        OptionSaver.Save();
        return true;
    }

    /// <summary>今の設定でプリセットを追加する。いっぱいなら -1</summary>
    public static int Add(string name)
    {
        if (Presets.Count >= MaxPresets || presets == null) return -1;
        presets.Add(Capture(name));
        Save();
        return presets.Count - 1;
    }

    /// <summary>プリセットを今の設定で上書きする(名前はそのまま)</summary>
    public static void Overwrite(int index)
    {
        var data = Presets.ElementAtOrDefault(index);
        if (data == null) return;
        presets[index] = Capture(data.Name);
        Save();
    }

    public static void Rename(int index, string name)
    {
        var data = Presets.ElementAtOrDefault(index);
        if (data == null || string.IsNullOrWhiteSpace(name)) return;
        data.Name = name.Trim();
        Save();
    }

    public static void Delete(int index)
    {
        if (index < 0 || index >= Presets.Count) return;
        presets.RemoveAt(index);
        Save();
    }

    /// <summary>新しく追加するプリセットの名前(使われていない番号を付ける)</summary>
    public static string NextDefaultName()
    {
        for (var i = 1; ; i++)
        {
            var name = $"プリセット{i}";
            if (Presets.All(p => p.Name != name)) return name;
        }
    }

    private static readonly string[] MapNamesJp = ["スケルド", "ミラHQ", "ポーラス", "デレクス", "エアシップ", "ファングル"];

    /// <summary>ボタンに出す短い説明(マップ・インポスター人数・出る役職)</summary>
    public static string Summary(PresetData data)
    {
        var parts = new List<string>();
        try
        {
            if (!string.IsNullOrEmpty(data.Vanilla))
            {
                var options = GameOptionsManager.Instance.gameOptionsFactory.FromBytes(Convert.FromBase64String(data.Vanilla));
                var mapId = options.GetByte(ByteOptionNames.MapId);
                if (mapId < MapNamesJp.Length) parts.Add(MapNamesJp[mapId]);
                parts.Add($"インポスター{options.GetInt(Int32OptionNames.NumImpostors)}人");
            }
        }
        catch (Exception ex)
        {
            logger.Exception(ex);
        }
        var roles = Options.CustomRoleSpawnChances
            .Where(kv => data.Options.TryGetValue(kv.Value.Id, out var value) && value > 0)
            .Select(kv => UtilsRoleText.GetRoleName(kv.Key))
            .ToList();
        // ボタンの文字が小さくならないよう、役職は1つだけ出して残りは数で出す
        if (roles.Count > 1) parts.Add($"{roles[0]} 他{roles.Count - 1}");
        else if (roles.Count > 0) parts.Add(roles[0]);
        return string.Join(" / ", parts);
    }

    /// <summary>わかば村のレギュレーション(今の設定をもとに、役職・人数・マップだけ変えたもの)</summary>
    private static bool CreateDefaultPresets()
    {
        if (GameOptionsManager.Instance?.CurrentGameOptions == null || OptionItem.AllOptions.Count == 0) return false;
        try
        {
            presets.Add(CreateRegulation("わかば村6人レギュ", 1, MapNames.Polus, CustomRoles.EvilHacker));
            presets.Add(CreateRegulation("わかば村7人レギュ", 1, MapNames.Polus, CustomRoles.EvilHacker, CustomRoles.MadSnitch, CustomRoles.Mayor));
            presets.Add(CreateRegulation("わかば村8人レギュ", 2, null));
            return true;
        }
        catch (Exception ex)
        {
            logger.Exception(ex);
            presets.Clear();
            return false;
        }
    }

    private static PresetData CreateRegulation(string name, int impostors, MapNames? map, params CustomRoles[] roles)
    {
        var data = Capture(name);
        // 役職はすべて出ないようにし、スロット指定も空にする
        foreach (var chance in Options.CustomRoleSpawnChances.Values) data.Options[chance.Id] = 0;
        foreach (var key in data.Assign.Keys.ToList()) data.Assign[key] = [];
        foreach (var role in roles)
        {
            if (Options.CustomRoleSpawnChances.TryGetValue(role, out var chance)) data.Options[chance.Id] = 10;
            // 人数オプションは値ではなくインデックスで持っているので、「1人」に当たるインデックスを入れる
            if (Options.CustomRoleCounts.TryGetValue(role, out var count))
                data.Options[count.Id] = count is IntegerOptionItem intOpt ? intOpt.Rule.GetNearestIndex(1) : 0;
        }
        // POLUS・AIRSHIP のランダムスポーンは ON にする
        data.Options[Options.EnableRandomSpawn.Id] = 1;
        data.Options[Options.RandomSpawnPolus.Id] = 1;
        data.Options[Options.RandomSpawnAirship.Id] = 1;

        var vanilla = GameOptionsManager.Instance.gameOptionsFactory.FromBytes(Convert.FromBase64String(data.Vanilla));
        vanilla.SetInt(Int32OptionNames.NumImpostors, impostors);
        if (map is MapNames fixedMap) vanilla.SetByte(ByteOptionNames.MapId, (byte)fixedMap);
        data.Vanilla = Convert.ToBase64String(GameOptionsManager.Instance.gameOptionsFactory.ToBytes(vanilla, false));
        return data;
    }
}

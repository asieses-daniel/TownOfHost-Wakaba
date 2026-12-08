using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace TownOfHost.Modules;

/// <summary>
/// わかば村: Resources/Wakaba/Sound に置いた効果音(16bit PCM の WAV)を読み込んで鳴らす<br/>
/// 鳴らせるのは MOD を入れている人の画面だけ(MOD を入れていない人には届かない)
/// </summary>
public static class WakabaSound
{
    static readonly Dictionary<string, AudioClip> Cache = new();
    static readonly LogHandler logger = Logger.Handler(nameof(WakabaSound));

    /// <summary>効果音を読み込む。読めなければ null</summary>
    public static AudioClip Get(string name)
    {
        if (Cache.TryGetValue(name, out var cached) && cached) return cached;
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"TownOfHost.Resources.Wakaba.Sound.{name}.wav");
            if (stream == null) return null;
            using var reader = new BinaryReader(stream);
            var clip = LoadWav(name, reader);
            if (clip) Cache[name] = clip;
            return clip;
        }
        catch (Exception ex)
        {
            logger.Exception(ex);
            return null;
        }
    }

    /// <summary>自分の画面で効果音を鳴らす</summary>
    public static void Play(string name, float volume = 0.8f)
    {
        if (!Constants.ShouldPlaySfx()) return;
        var clip = Get(name);
        if (clip) SoundManager.Instance?.PlaySound(clip, false, volume);
    }

    static AudioClip LoadWav(string name, BinaryReader reader)
    {
        if (new string(reader.ReadChars(4)) != "RIFF") return null;
        reader.ReadInt32();
        if (new string(reader.ReadChars(4)) != "WAVE") return null;

        int channels = 0, frequency = 0, bits = 0;
        byte[] data = null;
        while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
        {
            var id = new string(reader.ReadChars(4));
            var size = reader.ReadInt32();
            var next = reader.BaseStream.Position + size + (size & 1);
            if (id == "fmt ")
            {
                var format = reader.ReadInt16();
                channels = reader.ReadInt16();
                frequency = reader.ReadInt32();
                reader.ReadInt32();
                reader.ReadInt16();
                bits = reader.ReadInt16();
                if (format != 1) return null; // PCM 以外は読まない
            }
            else if (id == "data")
            {
                data = reader.ReadBytes(size);
            }
            reader.BaseStream.Position = Math.Min(next, reader.BaseStream.Length);
        }
        if (data == null || channels <= 0 || frequency <= 0 || bits != 16) return null;

        var count = data.Length / 2;
        var samples = new Il2CppStructArray<float>(count);
        for (var i = 0; i < count; i++) samples[i] = BitConverter.ToInt16(data, i * 2) / 32768f;

        var clip = AudioClip.Create($"Wakaba_{name}", count / channels, channels, frequency, false);
        clip.SetData(samples, 0);
        clip.hideFlags = HideFlags.HideAndDontSave;
        return clip;
    }
}

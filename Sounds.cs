using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SharpGen.Runtime;
using Vortice.Multimedia;
using Vortice.XAudio2;

namespace DesktopCat;

public enum CatSound { Meow, Ask, Chirp }

/// <summary>Plays recordings of real cats kept inside the program (see assets/CREDITS.txt). A file with
/// the same name in the "sounds" folder next to the program replaces the built-in one; meow2, meow3...
/// are played in turn with meow.</summary>
public sealed class Sounds : IDisposable
{
    sealed record Clip(WaveFormat Format, byte[] Data);

    readonly Dictionary<string, Clip> _clips = new();
    readonly Dictionary<string, (IXAudio2SourceVoice Voice, AudioBuffer Buffer)> _voices = new();
    IXAudio2? _engine;
    IXAudio2MasteringVoice? _master;
    bool _running, _purrPlaying;
    double _purrLevel, _quiet;
    string _lastVoice = "";

    /// <summary>0..1, 0 = silent.</summary>
    public double Volume { get; set; } = 0.08;

    public Sounds()
    {
        foreach (string name in Enum.GetNames<CatSound>().Select(q => q.ToLowerInvariant()).Append("purr"))
        {
            // Own files replace the whole set of a sound, so that voices do not mix
            var names = new[] { name }.Concat(Enumerable.Range(2, 8).Select(i => name + i)).ToArray();
            if (!Add(names, q => OwnFile(q))) Add(names, q => typeof(Sounds).Assembly.GetManifestResourceStream("sounds." + q + ".wav"));
        }
    }

    bool Add(string[] names, Func<string, Stream?> open)
    {
        bool any = false;
        foreach (string name in names)
            if (ReadWav(open(name)) is Clip c) { _clips[name] = c; any = true; }
        return any;
    }

    static Stream? OwnFile(string name)
    {
        string file = Path.Combine(AppContext.BaseDirectory, "sounds", name + ".wav");
        try { return File.Exists(file) ? File.OpenRead(file) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Any uncompressed .wav as 16-bit sound; null if there is none or it cannot be used.</summary>
    static Clip? ReadWav(Stream? source)
    {
        if (source is null) return null;
        try
        {
            using var r = new BinaryReader(source);
            if (r.ReadUInt32() != 0x46464952) return null;                  // RIFF
            r.ReadInt32(); r.ReadInt32();
            int kind = 0, channels = 0, rate = 0, bits = 0;
            while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
            {
                uint id = r.ReadUInt32(), size = r.ReadUInt32();
                long next = r.BaseStream.Position + size + (size & 1);
                if (id == 0x20746D66)                                       // "fmt "
                {
                    kind = r.ReadUInt16(); channels = r.ReadUInt16(); rate = r.ReadInt32();
                    r.ReadInt32(); r.ReadInt16(); bits = r.ReadUInt16();
                    if (kind == 0xFFFE && size >= 26) { r.ReadInt64(); kind = r.ReadUInt16(); }
                }
                else if (id == 0x61746164)                                  // "data"
                {
                    if (channels is < 1 or > 2 || rate is < 1000 or > 200000 || !((kind == 1 && bits is 8 or 16 or 24 or 32) || (kind == 3 && bits == 32))) return null;
                    byte[] raw = r.ReadBytes((int)Math.Min(size, r.BaseStream.Length - r.BaseStream.Position));
                    int step = bits / 8, frames = raw.Length / step / channels;
                    if (frames == 0) return null;
                    var data = new byte[frames * channels * 2];
                    for (int i = 0; i < frames * channels; i++)
                    {
                        int at = i * step;
                        short v = kind == 3 ? (short)(Math.Clamp(BitConverter.ToSingle(raw, at), -1, 1) * short.MaxValue)
                            : bits == 8 ? (short)((raw[at] - 128) << 8) : BitConverter.ToInt16(raw, at + step - 2);
                        BitConverter.TryWriteBytes(data.AsSpan(i * 2), v);
                    }
                    return new Clip(new WaveFormat(rate, 16, channels), data);
                }
                r.BaseStream.Position = next;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>The voice of a clip; the audio engine starts with the first sound.</summary>
    IXAudio2SourceVoice? Voice(string name)
    {
        if (!_clips.TryGetValue(name, out var clip)) return null;
        if (_engine is null)
        {
            _engine = XAudio2.XAudio2Create();
            _master = _engine.CreateMasteringVoice();
            _running = true;
        }
        if (!_voices.TryGetValue(name, out var v))
        {
            v = (_engine.CreateSourceVoice(clip.Format, false), new AudioBuffer(clip.Data) { LoopCount = name == "purr" ? XAudio2.LoopInfinite : 0u });
            _voices[name] = v;
        }
        if (!_running) { _engine.StartEngine(); _running = true; }
        _quiet = 0;
        return v.Voice;
    }

    void Start(string name, double volume, double pitch = 1)
    {
        try
        {
            if (Voice(name) is not IXAudio2SourceVoice v) return;
            v.Stop();
            v.FlushSourceBuffers();
            v.SetVolume((float)volume);
            v.SetFrequencyRatio((float)pitch, 0);
            v.SubmitSourceBuffer(_voices[name].Buffer);
            v.Start();
        }
        catch (SharpGenException) { Close(); }      // no sound device: tried again with the next sound
    }

    /// <summary>pitch above 1 makes the voice higher.</summary>
    public void Play(CatSound s, double pitch = 1)
    {
        if (Volume <= 0) return;
        string name = s.ToString().ToLowerInvariant();
        var all = _clips.Keys.Where(q => q.TrimEnd('2', '3', '4', '5', '6', '7', '8', '9') == name).ToList();
        if (all.Count > 1) all.Remove(_lastVoice);          // not the same one twice in a row
        if (all.Count > 0) Start(_lastVoice = all[Random.Shared.Next(all.Count)], Volume, pitch);
    }

    /// <summary>How much of a sound has been played, for the self-check.</summary>
    internal double Seconds(string name) => _voices.TryGetValue(name, out var v) ? v.Voice.State.SamplesPlayed / (double)_clips[name].Format.SampleRate : 0;
    internal void Test(string name) => Start(name, 0);

    /// <summary>Called every frame; purring fades in and out.</summary>
    public void UpdatePurr(bool on, double dt)
    {
        // Ten silent seconds: the engine stops and no longer costs anything
        if (_running && !_purrPlaying && (_quiet += dt) > 10) { _engine!.StopEngine(); _running = false; }

        double target = on ? Math.Min(1, Volume * 1.5) : 0;
        _purrLevel += (target - _purrLevel) * Math.Min(1, dt * 4);
        if (_purrLevel < 0.004 && !on)
        {
            if (_purrPlaying && _voices.TryGetValue("purr", out var v)) v.Voice.Stop();
            _purrPlaying = false;
            return;
        }
        if (!_purrPlaying && Volume > 0) { Start("purr", _purrLevel); _purrPlaying = true; }
        else if (_voices.TryGetValue("purr", out var v)) v.Voice.SetVolume((float)_purrLevel);
    }

    void Close()
    {
        foreach (var (voice, buffer) in _voices.Values) { voice.DestroyVoice(); voice.Dispose(); buffer.Dispose(); }
        _voices.Clear();
        _master?.DestroyVoice();
        _master?.Dispose();
        _engine?.Dispose();
        _master = null;
        _engine = null;
        _running = false;
    }

    public void Dispose() => Close();
}

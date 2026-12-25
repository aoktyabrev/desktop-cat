using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SharpGen.Runtime;
using Vortice.Multimedia;
using Vortice.XAudio2;

namespace DesktopCat;

public enum CatSound { Meow, Ask, Chirp }

/// <summary>Synthesizes the cat's voice into .wav files and plays them. A file with the same name
/// in the "sounds" folder next to the program replaces the built-in one.</summary>
public sealed class Sounds : IDisposable
{
    const int Rate = 44100;
    const string Version = "1";

    sealed record Clip(WaveFormat Format, byte[] Data);

    readonly Dictionary<string, Clip> _clips = new();
    readonly Dictionary<string, (IXAudio2SourceVoice Voice, AudioBuffer Buffer)> _voices = new();
    IXAudio2? _engine;
    IXAudio2MasteringVoice? _master;
    bool _running, _purrPlaying;
    double _purrLevel, _quiet;

    /// <summary>0..1, 0 = silent.</summary>
    public double Volume { get; set; } = 0.25;

    public Sounds()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopCat", "sounds-v" + Version);
        try { Generate(dir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }   // silent cat
        foreach (string name in Enum.GetNames<CatSound>().Select(q => q.ToLowerInvariant()).Append("purr"))
            if ((ReadWav(Path.Combine(AppContext.BaseDirectory, "sounds", name + ".wav")) ?? ReadWav(Path.Combine(dir, name + ".wav"))) is Clip c)
                _clips[name] = c;
    }

    /// <summary>Any uncompressed .wav as 16-bit sound; null if there is no such file or it cannot be used.</summary>
    static Clip? ReadWav(string file)
    {
        if (!File.Exists(file)) return null;
        try
        {
            using var r = new BinaryReader(File.OpenRead(file));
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

    void Start(string name, double volume)
    {
        try
        {
            if (Voice(name) is not IXAudio2SourceVoice v) return;
            v.Stop();
            v.FlushSourceBuffers();
            v.SetVolume((float)volume);
            v.SubmitSourceBuffer(_voices[name].Buffer);
            v.Start();
        }
        catch (SharpGenException) { Close(); }      // no sound device: tried again with the next sound
    }

    public void Play(CatSound s)
    {
        if (Volume > 0) Start(s.ToString().ToLowerInvariant(), Volume);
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

    // ---------------------------------------------------------------- synthesis

    public static void Generate(string dir)
    {
        Directory.CreateDirectory(dir);
        // time 0..1 -> pitch, first formant, second formant, loudness: "m - i - a - u"
        Write(dir, "meow", () => Voice(0.72, new[]
        {
            (0.00, 430.0, 300.0, 1100.0, 0.0), (0.08, 500, 320, 1300, 0.35), (0.22, 640, 520, 2300, 0.8),
            (0.48, 690, 950, 1700, 1.0), (0.78, 560, 620, 1100, 0.6), (1.00, 420, 380, 850, 0.0)
        }, trill: 0));
        Write(dir, "ask", () => Voice(0.62, new[]
        {
            (0.00, 470.0, 300.0, 1100.0, 0.0), (0.10, 520, 330, 1500, 0.4), (0.35, 600, 560, 2400, 0.8),
            (0.65, 720, 900, 1800, 0.9), (0.88, 860, 700, 1500, 0.6), (1.00, 900, 600, 1400, 0.0)
        }, trill: 0));
        Write(dir, "chirp", () => Voice(0.38, new[]
        {
            (0.00, 330.0, 320.0, 1000.0, 0.0), (0.15, 360, 380, 1200, 0.7), (0.60, 480, 480, 1600, 0.9),
            (0.85, 660, 560, 1900, 0.7), (1.00, 720, 560, 1900, 0.0)
        }, trill: 27));
        Write(dir, "purr", Purr);
    }

    static void Write(string dir, string name, Func<double[]> make)
    {
        string file = Path.Combine(dir, name + ".wav");
        if (File.Exists(file)) return;
        var data = make();
        double peak = 1e-9;
        foreach (double v in data) peak = Math.Max(peak, Math.Abs(v));
        using (var w = new BinaryWriter(File.Create(file + ".tmp")))
        {
            w.Write("RIFF"u8); w.Write(36 + data.Length * 2); w.Write("WAVEfmt "u8);
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data"u8); w.Write(data.Length * 2);
            foreach (double v in data) w.Write((short)(v / peak * 0.85 * short.MaxValue));
        }
        File.Move(file + ".tmp", file, true);
    }

    static double[] Voice(double seconds, (double T, double Pitch, double F1, double F2, double Loud)[] keys, double trill)
    {
        var rnd = new Random(3);
        var data = new double[(int)(seconds * Rate)];
        double phase = 0;
        int k = 0;
        for (int i = 0; i < data.Length; i++)
        {
            double t = (double)i / data.Length, sec = (double)i / Rate;
            while (k < keys.Length - 2 && t > keys[k + 1].T) k++;
            var (a, b) = (keys[k], keys[k + 1]);
            double s = Math.Clamp((t - a.T) / (b.T - a.T), 0, 1);
            s = s * s * (3 - 2 * s);
            double L(double x, double y) => x + (y - x) * s;

            double pitch = L(a.Pitch, b.Pitch) * (1 + 0.008 * Math.Sin(2 * Math.PI * 6.5 * sec));
            phase += pitch / Rate;
            double f1 = L(a.F1, b.F1), f2 = L(a.F2, b.F2), v = 0;
            for (int h = 1; h * pitch < 9000; h++)
            {
                double f = h * pitch;
                double gain = Resonance(f, f1, 160) + 0.7 * Resonance(f, f2, 260) + 0.25 * Resonance(f, 3900, 500) + 0.03;
                v += Math.Sin(2 * Math.PI * h * phase) * gain / Math.Pow(h, 0.7);
            }
            v += (rnd.NextDouble() - 0.5) * 0.12;                       // breath
            if (trill > 0) v *= 0.55 + 0.45 * Math.Sin(2 * Math.PI * trill * sec);
            data[i] = v * L(a.Loud, b.Loud);
        }
        return data;
    }

    static double Resonance(double f, double center, double width) => 1 / (1 + Math.Pow((f - center) / width, 2));

    /// <summary>Two breaths of purring: noise and low tones pulsing about 25 times a second.
    /// It fades to silence at both ends, so the loop has no click.</summary>
    static double[] Purr()
    {
        var rnd = new Random(5);
        const double exhale = 1.5, inhale = 1.1;
        var data = new double[(int)((exhale + inhale) * 2 * Rate)];
        double phase = 0, low = 0, lower = 0;
        for (int i = 0; i < data.Length; i++)
        {
            double t = (double)i / Rate % (exhale + inhale);
            bool isOut = t < exhale;
            double part = isOut ? t / exhale : (t - exhale) / inhale;
            double breath = Math.Pow(Math.Sin(Math.PI * part), 0.5) * (isOut ? 1 : 0.6);
            phase += (isOut ? 26 : 23.5) * (1 + 0.03 * Math.Sin(i * 0.0007)) / Rate;
            double pulse = Math.Exp(-(phase % 1) * 5.5) * Math.Min(1, phase % 1 * 25);

            low += ((rnd.NextDouble() * 2 - 1) - low) * 0.075;          // two low-pass steps, about 500 Hz
            lower += (low - lower) * 0.075;
            double local = phase % 1 / 26;                              // seconds since the pulse
            double tone = Math.Sin(2 * Math.PI * 145 * local) * 0.35 + Math.Sin(2 * Math.PI * 290 * local) * 0.2;
            data[i] = Math.Tanh((lower * 5 + tone) * pulse * 5) * breath;   // squeezed: a purr has to be heard when quiet
        }
        return data;
    }
}

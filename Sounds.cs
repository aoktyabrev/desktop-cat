using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;

namespace DesktopCat;

public enum CatSound { Meow, Ask, Chirp }

/// <summary>Synthesizes the cat's voice into .wav files and plays them. A file with the same name
/// in the "sounds" folder next to the program replaces the built-in one.</summary>
public sealed class Sounds
{
    const int Rate = 44100;
    const string Version = "1";

    readonly Dictionary<CatSound, MediaPlayer> _voice = new();
    readonly MediaPlayer _purr = new();
    double _purrLevel;
    bool _purrPlaying;

    /// <summary>0..1, 0 = silent.</summary>
    public double Volume { get; set; } = 0.25;

    public Sounds()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopCat", "sounds-v" + Version);
        try { Generate(dir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }   // silent cat
        foreach (var s in Enum.GetValues<CatSound>()) _voice[s] = Open(new MediaPlayer(), dir, s.ToString().ToLowerInvariant());
        Open(_purr, dir, "purr");
        _purr.MediaEnded += (_, _) => { _purr.Position = TimeSpan.Zero; };
    }

    static MediaPlayer Open(MediaPlayer p, string dir, string name)
    {
        string own = Path.Combine(AppContext.BaseDirectory, "sounds", name + ".wav");
        p.Volume = 0;
        p.Open(new Uri(File.Exists(own) ? own : Path.Combine(dir, name + ".wav")));
        return p;
    }

    public void Play(CatSound s)
    {
        if (Volume <= 0 || !_voice.TryGetValue(s, out var p)) return;
        p.Volume = Volume;
        p.Stop();
        p.Play();
    }

    /// <summary>Called every frame; purring fades in and out.</summary>
    public void UpdatePurr(bool on, double dt)
    {
        double target = on ? Math.Min(1, Volume * 1.5) : 0;
        _purrLevel += (target - _purrLevel) * Math.Min(1, dt * 4);
        if (_purrLevel < 0.004 && !on)
        {
            if (_purrPlaying) { _purr.Pause(); _purrPlaying = false; }
            return;
        }
        _purr.Volume = _purrLevel;
        if (!_purrPlaying && Volume > 0) { _purr.Play(); _purrPlaying = true; }
    }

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

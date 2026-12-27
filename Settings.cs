using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace DesktopCat;

/// <summary>Saved between runs.</summary>
public sealed class Settings
{
    public double Size { get; set; } = 1.3;
    public string Coat { get; set; } = "ginger";
    public string Name { get; set; } = "";      // "": not given
    public string Temper { get; set; } = "usual";
    public bool SecondCat { get; set; }
    public string SecondCoat { get; set; } = "gray";
    public string SecondName { get; set; } = "";
    public string SecondTemper { get; set; } = "usual";
    public double Bond { get; set; }            // affection of the cats, 0..1
    public double SecondBond { get; set; }
    public DateTime? LastSeen { get; set; }     // UTC
    public double Volume { get; set; } = 0.08;
    public bool HuntCursor { get; set; } = true;
    public bool ClimbWindows { get; set; } = true;
    public bool PlayWithIcons { get; set; } = true;
    public bool Ball { get; set; } = true;
    public bool Bowl { get; set; } = true;
    public double? BowlX { get; set; }
    public bool Box { get; set; } = true;
    public double? BoxX { get; set; }
    public bool Backdrop { get; set; }
    public Season Season { get; set; }
    public Weather Weather { get; set; }
    public DayPart DayPart { get; set; }
    public Town? Town { get; set; }
    public int BirthDay { get; set; }           // 0: not given
    public int BirthMonth { get; set; }
    public int Snowman { get; set; }
    public double SnowmanSize { get; set; } = 1;

    [System.Text.Json.Serialization.JsonIgnore]
    public (int Day, int Month)? Birthday
    {
        get => BirthMonth is >= 1 and <= 12 && BirthDay >= 1 && BirthDay <= DateTime.DaysInMonth(2024, BirthMonth) ? (BirthDay, BirthMonth) : null;
        set => (BirthDay, BirthMonth) = value ?? (0, 0);
    }

    /// <summary>The names of the cats, for the tray icon.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Names => (Name, SecondCat ? SecondName : "") switch
    {
        ("", "") => SecondCat ? "Кошки" : "Кошка",
        (var a, "") => a,
        ("", var b) => b,
        var (a, b) => $"{a} и {b}"
    };

    public Cat MakeFirst() => new() { Coat = DesktopCat.Coat.Find(Coat), Temper = DesktopCat.Temper.Find(Temper), Bond = Bond };
    public Cat MakeSecond() => new() { Coat = DesktopCat.Coat.Find(SecondCoat), Temper = DesktopCat.Temper.Find(SecondTemper), Bond = SecondBond };

    /// <summary>What the cats have learned about the user since the last time.</summary>
    public void Remember(Household home)
    {
        Bond = home.First.Bond;
        if (home.Second is Cat c) SecondBond = c.Bond;
        LastSeen = home.Presence.Last ?? LastSeen;
    }

    string _file = "";

    public static string DefaultFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopCat", "settings.json");

    public static Settings Load(string file)
    {
        Settings s;
        try { s = File.Exists(file) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(file)) ?? new() : new(); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { s = new(); }
        s._file = file;
        s.Bond = double.IsFinite(s.Bond) ? Math.Clamp(s.Bond, 0, 1) : 0;
        s.SecondBond = double.IsFinite(s.SecondBond) ? Math.Clamp(s.SecondBond, 0, 1) : 0;
        (s.Name, s.SecondName) = (NameDialog.Clean(s.Name), NameDialog.Clean(s.SecondName));
        s.Size = double.IsFinite(s.Size) ? Math.Clamp(s.Size, 0.5, 3) : 1.3;
        s.Volume = double.IsFinite(s.Volume) ? Math.Clamp(s.Volume, 0, 1) : 0.08;
        if (s.Town is Town t && !(t.Name is not null && Math.Abs(t.Latitude) <= 90 && Math.Abs(t.Longitude) <= 180)) s.Town = null;
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(_file + ".tmp", _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // the cat lives on without it
    }
}

/// <summary>Start with Windows, for the current user only.</summary>
public sealed class Autostart(string key = @"Software\Microsoft\Windows\CurrentVersion\Run")
{
    const string Name = "DesktopCat";
    static string Command => $"\"{Environment.ProcessPath}\"";

    public bool Enabled
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(key);
            return string.Equals(k?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(key);
            if (value) k.SetValue(Name, Command); else k.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}

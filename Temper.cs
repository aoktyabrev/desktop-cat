using System.Collections.Generic;
using System.Linq;

namespace DesktopCat;

/// <summary>Character of a cat: how much more or less often than usual it does things. 1 is the usual cat.</summary>
public sealed record Temper(string Id, string Name)
{
    public double Sleepy { get; init; } = 1;        // sleep, lounging, lying belly up
    public double Tiring { get; init; } = 1;        // how fast the energy goes
    public double Playful { get; init; } = 1;       // ball, dashes, tail, prey; how fast it gets bored
    public double Hunting { get; init; } = 1;       // how quickly the cursor tempts it
    public double Climbing { get; init; } = 1;
    public double Mischief { get; init; } = 1;      // icons, claws, mock fights
    public double Tender { get; init; } = 1;        // comes for attention, cuddles; how fast it feels lonely
    public double Hiding { get; init; } = 1;        // love of the box
    public double BellyPatience { get; init; } = 3; // seconds of rubbing before the trap shuts
    public bool Timid { get; init; }                // runs away from a quick cursor

    public static readonly IReadOnlyList<Temper> All = new Temper[]
    {
        new("usual", "Обычный"),
        new("lazy", "Лентяйка") { Sleepy = 3, Tiring = 1.5, Playful = 0.35, Hunting = 0.4, Climbing = 0.5, Mischief = 0.4, BellyPatience = 6 },
        new("rascal", "Хулиганка") { Sleepy = 0.5, Tiring = 0.7, Playful = 1.8, Hunting = 1.8, Climbing = 1.6, Mischief = 2.5, Tender = 0.5, BellyPatience = 1.2 },
        new("tender", "Ласковая") { Mischief = 0.6, Hunting = 0.7, Tender = 1.8, BellyPatience = double.PositiveInfinity },
        new("timid", "Трусишка") { Playful = 0.8, Hunting = 0.3, Climbing = 0.7, Mischief = 0.4, Hiding = 3, Timid = true },
    };

    public static Temper Find(string? id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];
}

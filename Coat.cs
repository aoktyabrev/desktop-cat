using System.Collections.Generic;
using System.Linq;

namespace DesktopCat;

/// <summary>Colours of the cat. Optional brushes switch the matching marks on.</summary>
public sealed class Coat
{
    public string Id { get; }
    public string Name { get; }
    public Brush Fur { get; private init; } = null!;
    public Brush FurFar { get; private init; } = null!;     // legs on the far side
    public Brush Line { get; private init; } = null!;
    public Brush Fold { get; private init; } = null!;       // soft inner line of the haunch
    public Brush Belly { get; private init; } = null!;
    public Brush Muzzle { get; private init; } = null!;
    public Brush Paw { get; private init; } = null!;
    public Brush PawFar { get; private init; } = null!;
    public Brush Tail { get; private init; } = null!;
    public Brush TailTip { get; private init; } = null!;
    public Brush EarLeft { get; private init; } = null!;
    public Brush EarRight { get; private init; } = null!;
    public Brush Iris { get; private init; } = null!;
    public Brush? Stripes { get; private init; }
    public Brush? Mask { get; private init; }
    public Ramp? MaskRamp { get; private init; }
    public Brush Brow { get; private init; } = null!;
    public Brush? PatchA { get; private init; }
    public Brush? PatchB { get; private init; }

    Coat(string id, string name) { Id = id; Name = name; }

    static Brush B(string hex) => new(hex);

    static Coat Make(string id, string name, string fur, string furFar, string line, string fold, string light, string lightFar,
        string iris, string? stripes = null, string? paw = null, string? pawFar = null, string? tail = null, string? tip = null,
        string? ears = null, string? earRight = null, string? muzzle = null, string? mask = null, string? patchA = null, string? patchB = null) =>
        new(id, name)
        {
            Fur = B(fur), FurFar = B(furFar), Line = B(line), Fold = B(fold), Belly = B(light), Muzzle = B(muzzle ?? light),
            Paw = B(paw ?? light), PawFar = B(pawFar ?? lightFar), Tail = B(tail ?? fur), TailTip = B(tip ?? stripes ?? tail ?? fur),
            EarLeft = B(ears ?? fur), EarRight = B(earRight ?? ears ?? fur), Iris = B(iris),
            Stripes = stripes is null ? null : B(stripes), Brow = B(light).Faded(0.6),
            Mask = mask is null ? null : B(mask), MaskRamp = mask is null ? null : new Ramp((0, B(mask), 1), (0.6, B(mask), 0.95), (1, B(mask), 0)),
            PatchA = patchA is null ? null : B(patchA), PatchB = patchB is null ? null : B(patchB)
        };

    public static readonly IReadOnlyList<Coat> All = new[]
    {
        Make("ginger", "Рыжая полосатая", "#F2A14A", "#D98836", "#6B3A17", "#C96F22", "#FFF6E8", "#E9DAC4", "#8CC152", stripes: "#C96F22"),
        Make("gray", "Серая полосатая", "#A9B0B8", "#8C949D", "#3B4148", "#6B737C", "#F4F5F6", "#D5D8DB", "#E0B23C", stripes: "#6B737C"),
        Make("black", "Чёрная", "#4B4B57", "#3B3B45", "#17171D", "#33333C", "#585865", "#454550", "#E8C53A"),
        Make("tuxedo", "Чёрно-белая", "#4B4B57", "#3B3B45", "#17171D", "#33333C", "#FAFAFA", "#D8D8DC", "#8CC152", tip: "#FAFAFA"),
        Make("white", "Белая", "#FBF8F3", "#E2DCD2", "#6E6259", "#D3CABD", "#FFFFFF", "#EDE8DF", "#5AA9E6"),
        Make("siamese", "Сиамская", "#F1E3CB", "#D9C8AC", "#3A2A22", "#CDB795", "#FBF3E4", "#E5D8C2", "#4FA3E8",
            paw: "#7A5A48", pawFar: "#634737", tail: "#7A5A48", ears: "#7A5A48", muzzle: "#8A6754", mask: "#8A6754"),
        Make("calico", "Трёхцветная", "#FFF8EE", "#E8DCCB", "#4A3527", "#DCCBB5", "#FFFFFF", "#EDE3D5", "#8CC152",
            tail: "#F2A14A", tip: "#4A4038", ears: "#F2A14A", earRight: "#4A4038", patchA: "#F2A14A", patchB: "#4A4038"),
    };

    public static Coat Find(string? id) => All.FirstOrDefault(c => c.Id == id) ?? All[0];
}

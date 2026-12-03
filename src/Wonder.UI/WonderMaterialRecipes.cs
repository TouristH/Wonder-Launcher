// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Collections.Immutable;
using static Wonder.UI.MaterialTone;

namespace Wonder.UI;

public sealed class WonderMaterialRecipes
{
    private static readonly WonderMaterialRecipes DarkTheme = new(false);
    private static readonly WonderMaterialRecipes LightTheme = new(true);

    public static WonderMaterialRecipes ForTheme(bool light) => light ? LightTheme : DarkTheme;
    public MaterialDescriptor DesktopBackdrop { get; }
    public MaterialDescriptor MatteMetal { get; }
    public MaterialDescriptor FrostedPanel { get; }
    public MaterialDescriptor FrostedCard { get; }
    public MaterialDescriptor RaisedCard { get; }
    public MaterialDescriptor ActiveFace { get; }
    public MaterialDescriptor HoverFace { get; }

    private WonderMaterialRecipes(bool light)
    {
        var glow = new MaterialTint(Accent, Silver, light ? .04 : .12);
        DesktopBackdrop = new([
            Fill(Diagonal([
                new(0, new(Background, Accent, light ? .24 : .27)),
                new(.48, new(Background, Steel, .12)),
                new(1, new(Background, Steel, light ? .39 : .37))
            ]), Background),
            new(MaterialLayerRole.Overlay, new MaterialPaint.Radial(new(.21, -.90), 1.25, 2.05, [
                new(0, glow with { Alpha = 0 }), new(.68, glow with { Alpha = 0 }),
                new(.75, glow with { Alpha = 12 }), new(.80, glow with { Alpha = 50 }),
                new(.845, glow with { Alpha = (byte)(light ? 76 : 89) }),
                new(.90, glow with { Alpha = 44 }), new(1, glow with { Alpha = 0 })
            ]))
        ]);
        MatteMetal = new([
            Fill(new MaterialPaint.Linear(new(0, 0), new(0, 1), [
                new(0, new(Header, Steel, light ? .29 : .42)),
                new(.06, new(Header, Silver, light ? .47 : .16)),
                new(.52, new(Header, Steel, .13)), new(1, new(Header))
            ]), Header)
        ]);
        FrostedPanel = new([
            Fill(Diagonal([
                new(0, new(Frost, Alpha: 211)), new(.45, new(Surface, Alpha: (byte)(light ? 174 : 166))),
                new(1, new(Surface, Steel, .08, 155))
            ]), Surface)
        ]);
        var card = Diagonal([
            new(0, new(Frost, Accent, light ? .035 : .055, 250)), new(.5, new(Surface, Alpha: 240)),
            new(1, new(Surface, Steel, light ? .12 : .065, 244))
        ]);
        var rim = Diagonal([
            new(0, light ? new(White) : new(Surface, Silver, .41)),
            new(.32, new(Surface, Steel, light ? .37 : .22)), new(.7, new(Background, Steel, .24)),
            new(1, new(Surface, Silver, light ? .64 : .33))
        ]);
        FrostedCard = new([Fill(card, Surface), Edge(rim, Line)]);
        RaisedCard = new([Fill(card, Raised), Edge(rim, Line)]);

        var face = Diagonal([
            new(0, new(Surface, Accent, light ? .17 : .30)), new(.3, new(Surface, Accent, light ? .07 : .16)),
            new(.66, new(Surface, Accent, .09)), new(1, new(Surface, Steel, light ? .17 : .22))
        ]);
        var bright = light ? Header : White;
        var activeRim = Diagonal([
            new(0, new(Accent, bright, light ? .23 : .65)), new(.33, new(Accent)),
            new(.7, new(Accent, Steel, .46)), new(1, new(Accent, bright, .22))
        ]);
        ActiveFace = new([Fill(face, Active), Edge(activeRim, Emphasis)]);
        HoverFace = new([Fill(face, Hover), Edge(activeRim, LineStrong)]);
    }

    private static MaterialPaint.Linear Diagonal(ImmutableArray<MaterialStop> stops)
        => new(new(0, 0), new(1, 1), stops);

    private static MaterialLayer Fill(MaterialPaint paint, MaterialTone fallback)
        => new(MaterialLayerRole.Fill, paint, new(new(fallback)));

    private static MaterialLayer Edge(MaterialPaint paint, MaterialTone fallback)
        => new(MaterialLayerRole.Edge, paint, new(new(fallback)));
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Presentation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AndiGenerator.UI;

/// <summary>
/// Der Verlauf eines Ziels auf der Seite „Ihr Plan“ als kleine Treppe: links der erste Plan, rechts jetzt, unten null. Je tiefer sie
/// rechts endet, desto besser. Ganz am Anfang sinkt fast alles in Sekunden; die Zeit ist deshalb gestaucht (Wurzel), sonst stünde
/// links nur ein Strich.
/// </summary>
public sealed class Zielkurve : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Punkte"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<Zielpunkt>?> PunkteProperty =
        AvaloniaProperty.Register<Zielkurve, IReadOnlyList<Zielpunkt>?>(nameof(Punkte));

    /// <summary>Definiert die Eigenschaft <see cref="Ende"/>.</summary>
    public static readonly StyledProperty<TimeSpan> EndeProperty = AvaloniaProperty.Register<Zielkurve, TimeSpan>(nameof(Ende));

    static Zielkurve() => AffectsRender<Zielkurve>(PunkteProperty, EndeProperty);

    /// <summary>Holt oder setzt die Punkte (der älteste zuerst).</summary>
    public IReadOnlyList<Zielpunkt>? Punkte
    {
        get => GetValue(PunkteProperty);
        set => SetValue(PunkteProperty, value);
    }

    /// <summary>Holt oder setzt die Rechenzeit am rechten Rand.</summary>
    public TimeSpan Ende
    {
        get => GetValue(EndeProperty);
        set => SetValue(EndeProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        const double Rand = 3;
        var flaeche = new Rect(Bounds.Size);
        IReadOnlyList<Zielpunkt> punkte = Punkte ?? [];
        if (punkte.Count == 0 || flaeche.Width <= 2 * Rand || flaeche.Height <= 2 * Rand)
        {
            return;
        }

        TimeSpan beginn = punkte[0].Zeit;
        double dauer = Math.Max(1, (Ende - beginn).TotalSeconds);
        double hoechst = Math.Max(1, punkte.Max(p => p.Wert));
        double X(TimeSpan zeit) => Rand + ((flaeche.Width - (2 * Rand)) * Math.Sqrt(Math.Clamp((zeit - beginn).TotalSeconds / dauer, 0, 1)));
        double Y(int wert) => flaeche.Height - Rand - ((flaeche.Height - (2 * Rand)) * wert / hoechst);

        // Die Nulllinie: Dort ist das Ziel erreicht.
        context.DrawLine(new Pen(Pinsel.Farbe("Linie"), 1), new Point(Rand, Y(0)), new Point(flaeche.Width - Rand, Y(0)));
        var ende = new Point(flaeche.Width - Rand, Y(punkte[^1].Wert));
        var linie = new StreamGeometry();
        using (StreamGeometryContext g = linie.Open())
        {
            g.BeginFigure(new Point(Rand, Y(punkte[0].Wert)), false);
            for (int i = 1; i < punkte.Count; i++)
            {
                double x = X(punkte[i].Zeit);
                g.LineTo(new Point(x, Y(punkte[i - 1].Wert)));
                g.LineTo(new Point(x, Y(punkte[i].Wert)));
            }

            g.LineTo(ende);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(Pinsel.Farbe("Akzent"), 1.6), linie);
        context.DrawEllipse(Pinsel.Farbe("Akzent"), null, ende, 2.6, 2.6);
    }
}

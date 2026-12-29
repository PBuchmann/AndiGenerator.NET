// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Presentation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AndiGenerator.UI;

/// <summary>Je Rechenkern eine Linie über die letzte Minute, die sich dem besten Plan (grüne Linie unten) nähert; rechts sein Stand jetzt als Punkt.</summary>
public sealed class Suchspurzeichnung : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Bild"/>.</summary>
    public static readonly StyledProperty<Suchspurbild?> BildProperty = AvaloniaProperty.Register<Suchspurzeichnung, Suchspurbild?>(nameof(Bild));

    private const double Rand = 5;

    private static readonly IBrush[] Toene = [Brush.Parse("#1D5FA8"), Brush.Parse("#5A8FC9"), Brush.Parse("#3B77A0"), Brush.Parse("#7FB0C9"), Brush.Parse("#5B6470"), Brush.Parse("#9DA9B8")];

    static Suchspurzeichnung() => AffectsRender<Suchspurzeichnung>(BildProperty);

    /// <summary>Holt oder setzt, was gezeichnet wird.</summary>
    public Suchspurbild? Bild
    {
        get => GetValue(BildProperty);
        set => SetValue(BildProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        double breite = Bounds.Width - (2 * Rand);
        double hoehe = Bounds.Height - (2 * Rand);
        if (Bild is not { } bild || breite <= 0 || hoehe <= 0)
        {
            return;
        }

        double Y(double abstand) => Rand + (hoehe * (1 - Suchspurbild.Hoehe(abstand)));
        context.DrawLine(new Pen(Pinsel.Farbe("Gut"), 1.6), new Point(Rand, Y(0)), new Point(Rand + breite, Y(0)));
        for (int k = 0; k < bild.Kerne.Count; k++)
        {
            IReadOnlyList<double> werte = bild.Kerne[k];
            IBrush ton = Toene[k % Toene.Length];
            double X(int i) => Rand + (breite * (1 - (bild.Alter[i] / bild.Dauer)));
            var stift = new Pen(ton, 1.1);
            for (int i = 1; i < werte.Count; i++)
            {
                if (!double.IsNaN(werte[i - 1]) && !double.IsNaN(werte[i]))
                {
                    context.DrawLine(stift, new Point(X(i - 1), Y(werte[i - 1])), new Point(X(i), Y(werte[i])));
                }
            }

            if (werte.Count > 0 && !double.IsNaN(werte[^1]))
            {
                context.DrawEllipse(ton, null, new Point(X(werte.Count - 1), Y(werte[^1])), 2.8, 2.8);
            }
        }
    }
}

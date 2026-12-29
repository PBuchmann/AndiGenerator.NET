// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Presentation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AndiGenerator.UI;

/// <summary>Was eine Mannschaft zusammen trifft, als kleine Säule: von unten Feinschliff, Güte, Wünsche und Pflicht in ihren Farben.</summary>
public sealed class Lastsaeule : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Anteile"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<double>?> AnteileProperty = AvaloniaProperty.Register<Lastsaeule, IReadOnlyList<double>?>(nameof(Anteile));

    static Lastsaeule() => AffectsRender<Lastsaeule>(AnteileProperty);

    /// <summary>Holt oder setzt je Gruppe den Anteil an der ganzen Höhe.</summary>
    public IReadOnlyList<double>? Anteile
    {
        get => GetValue(AnteileProperty);
        set => SetValue(AnteileProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        // Durchsichtig, damit der Hinweis auch neben der Säule erscheint.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        double y = Bounds.Height;
        IReadOnlyList<double> anteile = Anteile ?? [];
        for (int i = anteile.Count - 1; i >= 0; i--)
        {
            double hoehe = anteile[i] * Bounds.Height;
            y -= hoehe;
            context.DrawRectangle(Zielfarben.Mitte((Zielart)i), null, new Rect(0, y, Bounds.Width, hoehe));
        }
    }
}

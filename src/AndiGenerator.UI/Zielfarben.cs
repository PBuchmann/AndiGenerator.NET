// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Presentation;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace AndiGenerator.UI;

/// <summary>
/// Die Farben der Ziele auf der Seite „Ihr Plan“: Pflicht rot, Wünsche violett, Güte blau, Feinschliff orange; je Ziel eine Stufe, in der
/// Kurve und in der Tabelle dieselbe.
/// </summary>
public static class Zielfarben
{
    private static readonly Dictionary<Zielart, IBrush[]> Stufen = new()
    {
        [Zielart.Pflicht] = Pinsel("#B3261E", "#D0574B", "#8E1B12", "#E38E85", "#F0BDB7"),
        [Zielart.Wunsch] = Pinsel("#5B3A8C", "#0F7B70", "#A98BD0", "#C2588F", "#7FB5AE", "#D8A9C6"),
        [Zielart.Guete] = Pinsel("#1D5FA8", "#74A9DC", "#0E8FB3", "#C5D8EE", "#3B77A0", "#7FB0C9"),
        [Zielart.Feinschliff] = Pinsel("#C2570C", "#EDAE58", "#B9A36B", "#F3CFA3", "#8A6B45", "#BFA27C", "#D8C4A8"),
        [Zielart.Verteilung] = Pinsel("#8A8F96"),
    };

    /// <summary>Holt den Umwandler von einer <see cref="Zielfarbe"/> in ihren Pinsel.</summary>
    public static IValueConverter Farbe { get; } = new FuncValueConverter<Zielfarbe, IBrush>(Von);

    /// <summary>Holt den Umwandler von einer <see cref="Zielfarbe"/> in einen hellen Grund für dunkle Schrift.</summary>
    public static IValueConverter Hell { get; } = new FuncValueConverter<Zielfarbe, IBrush>(f => new ImmutableSolidColorBrush(((ISolidColorBrush)Von(f)).Color, 0.35));

    /// <summary>Holt den Umwandler von einer Gruppe in die Farbe ihrer Überschrift.</summary>
    public static IValueConverter Ueberschrift { get; } = new FuncValueConverter<Zielart, IBrush>(Schrift);

    /// <summary>Holt den Umwandler von einem Kästchen in seinen Grund: je öfter, desto dunkler.</summary>
    public static IValueConverter Grund { get; } = new FuncValueConverter<Zielzelle?, IBrush>(z => z is not { Anzahl: > 0 }
        ? new ImmutableSolidColorBrush(Color.Parse("#F4F3EF"))
        : new ImmutableSolidColorBrush(Ton(z.Farbe), Deckkraft(z)));

    /// <summary>Holt den Umwandler von einem Kästchen in seine Schrift: weiß auf dunklem Grund.</summary>
    public static IValueConverter Schriftfarbe { get; } = new FuncValueConverter<Zielzelle?, IBrush>(z => z switch
    {
        null or { Anzahl: 0 } => Brushes.DimGray,
        _ when Helligkeit(Ton(z.Farbe), Deckkraft(z)) < 0.42 => Brushes.White,
        _ => Brushes.Black,
    });

    /// <summary>Der Pinsel eines Ziels.</summary>
    /// <param name="farbe">Seine Farbe.</param>
    /// <returns>Der Pinsel.</returns>
    public static IBrush Von(Zielfarbe farbe)
    {
        IBrush[] stufen = Stufen[farbe.Art];
        return stufen[farbe.Nummer % stufen.Length];
    }

    /// <summary>Der mittlere Farbton einer Gruppe.</summary>
    /// <param name="art">Die Gruppe.</param>
    /// <returns>Der Pinsel.</returns>
    public static IBrush Mitte(Zielart art) => Stufen[art][art is Zielart.Guete or Zielart.Verteilung ? 0 : 1];

    /// <summary>Der dunkle Ton einer Gruppe, lesbar als Schrift.</summary>
    /// <param name="art">Die Gruppe.</param>
    /// <returns>Der Pinsel.</returns>
    public static IBrush Schrift(Zielart art) => Stufen[art][art == Zielart.Pflicht ? 1 : 0];

    private static Color Ton(Zielfarbe farbe) => ((ISolidColorBrush)Von(farbe)).Color;

    private static double Deckkraft(Zielzelle zelle) => 0.14 + (0.68 * zelle.Staerke);

    /// <summary>Wie hell eine Farbe auf weißem Grund wirkt (0 bis 1).</summary>
    private static double Helligkeit(Color farbe, double deckkraft) =>
        1 - (deckkraft * (1 - (((0.299 * farbe.R) + (0.587 * farbe.G) + (0.114 * farbe.B)) / 255)));

    private static IBrush[] Pinsel(params string[] farben) => [.. farben.Select(f => (IBrush)new ImmutableSolidColorBrush(Color.Parse(f)))];
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Presentation;
using AndiGenerator.Rendering;
using Avalonia.Media;

namespace AndiGenerator.UI;

/// <summary>
/// Setzt die festen Farben der Diagramme für das Fenster hinter einem Ziel um (Peter, 29.12.2026: „an die Hauptseite anpassen“): Verstöße
/// bekommen die Farbe ihres Ziels, Heimspiele ein neutrales Grau, damit Blau nicht nach „Güte“ aussieht. Grün bleibt für das, was passt.
/// </summary>
/// <param name="Flaechen">Farben von Flächen und Linien.</param>
/// <param name="Schriften">Farben von Texten; helle Töne wären darin nicht lesbar.</param>
internal sealed record Farbumsetzung(IReadOnlyDictionary<Farbe, Farbe> Flaechen, IReadOnlyDictionary<Farbe, Farbe> Schriften)
{
    private static readonly Farbe Neutral = new(0x5B, 0x64, 0x70);
    private static readonly Farbe Orange = new(0xD9, 0x77, 0x06);
    private static readonly Farbe OrangeSchrift = new(0x9A, 0x34, 0x12);

    /// <summary>Bildet die Umsetzung für ein Diagramm.</summary>
    /// <param name="bild">Das Bild mit Kriterium und Farben.</param>
    /// <returns>Die Umsetzung, oder <c>null</c>, wenn das Ziel keine Farbe hat.</returns>
    public static Farbumsetzung? Fuer(Plandiagramm? bild)
    {
        if (bild is not { Kriterium: { } k } || !bild.Farben.TryGetValue(k, out Zielfarbe ziel))
        {
            return null;
        }

        // Pausen und enge Spiele stehen in einem Diagramm; dort behält jedes seine eigene Farbe, sonst ist Orange die schwächere Stufe.
        bool verteilung = k is Kostenkriterium.Spielverteilung or Kostenkriterium.DreiTageAbstand;
        Zielfarbe eng = verteilung && bild.Farben.TryGetValue(Kostenkriterium.DreiTageAbstand, out Zielfarbe e) ? e : ziel;
        Zielfarbe pause = verteilung && bild.Farben.TryGetValue(Kostenkriterium.Spielverteilung, out Zielfarbe p) ? p : ziel;

        // Blasse Töne gehen auf Weiß unter: Dann steht der dunkle Ton der Gruppe für die stärkere Stufe und der eigene für die schwächere.
        bool blass = !verteilung && Hell(Ton(eng));
        Farbe voll = blass ? Schrift(eng) : Ton(eng);
        return new Farbumsetzung(
            new Dictionary<Farbe, Farbe>
            {
                [Farbe.Schlecht] = voll,
                [Orange] = verteilung || blass ? Ton(pause) : Heller(voll, 0.5),
                [new Farbe(0xE8, 0xAA, 0x9E)] = Heller(voll, 0.5),
                [new Farbe(0xF4, 0xCF, 0xC6)] = Heller(voll, 0.25),
                [new Farbe(0xFB, 0xEA, 0xE8)] = Heller(voll, 0.15),
                [new Farbe(0xE8, 0xF0, 0xFA)] = Farbe.Flaeche,
                [Farbe.Akzent] = Neutral,
            },
            new Dictionary<Farbe, Farbe>
            {
                [Farbe.Schlecht] = Schrift(ziel),
                [Orange] = Schrift(pause),
                [OrangeSchrift] = Schrift(pause),
                [Farbe.Akzent] = Neutral,
            });
    }

    /// <summary>Der Ton eines Ziels als Farbe der Zeichenfläche.</summary>
    /// <param name="ziel">Die Farbe des Ziels.</param>
    /// <returns>Der Ton.</returns>
    public static Farbe Ton(Zielfarbe ziel) => Aus(Zielfarben.Von(ziel));

    private static Farbe Schrift(Zielfarbe ziel) => Aus(Zielfarben.Schrift(ziel.Art));

    private static Farbe Aus(IBrush pinsel) => ((ISolidColorBrush)pinsel).Color is var c ? new Farbe(c.R, c.G, c.B) : default;

    private static bool Hell(Farbe f) => (0.3 * f.R) + (0.59 * f.G) + (0.11 * f.B) > 170;

    private static Farbe Heller(Farbe f, double anteil)
    {
        byte Mischen(byte wert) => (byte)Math.Round((wert * anteil) + (255 * (1 - anteil)));
        return new Farbe(Mischen(f.R), Mischen(f.G), Mischen(f.B));
    }
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Kern;

namespace AndiGenerator.Presentation;

/// <summary>
/// Sammelt, was die Rechenkerne tun, damit man sieht, dass gerechnet wird, auch wenn lange kein besserer Plan kommt (Peter, 29.12.2026: Sonst
/// bricht man zu früh ab). Es sind echte Stände der Suche, keine Zierde: Steht das Bild, steht auch die Suche.
/// </summary>
public sealed class Suchspur
{
    /// <summary>So viele Sekunden zeigt das Bild.</summary>
    private const double Dauer = 60;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private readonly List<(TimeSpan Zeit, Suchbewegung Stand)> messungen = [];

    /// <summary>Nimmt eine Messung auf.</summary>
    /// <param name="zeit">Die Rechenzeit.</param>
    /// <param name="stand">Was die Suche gerade tut.</param>
    /// <returns>Das Bild dazu.</returns>
    public Suchspurbild Aufnehmen(TimeSpan zeit, Suchbewegung stand)
    {
        ArgumentNullException.ThrowIfNull(stand);
        if (messungen.Count == 0 || zeit > messungen[^1].Zeit)
        {
            messungen.Add((zeit, stand));
            messungen.RemoveAll(m => (zeit - m.Zeit).TotalSeconds > Dauer);
        }

        // Gemessen am jetzigen besten Plan: Wird er besser, rücken die alten Linien nach oben.
        double bester = stand.Bester;
        double[][] kerne = [.. stand.Kerne.Select((_, i) => messungen.Select(m => bester > 0 && i < m.Stand.Kerne.Count && m.Stand.Kerne[i] > 0 ? (m.Stand.Kerne[i] / bester) - 1 : double.NaN).ToArray())];
        (TimeSpan Zeit, Suchbewegung Stand) davor = messungen[Math.Max(0, messungen.Count - 11)];
        double sekunden = (zeit - davor.Zeit).TotalSeconds;
        string tempo = sekunden > 0 ? ", " + Zahl((stand.Plaene - davor.Stand.Plaene) / sekunden) + " je Sekunde" : string.Empty;
        string anlaeufe = stand.Versuche == 1 ? "1 Anlauf" : stand.Versuche.ToString("N0", Deutsch) + " Anläufe";
        return new Suchspurbild(kerne, [.. messungen.Select(m => (zeit - m.Zeit).TotalSeconds)], Dauer, $"{(kerne.Length == 1 ? "1 Kern" : kerne.Length + " Kerne")} · {Zahl(stand.Plaene)} Pläne geprüft{tempo} · {anlaeufe}");
    }

    private static string Zahl(double n) => n switch
    {
        >= 1e9 => (n / 1e9).ToString("N2", Deutsch) + " Mrd.",
        >= 1e6 => (n / 1e6).ToString("N1", Deutsch) + " Mio.",
        _ => n.ToString("N0", Deutsch),
    };
}

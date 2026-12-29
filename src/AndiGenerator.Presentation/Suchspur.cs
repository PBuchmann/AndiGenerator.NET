// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Kern;

namespace AndiGenerator.Presentation;

/// <summary>
/// Zeigt, was die Rechenkerne tun, damit man sieht, dass gerechnet wird, auch wenn lange kein besserer Plan kommt (Peter, 29.12.2026: Sonst
/// bricht man zu früh ab): je Kern ein Balken für seinen Versuch und je beendetem Versuch ein Punkt. Es sind echte Stände der Suche.
/// </summary>
public static class Suchspur
{
    /// <summary>So viele beendete Versuche zeigt das Bild höchstens.</summary>
    private const int Hoechstens = 60;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Bildet die Anzeige.</summary>
    /// <param name="stand">Was die Suche gerade tut.</param>
    /// <param name="loeser">Ob daneben der Löser rechnet; er nimmt den Balken Rechenzeit, sie laufen dann langsamer.</param>
    /// <returns>Das Bild.</returns>
    public static Suchspurbild Bilden(Suchbewegung stand, bool loeser)
    {
        ArgumentNullException.ThrowIfNull(stand);
        int gesamt = stand.Versuche.Count;
        int besser = stand.Versuche.Count(b => b);
        int weg = Math.Max(0, gesamt - Hoechstens);
        return new Suchspurbild(
            [.. stand.Kerne.Select((k, i) => new Kernbalken(100 * k, string.Create(Deutsch, $"Rechenkern {i + 1}: Versuch zu {100 * k:0} % fertig")))],
            [.. stand.Versuche.Skip(weg).Select((b, i) => new Versuchspunkt(b, $"Versuch {weg + i + 1}: {(b ? "fand einen besseren Plan" : "fand keinen besseren Plan")}"))],
            Zahl(stand.Plaene) + " Pläne geprüft" + (loeser ? " · daneben rechnet der Löser, dann laufen die Balken langsamer" : string.Empty),
            Bilanz(gesamt, besser));
    }

    private static string Bilanz(int gesamt, int besser) => (gesamt, besser) switch
    {
        (0, _) => string.Empty,
        (1, 0) => "1 Versuch beendet, ohne besseren Plan",
        (1, _) => "1 Versuch beendet, mit besserem Plan",
        (_, 0) => $"{gesamt} Versuche beendet, keiner mit besserem Plan",
        _ => $"{gesamt} Versuche beendet, {besser} mit besserem Plan",
    };

    private static string Zahl(double n) => n switch
    {
        >= 1e9 => (n / 1e9).ToString("N2", Deutsch) + " Mrd.",
        >= 1e6 => (n / 1e6).ToString("N1", Deutsch) + " Mio.",
        >= 1e4 => (1000 * Math.Round(n / 1000)).ToString("N0", Deutsch),
        _ => n.ToString("N0", Deutsch),
    };
}

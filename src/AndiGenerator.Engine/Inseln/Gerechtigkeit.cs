// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Wie gleichmäßig sich die Verstöße auf die Mannschaften verteilen (Peter, 25.12.2026: „ein guter für alle Mannschaften gerechter Plan“).
/// Jede Mannschaft hat eine Last aus allen ihren Verstößen; der Zuschlag ist das Doppelte der Standardabweichung der Lasten. Er zählt im
/// Feinschliff, also nur zwischen Plänen mit gleich vielen Verstößen bei Pflicht, Wünschen und Vorgaben.
/// </summary>
public static class Gerechtigkeit
{
    private const double Faktor = 2;

    private const double FaktorMeinl = 0.5;

    /// <summary>Was ein Verstoß zur Last einer Mannschaft beiträgt, gemessen an einem Tag zu langer Pause.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="meinl">Nach den Preisen des Meinl-Generators (<see cref="Meinlwertung"/>).</param>
    /// <returns>Der Beitrag; 0, wenn es nicht je Mannschaft zählt.</returns>
    public static int Last(Kostenkriterium k, Meinlwerte meinl = Meinlwerte.Nein) => k switch
    {
        Kostenkriterium.VereinsinterneSpieleAmAnfang => 0,
        _ when !Stufeneinteilung.HatAnzahl(k) => 0,
        _ when meinl != Meinlwerte.Nein => Meinlwertung.Preis(k, meinl),
        Kostenkriterium.WechselFenster or Kostenkriterium.Spielverteilung or Kostenkriterium.AbstandHeimAuswaerts => Stufeneinteilung.Feingewicht(k),
        _ => 20,
    };

    /// <summary>Der Zuschlag für eine ungleiche Verteilung, gemessen in Tagen zu langer Pause.</summary>
    /// <param name="lasten">Die Lasten der Mannschaften.</param>
    /// <param name="wieMeinl">Wie der Meinl-Generator: die halbe Standardabweichung statt der doppelten.</param>
    /// <returns>Der Zuschlag; 0, wenn alle gleich belastet sind.</returns>
    public static int Zuschlag(ReadOnlySpan<int> lasten, bool wieMeinl = false)
    {
        if (lasten.Length == 0)
        {
            return 0;
        }

        double summe = 0;
        double quadrate = 0;
        foreach (int last in lasten)
        {
            summe += last;
            quadrate += (double)last * last;
        }

        double mittel = summe / lasten.Length;
        return (int)Math.Round((wieMeinl ? FaktorMeinl : Faktor) * Math.Sqrt(Math.Max(0, (quadrate / lasten.Length) - (mittel * mittel))));
    }

    /// <summary>Die Verstöße einer Mannschaft je Kriterium, gezählt wie in <see cref="Stufeneinteilung.Anzahlen"/>.</summary>
    /// <param name="bewertung">Die Bewertung eines Plans.</param>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Die Kriterien mit mindestens einem Verstoß.</returns>
    public static IReadOnlyDictionary<Kostenkriterium, int> Verstoesse(Planbewertung bewertung, int t)
    {
        ArgumentNullException.ThrowIfNull(bewertung);
        var je = new Dictionary<Kostenkriterium, int>();
        Meinlwerte meinl = bewertung.Zusatz?.Meinl ?? Meinlwerte.Nein;
        foreach (Kostenkriterium k in Enum.GetValues<Kostenkriterium>().Where(k => Last(k, meinl) > 0))
        {
            int anzahl = Anzahl(bewertung, t, k);
            if (anzahl > 0)
            {
                je[k] = anzahl;
            }
        }

        return je;
    }

    /// <summary>Die Verstöße eines Kriteriums je Mannschaft, auch wenn sie nichts zur Last beitragen.</summary>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Je Mannschaft die Anzahl; leer, wenn es nicht je Mannschaft zählt.</returns>
    public static int[] JeMannschaft(Planbewertung bewertung, Kostenkriterium k)
    {
        ArgumentNullException.ThrowIfNull(bewertung);
        return k == Kostenkriterium.VereinsinterneSpieleAmAnfang || !Stufeneinteilung.HatAnzahl(k)
            ? []
            : [.. Enumerable.Range(0, bewertung.Mannschaften.Count).Select(t => Anzahl(bewertung, t, k))];
    }

    /// <summary>Die Lasten aller Mannschaften eines Plans.</summary>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <returns>Je Mannschaft die Last.</returns>
    public static int[] Lasten(Planbewertung bewertung)
    {
        ArgumentNullException.ThrowIfNull(bewertung);
        Meinlwerte meinl = bewertung.Zusatz?.Meinl ?? Meinlwerte.Nein;
        return [.. Enumerable.Range(0, bewertung.Mannschaften.Count).Select(t => Verstoesse(bewertung, t).Sum(v =>
            (int)Meinlwertung.EngeSpiele(Stufe.C, v.Key, meinl, v.Value, bewertung.Zusatz?.DichteTage?[t]) * Last(v.Key, meinl)))];
    }

    private static int Anzahl(Planbewertung bewertung, int t, Kostenkriterium k)
    {
        MannschaftsKostenart art = k switch
        {
            Kostenkriterium.HeimkoppelWennMoeglich => MannschaftsKostenart.Heimkoppel,
            Kostenkriterium.SperrtermineViele => MannschaftsKostenart.Sperrtermine,
            Kostenkriterium.WechselFenster or Kostenkriterium.WechselSerie => MannschaftsKostenart.WechselHeimAuswaerts,
            _ => (MannschaftsKostenart)(int)k,
        };
        if (!bewertung.SichtbareKostenarten.Contains(art) || bewertung.Zusatz is not { } z)
        {
            return 0;
        }

        bool viele = z.VieleSperrtermine is { } v && v[t];
        return k switch
        {
            Kostenkriterium.WechselFenster => z.WechselFenster?[t] ?? 0,
            Kostenkriterium.WechselSerie => z.WechselSerie?[t] ?? 0,
            Kostenkriterium.Spielverteilung => z.Spielverteilung[t],
            Kostenkriterium.AbstandHeimAuswaerts => z.HinRueckAusserhalb?[t] ?? 0,
            Kostenkriterium.Heimkoppel => z.Koppeln?[t].Hart ?? 0,
            Kostenkriterium.HeimkoppelWennMoeglich => z.Koppeln?[t].Weich ?? 0,
            Kostenkriterium.Sperrtermine when viele => 0,
            Kostenkriterium.SperrtermineViele when !viele => 0,
            _ => Math.Max(0, bewertung.Mannschaften[t].JeKostenart[(int)art].Anzahl),
        };
    }
}

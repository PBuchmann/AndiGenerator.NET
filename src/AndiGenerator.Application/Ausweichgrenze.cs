// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>
/// So viele Ausweichtermine braucht jeder Plan mindestens (Peter, 25.12.2026: Die Anzeige soll sagen, ob ein Plan gut ist; „16 Wünsche
/// offen“ sah nach einem hängenden Programm aus, dabei ging es nicht besser). Gezählt wird ohne Löser, in zwei Teilen:
/// <list type="bullet">
/// <item>Heimspiele, für die der Gastgeber keinen Haupttermin hat, an dem der Gast spielen darf (z. B. Haupttermine nur freitags, der
/// Gast spielt nur am Wochenende).</item>
/// <item>„Im Wechsel mit“ in derselben Staffel: Beide spielen nie am selben Tag. In Wochen, in denen beide spielen, aber nur ein Tag
/// Haupttermine hat, liegt eins der beiden Spiele auf einem Ausweichtermin.</item>
/// </list>
/// Die Grenze gilt, solange der Plan keine Sperrtermine und kein „im Wechsel mit“ verletzt und keine Mannschaft zweimal in einer Woche spielt.
/// </summary>
public static class Ausweichgrenze
{
    /// <summary>Berechnet die Untergrenze.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen (nur eine ganze Saison mit Hin- und Rückspiel wird gezählt).</param>
    /// <param name="einteilung">Die Einteilung: Ausweichtermine müssen Wünsche sein und die Sperrtermine Pflicht, sonst gibt es keine Grenze.</param>
    /// <returns>So viele Heimspiele liegen mindestens auf Ausweichterminen (0, wenn nichts bekannt ist).</returns>
    public static int Berechnen(Staffel staffel, Berechnungsoptionen optionen, Stufeneinteilung einteilung)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(einteilung);
        if (optionen.Rundenplanung != Rundenplanung.Beide || optionen.Doppelrunde || !einteilung.B.Contains(Kostenkriterium.Ausweichtermine)
            || !einteilung.A.Contains(Kostenkriterium.Sperrtermine) || !einteilung.A.Contains(Kostenkriterium.SperrtermineViele))
        {
            return 0;
        }

        Termine[] alle = [.. staffel.Mannschaften.Select(m => new Termine(m, staffel.SpielfreieTage))];
        int beste = OhneHaupttermin(alle, _ => false);
        if (!einteilung.A.Contains(Kostenkriterium.GleicheHeimtermine))
        {
            return beste;
        }

        // Bei mehreren Paaren zählt nur das beste: Ihre Wochen könnten dieselben Spiele betreffen.
        foreach (Termine a in alle)
        {
            foreach (Nachbarmannschaft n in a.Mannschaft.Nachbarmannschaften.Where(n => n.Wunsch == Vereinswunsch.ImWechsel && n.Geschlecht == staffel.Geschlecht))
            {
                if (Array.Find(alle, t => t != a && t.Mannschaft.Name == n.Name) is { } b)
                {
                    beste = Math.Max(beste, MitWechsel(alle, a, b));
                }
            }
        }

        return beste;
    }

    /// <summary>Paarungen (Gastgeber, Gast) ohne gemeinsamen Haupttermin, ohne die ausgenommenen.</summary>
    private static int OhneHaupttermin(Termine[] alle, Func<(Termine Heim, Termine Gast), bool> ausgenommen) =>
        alle.SelectMany(h => alle.Where(g => g != h).Select(g => (Heim: h, Gast: g)))
            .Count(p => p.Heim.Ausweich.Count > 0 && !p.Heim.Haupt.Any(t => !p.Gast.Gesperrt.Contains(t)) && !ausgenommen(p));

    private static int MitWechsel(Termine[] alle, Termine a, Termine b)
    {
        var haupttage = new Dictionary<Termine, ILookup<(int Jahr, int Woche), DateOnly>>
        {
            [a] = Haupttage(alle, a).ToLookup(Woche),
            [b] = Haupttage(alle, b).ToLookup(Woche),
        };
        List<(int Jahr, int Woche)> wochen = [.. Spieltage(alle, a).Concat(Spieltage(alle, b)).Select(Woche).Distinct()];

        // Eine Woche ist frei, wenn beide an verschiedenen Tagen auf Hauptterminen spielen können.
        var teuer = wochen.Where(w => !haupttage[a][w].Any(x => haupttage[b][w].Any(y => x != y))).ToHashSet();

        // Die beiden Spiele gegeneinander belegen je eine Woche; die übrigen verteilen sich auf den Rest, höchstens eins je Mannschaft und Woche.
        int spiele = (4 * alle.Length) - 8;
        int gemeinsam = Math.Max(0, spiele - (wochen.Count - 2));
        int wegenWechsel = Math.Max(0, gemeinsam - (wochen.Count - teuer.Count));

        // Kein Spiel doppelt zählen: Paarungen ohne Haupttermin fallen heraus, wenn sie das zweite Spiel einer solchen Woche sein könnten.
        bool Doppelt((Termine Heim, Termine Gast) p) =>
            (p.Heim == a || p.Heim == b || p.Gast == a || p.Gast == b)
            && p.Heim.Ausweich.Any(t => !p.Gast.Gesperrt.Contains(t) && teuer.Contains(Woche(t)) && !(haupttage[a][Woche(t)].Contains(t) && haupttage[b][Woche(t)].Contains(t)));
        return wegenWechsel + OhneHaupttermin(alle, Doppelt);
    }

    /// <summary>Tage, an denen die Mannschaft daheim oder auswärts auf einem Haupttermin spielen kann.</summary>
    private static IEnumerable<DateOnly> Haupttage(Termine[] alle, Termine m) =>
        alle.SelectMany(h => h.Haupt).Distinct().Where(t => !m.Gesperrt.Contains(t) && (m.Haupt.Contains(t) || alle.Any(h => h != m && h.Haupt.Contains(t))));

    /// <summary>Tage, an denen die Mannschaft überhaupt spielen kann.</summary>
    private static IEnumerable<DateOnly> Spieltage(Termine[] alle, Termine m) =>
        alle.SelectMany(h => h.Haupt.Concat(h.Ausweich)).Distinct().Where(t => !m.Gesperrt.Contains(t));

    private static (int Jahr, int Woche) Woche(DateOnly tag)
    {
        var t = tag.ToDateTime(TimeOnly.MinValue);
        return (ISOWeek.GetYear(t), ISOWeek.GetWeekOfYear(t));
    }

    /// <summary>Die Heimtermine einer Mannschaft, an denen sie selbst spielen kann.</summary>
    private sealed class Termine
    {
        public Termine(Mannschaft mannschaft, IEnumerable<DateOnly> spielfrei)
        {
            Mannschaft = mannschaft;
            Gesperrt = [.. mannschaft.Sperrtermine, .. spielfrei];
            Haupt = [.. mannschaft.Heimspieltermine.Where(t => !t.Ausweichtermin).Select(t => DateOnly.FromDateTime(t.Zeitpunkt)).Where(t => !Gesperrt.Contains(t))];
            Ausweich = [.. mannschaft.Heimspieltermine.Where(t => t.Ausweichtermin).Select(t => DateOnly.FromDateTime(t.Zeitpunkt)).Where(t => !Gesperrt.Contains(t) && !Haupt.Contains(t))];
        }

        public Mannschaft Mannschaft { get; }

        public HashSet<DateOnly> Gesperrt { get; }

        public HashSet<DateOnly> Haupt { get; }

        public HashSet<DateOnly> Ausweich { get; }
    }
}

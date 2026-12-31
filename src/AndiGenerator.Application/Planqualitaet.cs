// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Application;

/// <summary>
/// Planqualität als Zahl der Verstöße je Kriterium in der Rangfolge aus MIGRATIONSPLAN E14: zuerst die harten Fehler (A1),
/// dann die Kriterien in der Einteilung des Staffelleiters (Stufen A, B, C, darin in seiner Reihenfolge nummeriert).
/// Ergänzt die gewichtete Kostensumme, die je nach Gewichtung schwer zu deuten ist.
/// </summary>
public static class Planqualitaet
{
    /// <summary>Kosten je hartem Fehler im Original (10 × <c>cMaxKostenNoHardError</c>).</summary>
    private const double KostenJeHartemFehler = 10.0 * 1_000_000_000.0;

    /// <summary>Ermittelt die Kriterien aus einer Bewertung.</summary>
    /// <param name="bewertung">Bewertung des Plans.</param>
    /// <param name="einteilung">Einteilung der Kriterien; <c>null</c> = <see cref="Stufeneinteilung.Standard"/>.</param>
    /// <returns>Die Kriterien: A1 (harte Fehler), dann A2 …, B1 …, C1 … in der Reihenfolge der Einteilung.</returns>
    public static IReadOnlyList<Qualitaetskriterium> Kriterien(Planbewertung bewertung, Stufeneinteilung? einteilung = null)
    {
        ArgumentNullException.ThrowIfNull(bewertung);
        Stufeneinteilung e = (einteilung ?? Stufeneinteilung.Standard).Vervollstaendigt();
        var ergebnis = new List<Qualitaetskriterium>
        {
            HarterFehler("Spiele ohne Termin", bewertung.NichtTerminiert),
            HarterFehler("Spiele mit ungültigem Termin", bewertung.UngueltigeSpiele),
            HarterFehler("Spiele an spielfreien Tagen", bewertung.SpieleAnSpielfreienTagen),
        };
        ergebnis.AddRange(Stufe(bewertung, "A", e.A, 2));
        ergebnis.AddRange(Stufe(bewertung, "B", e.B, 1));
        if (e.Guete is not { } guete)
        {
            IEnumerable<Qualitaetskriterium> uebrige = Stufe(bewertung, "C", e.C, 1);
            ergebnis.AddRange(e.WieMeinl ? uebrige.Select(q => MitPunkten(bewertung, q, e.Feinpunkte(q.Kriterium!.Value), 0)) : uebrige);
            return ergebnis;
        }

        // Vier Stufen: In C und D zählen die Punkte, nicht die Reihenfolge – das Wichtigste steht oben.
        ergebnis.AddRange(Stufe(bewertung, "C", [.. guete.Kriterien.Where(k => e.StufeVon(k) == Engine.Inseln.Stufe.C).OrderByDescending(e.Vorgabengewicht)], 1)
            .Select(q => MitPunkten(bewertung, q, e.Vorgabengewicht(q.Kriterium!.Value), e.Wiederholungsgewicht(q.Kriterium.Value))));
        ergebnis.AddRange(Stufe(bewertung, "D", [.. e.C.Where(k => e.StufeMitFeinschliff(k) == Engine.Inseln.Stufe.D).OrderByDescending(e.Feinpunkte)], 1)
            .Select(q => MitPunkten(bewertung, q, e.Feinpunkte(q.Kriterium!.Value), 0)));
        return ergebnis;
    }

    /// <summary>
    /// Anzeigename eines Kriteriums, in der Qualitätsansicht und im normalen Modus gleich (Peter, 29.11.2026: die Begriffe des
    /// Originals, aber ausgeschrieben – „Wechsel Heim/Auswärts“ statt „Wechsel H/A“); Gewichtungen und Kostentabelle behalten
    /// die Namen des Originals.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Der Name, z. B. „Sperrtermine“ oder „Länge Spieltage“.</returns>
    public static string Name(Kostenkriterium k) => k switch
    {
        Kostenkriterium.ParalleleSpiele => "Parallele Spiele",
        Kostenkriterium.GleicheHeimtermine => "Zusammen/im Wechsel mit",
        Kostenkriterium.SechzigKilometerRegel => "60-km-Regel",
        Kostenkriterium.DreiTageAbstand => "Mindestabstand",
        Kostenkriterium.ZweiSpieleProWoche => "2 Spiele pro Woche",
        Kostenkriterium.UngleichHeimAuswaerts => "Ungleich Heim/Auswärts",
        Kostenkriterium.WechselHeimAuswaerts => "Wechsel Heim/Auswärts",
        Kostenkriterium.AbstandHeimAuswaerts => "Abstand Hin-/Rückspiel",
        Kostenkriterium.Spielverteilung => "Lange Spielpausen",
        Kostenkriterium.WechselFenster => "Heim-/Auswärtswechsel",
        Kostenkriterium.VereinsinterneSpieleAmAnfang => "Vereinsinterne Spiele am Anfang",
        Kostenkriterium.Spieltaglaenge => "Länge Spieltage",
        Kostenkriterium.Spieltagueberlappung => "Überlappung Spieltage",
        Kostenkriterium.LetzterSpieltagLaenge => "Länge letzter Spieltag",
        Kostenkriterium.LetzterSpieltagUeberlappung => "Überlappung letzter Spieltag",
        Kostenkriterium.Heimkoppel => "Heimkoppel unbedingt",
        Kostenkriterium.HeimkoppelWennMoeglich => "Heimkoppel wenn möglich",
        Kostenkriterium.SperrtermineViele => "Sperrtermine (viele)",
        Kostenkriterium.WechselSerie => "Lange Heim-/Auswärtsserien",
        _ => Referenzbewertung.Kostenartnamen[(int)k],
    };

    /// <summary>Was Verstöße nach dem ersten einer Mannschaft zusätzlich wiegen (<see cref="Stufeneinteilung.Wiederholungsgewicht"/>).</summary>
    /// <param name="bewertung">Die Bewertung.</param>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="gewicht">Das Gewicht.</param>
    /// <returns>Die Punkte.</returns>
    internal static int Wiederholt(Planbewertung bewertung, Kostenkriterium k, int gewicht) =>
        gewicht > 0 ? gewicht * bewertung.Mannschaften.Sum(m => Math.Max(0, m.JeKostenart[(int)k].Anzahl - 1)) : 0;

    private static Qualitaetskriterium MitPunkten(Planbewertung bewertung, Qualitaetskriterium q, int punkte, int weitere) => q with
    {
        Punkte = punkte,
        Weitere = weitere,
        Punktsumme = ((q.Anzahl ?? 0) * punkte) + Wiederholt(bewertung, q.Kriterium!.Value, weitere),
    };

    private static IEnumerable<Qualitaetskriterium> Stufe(Planbewertung bewertung, string stufe, IReadOnlyList<Kostenkriterium> kriterien, int erste)
    {
        int nummer = erste;
        bool feinschliff = stufe is "C" or "D";
        foreach (Kostenkriterium k in kriterien)
        {
            // Kostenarten, die in dieser Staffel keine Rolle spielen (z. B. Setzliste ohne Setzliste), zeigt die Ansicht in C nicht.
            if (feinschliff && (int)k < (int)Kostenkriterium.VereinsinterneSpieleAmAnfang && !bewertung.SichtbareKostenarten.Contains((MannschaftsKostenart)(int)k))
            {
                continue;
            }

            // Der Wechsel im Fenster wie der Wechsel H/A, dessen Gewicht ihn steuert (Peter, 01.12.2026).
            if (feinschliff && k is Kostenkriterium.WechselFenster or Kostenkriterium.WechselSerie && !bewertung.SichtbareKostenarten.Contains(MannschaftsKostenart.WechselHeimAuswaerts))
            {
                continue;
            }

            // Heimkoppel „wenn möglich“ nur, wenn es solche Wünsche gibt (in C wie die übrigen Kostenarten ohne Rolle).
            if (feinschliff && k == Kostenkriterium.HeimkoppelWennMoeglich
                && (!bewertung.SichtbareKostenarten.Contains(MannschaftsKostenart.Heimkoppel) || bewertung.Zusatz?.Koppeln?.Sum(x => x.SollWeich) is null or 0))
            {
                continue;
            }

            // Was der Meinl-Generator nicht wertet, zählt im Feinschliff nach seiner Wertung nicht.
            if (feinschliff && bewertung.Zusatz is { WieMeinl: true } w && Stufeneinteilung.HatAnzahl(k) && k != Kostenkriterium.VereinsinterneSpieleAmAnfang && Meinlwertung.Preis(k, w.Meinl) == 0)
            {
                continue;
            }

            // Die 60-km-Regel nur, wenn eine Mannschaft solche Gegner gemeldet hat, auch in der Pflicht.
            if (k == Kostenkriterium.SechzigKilometerRegel && !bewertung.SichtbareKostenarten.Contains(MannschaftsKostenart.SechzigKilometerRegel))
            {
                continue;
            }

            // Sperrtermine von Mannschaften mit vielen nur, wenn es solche Mannschaften gibt (Peter, 15.12.2026).
            if (k == Kostenkriterium.SperrtermineViele
                && (!bewertung.SichtbareKostenarten.Contains(MannschaftsKostenart.Sperrtermine) || bewertung.Zusatz?.VieleSperrtermine?.Any(v => v) != true))
            {
                continue;
            }

            yield return Kriterium(bewertung, string.Create(CultureInfo.InvariantCulture, $"{stufe}{nummer++}"), k);
        }
    }

    private static Qualitaetskriterium Kriterium(Planbewertung bewertung, string stufe, Kostenkriterium k) => k switch
    {
        // Gezählt wie im Meinl-Generator (Meinlwertung, Peter, 25.12.2026).
        Kostenkriterium.LetzterSpieltagLaenge when bewertung.Zusatz is { WieMeinl: true } m => new(stufe, "Ohne Spiel in der letzten Woche", m.LetzterLaenge, null, 0, k),
        Kostenkriterium.AbstandHeimAuswaerts when bewertung.Zusatz is { WieMeinl: true } m => new(stufe, "Hin- und Rückspiel zu nah (je Mannschaft)", m.HinRueckAusserhalb?.Sum() ?? 0, null, 0, k),
        Kostenkriterium.VereinsinterneSpieleAmAnfang => new(stufe, Name(k), bewertung.VereinsinterneSpieleAmAnfang > 0 ? bewertung.VereinsinterneAnzahl : 0, null, bewertung.VereinsinterneSpieleAmAnfang, k),
        Kostenkriterium.Spieltaglaenge => Spieltag(stufe, k, bewertung.LaengeSpieltage, bewertung.Zusatz?.SpieltageLaenge),
        Kostenkriterium.Spieltagueberlappung => Spieltag(stufe, k, bewertung.UeberlappungSpieltage, bewertung.Zusatz?.SpieltageUeberlappung),
        Kostenkriterium.LetzterSpieltagLaenge => Spieltag(stufe, k, bewertung.LaengeLetzterSpieltag, bewertung.Zusatz?.LetzterLaenge),
        Kostenkriterium.LetzterSpieltagUeberlappung => Spieltag(stufe, k, bewertung.UeberlappungLetzterSpieltag, bewertung.Zusatz?.LetzterUeberlappung),
        Kostenkriterium.Spielverteilung => Kostenart(bewertung, stufe, MannschaftsKostenart.Spielverteilung) with
        {
            Kriterium = k,
            Anzahl = bewertung.Zusatz is { } z && Kostenart(bewertung, stufe, MannschaftsKostenart.Spielverteilung).Kosten > 0 ? z.Spielverteilung.Sum() : 0,
        },
        Kostenkriterium.AbstandHeimAuswaerts => Kostenart(bewertung, stufe, MannschaftsKostenart.AbstandHeimAuswaerts) is { Anzahl: int } q
            ? q with { Kriterium = k, Anzahl = Enumerable.Range(0, bewertung.Mannschaften.Count).Sum(bewertung.AbstandAnzahl) }
            : Kostenart(bewertung, stufe, MannschaftsKostenart.AbstandHeimAuswaerts) with { Kriterium = k },
        Kostenkriterium.Heimkoppel or Kostenkriterium.HeimkoppelWennMoeglich => Koppel(bewertung, stufe, k),
        Kostenkriterium.WechselFenster => Fenster(bewertung, stufe),
        Kostenkriterium.WechselSerie => new(stufe, Name(k), bewertung.SichtbareKostenarten.Contains(MannschaftsKostenart.WechselHeimAuswaerts) ? bewertung.Zusatz?.WechselSerie?.Sum() ?? 0 : 0, null, 0, k),
        Kostenkriterium.Sperrtermine or Kostenkriterium.SperrtermineViele => Kostenart(bewertung, stufe, MannschaftsKostenart.Sperrtermine, t => Viele(bewertung, t) == (k == Kostenkriterium.SperrtermineViele)) with { Kriterium = k, Name = Name(k) },
        _ => Kostenart(bewertung, stufe, (MannschaftsKostenart)(int)k) with { Kriterium = k },
    };

    /// <summary>
    /// Heim/Auswärts-Wechsel im Fenster (Peter, 01.12.2026, ersetzt den Wechsel H/A und die „Serie über 3“): je Mannschaft die
    /// Verstöße im Fenster von fünf Kalenderwochen; nur, wenn der Wechsel H/A zählt. Die Kosten sind die des Wechsels H/A im Original (sein
    /// Gewicht steuert den Wechsel im Fenster).
    /// </summary>
    private static Qualitaetskriterium Fenster(Planbewertung bewertung, string stufe) =>
        bewertung.SichtbareKostenarten.Contains(MannschaftsKostenart.WechselHeimAuswaerts)
            ? Kostenart(bewertung, stufe, MannschaftsKostenart.WechselHeimAuswaerts) with
            {
                Kriterium = Kostenkriterium.WechselFenster,
                Name = Name(Kostenkriterium.WechselFenster),
                Anzahl = bewertung.Zusatz?.WechselFenster?.Sum() ?? 0,
                Gesamtzahl = null,
            }
            : new(stufe, Name(Kostenkriterium.WechselFenster), 0, null, 0, Kostenkriterium.WechselFenster);

    /// <summary>
    /// Heimkoppel getrennt nach „unbedingt“ und „wenn möglich“ (Peter, 12.11.2026): Anzahl und Gesamtzahl aus der Zusatzzählung;
    /// die Kosten des Originals stehen bei „unbedingt“ (es rechnet beide zusammen).
    /// </summary>
    private static Qualitaetskriterium Koppel(Planbewertung bewertung, string stufe, Kostenkriterium k)
    {
        Qualitaetskriterium q = Kostenart(bewertung, stufe, MannschaftsKostenart.Heimkoppel) with { Kriterium = k, Name = Name(k) };
        bool hart = k == Kostenkriterium.Heimkoppel;
        if (bewertung.Zusatz?.Koppeln is not { } koppeln)
        {
            return hart ? q : q with { Anzahl = 0, Gesamtzahl = 0, Kosten = 0 };
        }

        return hart
            ? q with { Anzahl = koppeln.Sum(x => x.Hart), Gesamtzahl = koppeln.Sum(x => x.SollHart) }
            : q with { Anzahl = koppeln.Sum(x => x.Weich), Gesamtzahl = koppeln.Sum(x => x.SollWeich), Kosten = 0 };
    }

    /// <summary>Kriterium der Spieltage: Anzahl aus der Zusatzzählung (nur, wenn es Kosten gibt).</summary>
    private static Qualitaetskriterium Spieltag(string stufe, Kostenkriterium k, double kosten, int? anzahl)
    {
        int? wert = kosten > 0 ? anzahl : 0;
        return new(stufe, Name(k), anzahl is null ? null : wert, null, kosten, k);
    }

    private static Qualitaetskriterium HarterFehler(string name, double kosten) =>
        new("A1", name, (int)Math.Round(kosten / KostenJeHartemFehler), null, kosten);

    /// <summary>Ob die Sperrtermine einer Mannschaft als Wunsch zählen (<see cref="Sperrterminregel"/>).</summary>
    private static bool Viele(Planbewertung bewertung, int t) => bewertung.Zusatz?.VieleSperrtermine is { } v && t < v.Count && v[t];

    private static Qualitaetskriterium Kostenart(Planbewertung bewertung, string stufe, MannschaftsKostenart art, Func<int, bool>? mannschaft = null)
    {
        int anzahl = 0;
        int gesamtzahl = 0;
        bool mitAnzahl = false;
        bool mitGesamtzahl = false;
        double kosten = 0;
        foreach (Kostenzelle zelle in bewertung.Mannschaften.Where((_, t) => mannschaft?.Invoke(t) != false).Select(m => m.JeKostenart[(int)art]))
        {
            if (zelle.Anzahl >= 0)
            {
                mitAnzahl = true;
                anzahl += zelle.Anzahl;
            }

            kosten += zelle.Kosten;
            if (zelle.Gesamtzahl >= 0)
            {
                mitGesamtzahl = true;
                gesamtzahl += zelle.Gesamtzahl;
            }
        }

        return new Qualitaetskriterium(stufe, Name((Kostenkriterium)(int)art), mitAnzahl ? anzahl : null, mitGesamtzahl ? gesamtzahl : null, kosten);
    }
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;

namespace AndiGenerator.Engine.Referenz;

/// <summary>
/// Prüft vor dem Planen, welche gemeldeten Wünsche sich gar nicht oder nur schwer erfüllen lassen (Peter, 26.12.2026: „eine erste Seite
/// bei der Einrichtung, in der Probleme der Wünsche, die nicht oder schlecht lösbar sind, erläutert werden“). „Nicht lösbar“ steht nur,
/// was sich ohne Suche nachzählen lässt; ob mehrere Wünsche zusammen aufgehen, zeigt erst die Planung. Die Prüfung ist nur zur
/// Information: Die Wünsche bleiben, wie sie sind, und werden so gut wie möglich erfüllt.
/// </summary>
public static class Wunschpruefung
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Wie eine Auswärtskoppel aufgehen kann (aufsteigend besser).</summary>
    private enum Koppelaussicht
    {
        /// <summary>Die Gastgeber haben nie passende Termine.</summary>
        Nie,

        /// <summary>Nur an Tagen, an denen die Mannschaft selbst gesperrt ist.</summary>
        Gesperrt,

        /// <summary>An mindestens einem freien Tag.</summary>
        Frei,
    }

    /// <summary>Prüft die Wünsche einer Staffel.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen; Kriterien, die nicht berücksichtigt werden, prüft sie nicht.</param>
    /// <returns>Die Befunde, zuerst die nicht lösbaren; leer, wenn nichts auffällt.</returns>
    public static IReadOnlyList<Wunschbefund> Pruefen(Staffel staffel, Berechnungsoptionen optionen)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        if (staffel.Mannschaften.Count < 2)
        {
            return [];
        }

        RefPlan plan = RefPlan.Laden(staffel with { BestehenderSpielplan = [] }, optionen);
        Meldung[] alle = [.. plan.Mannschaften.Select(m => new Meldung(plan, m))];
        bool Zaehlt(Kostenkriterium k) => Stufeneinteilung.Beruecksichtigt(k, optionen);
        var befunde = new List<Wunschbefund?>
        {
            ZuWenigTermine(alle, optionen),
            Zaehlt(Kostenkriterium.Sperrtermine) ? OhneGemeinsamenTermin(alle) : null,
            Zaehlt(Kostenkriterium.SechzigKilometerRegel) ? NurUnterDerWoche(plan, alle) : null,
            Zaehlt(Kostenkriterium.Heimkoppel) ? ZuVieleHeimkoppeln(alle, optionen) : null,
            Zaehlt(Kostenkriterium.Heimkoppel) && Zaehlt(Kostenkriterium.Sperrtermine) ? HeimkoppelnOhneGaeste(alle) : null,
            Zaehlt(Kostenkriterium.ParalleleSpiele) ? ParalleleSpieleUnvermeidbar(alle, optionen) : null,
            Zaehlt(Kostenkriterium.Sperrtermine) ? EinGemeinsamerTermin(alle) : null,
            Zaehlt(Kostenkriterium.Sperrtermine) ? VieleSperrtermine(plan, alle) : null,
            Zaehlt(Kostenkriterium.ParalleleSpiele) ? VieleParalleleSpiele(alle, optionen) : null,
        };
        if (Zaehlt(Kostenkriterium.Auswaertskoppel))
        {
            befunde.InsertRange(2, Auswaertskoppeln(plan, alle, Zaehlt(Kostenkriterium.Sperrtermine)));
        }

        return [.. befunde.OfType<Wunschbefund>().OrderBy(b => b.Loesbar)];
    }

    /// <summary>
    /// Sichere Zahl der Heimspiele je Mannschaft: mit Hin- und Rückspiel gegen jeden Gegner eins, sonst höchstens die Hälfte (dort kann
    /// eine Mannschaft auch weniger bekommen, deshalb keine Untergrenze).
    /// </summary>
    private static int? Heimspiele(int mannschaften, Berechnungsoptionen o)
    {
        int jeRunde = o.Doppelrunde ? 2 : 1;
        return o.Rundenplanung == Rundenplanung.Beide ? (mannschaften - 1) * jeRunde : null;
    }

    private static Wunschbefund? ZuWenigTermine(Meldung[] alle, Berechnungsoptionen optionen)
    {
        if (Heimspiele(alle.Length, optionen) is not int noetig)
        {
            return null;
        }

        return Befund(
            loesbar: false,
            "Zu wenige Heimtermine",
            "Diese Mannschaften haben weniger Heimtermine als Heimspiele. Es bleiben Spiele ohne gültigen Termin; bitte Termine nachmelden lassen und unter „Spielplandaten“ ergänzen.",
            alle.Where(m => m.Plaetze < noetig).Select(m => m.OhnePlatz == 0
                ? $"{m.Name}: Platz für {m.Plaetze} von {noetig} Heimspielen"
                : $"{m.Name}: Platz für {m.Plaetze} von {noetig} Heimspielen, an {AnTagen(m.OhnePlatz)} ist die Halle durch andere Mannschaften belegt"));
    }

    private static Wunschbefund? OhneGemeinsamenTermin(Meldung[] alle) => Befund(
        loesbar: false,
        "Spiele, die nur auf einem Sperrtermin möglich sind",
        "Alle Heimtermine des Gastgebers sind beim Gast gesperrt. Ein Sperrtermin wird in jedem Plan verletzt, solange keine Seite einen Termin mehr anbietet.",
        Paarungen(alle).Where(p => p.Heim.Termine.Count > 0 && p.Gemeinsam == 0)
            .Select(p => $"{p.Heim.Name} gegen {p.Gast.Name}: {AlleTermine(p.Heim.Tage.Count)} gesperrt"));

    /// <summary>
    /// Spiele, die der Gast nur am Wochenende will und für die der Gastgeber dort keinen freien Heimtermin hat (Peter, 31.12.2026; der
    /// Meinl-Generator erzeugt dann gar keinen Plan).
    /// </summary>
    private static Wunschbefund? NurUnterDerWoche(RefPlan plan, Meldung[] alle)
    {
        var einzelheiten = new List<string>();
        foreach ((Meldung heim, Meldung gast, _) in Paarungen(alle).Where(p => p.Heim.Termine.Count > 0 && p.Gast.Mannschaft.KeinWochenspiel.Contains(p.Heim.Name)))
        {
            int[] wochenende = [.. heim.Tage.Where(t => plan.IstWochenendeFuer60Km(t))];
            if (wochenende.Length == 0)
            {
                einzelheiten.Add($"{gast.Name} bei {heim.Name}: Der Gastgeber hat nur unter der Woche Heimtermine");
            }
            else if (Array.TrueForAll(wochenende, gast.Gesperrt.Contains))
            {
                einzelheiten.Add($"{gast.Name} bei {heim.Name}: Der Gast ist an allen Heimterminen am Wochenende gesperrt");
            }
        }

        return Befund(
            loesbar: false,
            "Spiele, die nur unter der Woche möglich sind",
            "Der Gast hat gemeldet, dass er bei diesem Gegner nicht unter der Woche spielt (60-km-Regel). Das Spiel wird trotzdem geplant, der Wunsch bleibt in jedem Plan offen.",
            einzelheiten);
    }

    private static Wunschbefund? EinGemeinsamerTermin(Meldung[] alle) => Befund(
        loesbar: true,
        "Spiele mit nur einem möglichen Termin",
        "Hier hat der Plan keine Wahl. Braucht ein anderes Spiel denselben Tag, bleibt ein Wunsch offen.",
        Paarungen(alle).Where(p => p.Heim.Tage.Count > 1 && p.Gemeinsam == 1)
            .Select(p => $"{p.Heim.Name} gegen {p.Gast.Name}: nur am {Datum(p.Heim.Tage.First(t => !p.Gast.Gesperrt.Contains(t)))}"));

    private static IEnumerable<(Meldung Heim, Meldung Gast, int Gemeinsam)> Paarungen(Meldung[] alle) =>
        alle.SelectMany(h => alle.Where(g => g != h).Select(g => (Heim: h, Gast: g, Gemeinsam: h.Tage.Count(t => !g.Gesperrt.Contains(t)))));

    /// <summary>
    /// Auswärtskoppeln, die nie oder nur auf einem eigenen Sperrtermin gehen. Gezählt wird je Gastgeber: Wünscht die Mannschaft dort noch
    /// eine andere, mögliche Koppel, fehlt nichts, und der Wunsch steht nicht hier.
    /// </summary>
    private static IEnumerable<Wunschbefund?> Auswaertskoppeln(RefPlan plan, Meldung[] alle, bool sperrtermineZaehlen)
    {
        var nie = new List<string>();
        var gesperrt = new List<string>();
        foreach (Meldung m in alle)
        {
            (Meldung A, Meldung B, AuswaertsKoppelTyp Art, Koppelaussicht Aussicht)[] wuensche = [.. Koppelwuensche(plan, alle, m)];
            foreach ((Meldung a, Meldung b, AuswaertsKoppelTyp art, Koppelaussicht aussicht) in wuensche)
            {
                bool Ersetzt(Meldung g) => Array.Exists(wuensche, w => (w.A == g || w.B == g) && w.Aussicht > aussicht);
                if (aussicht == Koppelaussicht.Frei || (Ersetzt(a) && Ersetzt(b)))
                {
                    continue;
                }

                if (aussicht == Koppelaussicht.Gesperrt)
                {
                    gesperrt.Add($"{m.Name} bei {a.Name} und {b.Name}");
                }
                else
                {
                    nie.Add($"{m.Name} bei {a.Name} und {b.Name}: Die Gastgeber haben {(art == AuswaertsKoppelTyp.GleicherTag ? "am selben Tag" : "an einem Wochenende")} nie zwei passende Heimtermine");
                }
            }
        }

        yield return Befund(
            loesbar: false,
            "Auswärtskoppeln ohne passende Termine",
            "Zwei Auswärtsspiele nacheinander gehen nur, wenn beide Gastgeber zu passenden Zeiten Heimtermine anbieten. Diese Wünsche bleiben in jedem Plan offen.",
            nie);
        yield return Befund(
            loesbar: false,
            "Auswärtskoppeln nur auf einem eigenen Sperrtermin",
            "An allen passenden Tagen ist die Mannschaft, die die Koppel wünscht, selbst gesperrt. Der Plan kann nur eins von beiden einhalten.",
            sperrtermineZaehlen ? gesperrt : []);
    }

    private static IEnumerable<(Meldung A, Meldung B, AuswaertsKoppelTyp Art, Koppelaussicht Aussicht)> Koppelwuensche(RefPlan plan, Meldung[] alle, Meldung m)
    {
        foreach (RefAuswaertskoppel k in m.Mannschaft.Auswaertskoppeln.Where(k => k.Art != AuswaertsKoppelTyp.Keiner))
        {
            Meldung? a = Array.Find(alle, x => ReferenceEquals(x.Mannschaft, k.MannschaftA(plan)));
            Meldung? b = Array.Find(alle, x => ReferenceEquals(x.Mannschaft, k.MannschaftB(plan)));
            if (a is null || b is null)
            {
                continue;
            }

            bool Passt(RefWunschtermin x, RefWunschtermin y) => m.Mannschaft.IstGueltigesAuswaertsKoppelDatum(x.Datum, y.Datum, a.Name, b.Name);
            bool Frei(RefWunschtermin w) => !m.Gesperrt.Contains(DelphiDatum.Trunc(w.Datum));
            Koppelaussicht aussicht = Koppelaussicht.Nie;
            if (a.MitZweitzeiten.Exists(x => b.MitZweitzeiten.Exists(y => Passt(x, y))))
            {
                aussicht = a.MitZweitzeiten.Exists(x => Frei(x) && b.MitZweitzeiten.Exists(y => Frei(y) && Passt(x, y))) ? Koppelaussicht.Frei : Koppelaussicht.Gesperrt;
            }

            yield return (a, b, k.Art, aussicht);
        }
    }

    private static Wunschbefund? ZuVieleHeimkoppeln(Meldung[] alle, Berechnungsoptionen optionen)
    {
        if (Heimspiele(alle.Length, optionen) is not int heimspiele)
        {
            return null;
        }

        int moeglich = heimspiele / 2;
        return Befund(
            loesbar: false,
            "Mehr unbedingte Heimkoppeln gewünscht, als möglich sind",
            string.Create(Deutsch, $"Bei {heimspiele} Heimspielen sind höchstens {moeglich} Koppeln möglich. Der Plan sucht sich die passenden Tage aus; mehr als möglich zählen nicht als Verstoß."),
            alle.Where(m => m.UnbedingteKoppeln.Count > moeglich).Select(m => $"{m.Name}: {m.UnbedingteKoppeln.Count} unbedingte Koppeltermine"));
    }

    private static Wunschbefund? HeimkoppelnOhneGaeste(Meldung[] alle)
    {
        var einzelheiten = new List<string>();
        foreach (Meldung m in alle)
        {
            List<int> ohne = [.. m.UnbedingteKoppeln.Where(t => alle.Count(g => g != m && !g.Gesperrt.Contains(t)) < 2)];
            if (ohne.Count > 0)
            {
                einzelheiten.Add($"{m.Name}: {string.Join(", ", ohne.Select(Datum))}");
            }
        }

        return Befund(
            loesbar: false,
            "Heimkoppeln, zu denen nicht zwei Gäste kommen können",
            "An diesen Tagen haben fast alle anderen Mannschaften Sperrtermin. Die Koppel geht dort nicht auf; vielleicht an einem anderen gemeldeten Tag.",
            einzelheiten);
    }

    /// <summary>Heimspiele, für die es keinen Termin ohne Spiel einer Nachbarmannschaft mehr gibt – nachgezählt je Mannschaft.</summary>
    private static Wunschbefund? ParalleleSpieleUnvermeidbar(Meldung[] alle, Berechnungsoptionen optionen)
    {
        if (Heimspiele(alle.Length, optionen) is not int noetig)
        {
            return null;
        }

        return Befund(
            loesbar: false,
            "Zu wenige Heimtermine ohne Spiel einer Nachbarmannschaft",
            "Diese Mannschaften sollen nicht zur selben Zeit spielen wie eine andere ihres Vereins, haben dafür aber zu wenige freie Heimtermine. Parallele Spiele gibt es in jedem Plan.",
            alle.Where(m => m.PlaetzeOhneParallele < noetig && m.Plaetze > m.PlaetzeOhneParallele)
                .Select(m => $"{m.Name}: nur {m.PlaetzeOhneParallele} von {noetig} Heimspielen ohne Überschneidung möglich"));
    }

    private static Wunschbefund? VieleParalleleSpiele(Meldung[] alle, Berechnungsoptionen optionen)
    {
        int noetig = Heimspiele(alle.Length, optionen) ?? 0;
        return Befund(
            loesbar: true,
            "Viele Heimtermine zugleich mit einer Nachbarmannschaft",
            "An mindestens der Hälfte ihrer Heimtermine spielt zur selben Zeit eine Mannschaft desselben Vereins, die nicht parallel spielen soll. Einige parallele Spiele bleiben fast immer.",
            alle.Where(m => m.MitParallelen * 2 >= m.Tage.Count && m.MitParallelen > 0 && m.PlaetzeOhneParallele >= noetig)
                .Select(m => $"{m.Name}: {m.MitParallelen} von {Tagen(m.Tage.Count)}"));
    }

    private static Wunschbefund? VieleSperrtermine(RefPlan plan, Meldung[] alle)
    {
        var einzelheiten = new List<string>();
        for (int i = 0; i < alle.Length; i++)
        {
            Meldung m = alle[i];
            HashSet<int> spieltage = [.. alle.Where(a => a != m).SelectMany(a => a.Tage)];
            int gesperrt = spieltage.Count(m.Eigene.Contains);
            if (i < plan.VieleSperrtermine.Count && plan.VieleSperrtermine[i] && gesperrt * Sperrterminregel.Teil > spieltage.Count)
            {
                einzelheiten.Add($"{m.Name}: an {gesperrt} von {spieltage.Count} Tagen gesperrt, an denen andere Mannschaften Heimtermine haben");
            }
        }

        return Befund(
            loesbar: true,
            "Mannschaften mit sehr vielen Sperrterminen",
            "Je mehr Tage gesperrt sind, desto weniger Wahl hat der Plan für alle Gegner. Einige Sperrtermine werden wahrscheinlich verletzt, wenn Koppeln und Heim-/Auswärtswechsel stimmen sollen.",
            einzelheiten);
    }

    private static Wunschbefund? Befund(bool loesbar, string titel, string erklaerung, IEnumerable<string> einzelheiten)
    {
        string[] zeilen = [.. einzelheiten];
        return zeilen.Length == 0 ? null : new Wunschbefund(loesbar, titel, erklaerung, zeilen);
    }

    private static string Datum(int tag) => DelphiDatum.ZuDateTime(tag).ToString("ddd dd.MM.yyyy", Deutsch);

    private static string AnTagen(int anzahl) => anzahl == 1 ? "1 Tag" : string.Create(Deutsch, $"{anzahl} Tagen");

    private static string AlleTermine(int anzahl) => anzahl == 1 ? "der einzige Heimtermin ist" : string.Create(Deutsch, $"alle {anzahl} Heimtermine sind");

    private static string Tagen(int anzahl) => anzahl == 1 ? "1 Heimtermin" : string.Create(Deutsch, $"{anzahl} Heimterminen");

    /// <summary>Die Meldung einer Mannschaft, aufbereitet: nur Termine, an denen sie in der geplanten Runde spielen kann.</summary>
    private sealed class Meldung
    {
        public Meldung(RefPlan plan, RefMannschaft m)
        {
            Mannschaft = m;
            Eigene = [.. m.Sperrtermine.Where(plan.IstInZuPlanenderRunde).Select(d => DelphiDatum.Trunc(d))];
            Gesperrt = [.. Eigene, .. plan.SpielfreieTage];
            MitZweitzeiten = [.. m.Wunschtermine.Where(w => plan.IstInZuPlanenderRunde(w.Datum) && !Gesperrt.Contains(DelphiDatum.Trunc(w.Datum)))];
            Termine = [.. MitZweitzeiten.Where(w => !Terminoptionen.Hat(w.Optionen, Wunschterminoptionen.AuswaertsKoppelZweitzeit))];
            Tage = [.. Termine.Select(w => DelphiDatum.Trunc(w.Datum)).Distinct().Order()];
            UnbedingteKoppeln = [.. Termine.Where(w => Terminoptionen.IstKoppelHart(w.Optionen) && Terminoptionen.IstKoppelAmTag(w.Optionen)).Select(w => DelphiDatum.Trunc(w.Datum)).Distinct().Order()];
            foreach (IGrouping<int, RefWunschtermin> tag in Termine.GroupBy(w => DelphiDatum.Trunc(w.Datum)))
            {
                int plaetze = tag.Any(w => Terminoptionen.IstKoppelAmTag(w.Optionen)) ? 2 : 1;
                if (tag.All(w => w.ParalleleSpiele > 0 && m.Hallenbelegung(w.Datum, w.Spiellokal, w.Halle, plan, null) >= w.ParalleleSpiele))
                {
                    OhnePlatz++;
                    continue;
                }

                Plaetze += plaetze;
                bool parallel = tag.All(w => m.ParalleleSpiele(w.Datum, plan) > 0);
                MitParallelen += parallel ? 1 : 0;
                PlaetzeOhneParallele += parallel ? 0 : plaetze;
            }
        }

        public RefMannschaft Mannschaft { get; }

        public string Name => Mannschaft.TeamName;

        /// <summary>Holt die eigenen Sperrtermine in der geplanten Runde.</summary>
        public HashSet<int> Eigene { get; }

        /// <summary>Holt die Tage, an denen sie nicht spielen kann: eigene Sperrtermine und spielfreie Tage.</summary>
        public HashSet<int> Gesperrt { get; }

        /// <summary>Holt die Heimtermine mit den Zweitzeiten für Auswärtskoppeln.</summary>
        public List<RefWunschtermin> MitZweitzeiten { get; }

        public List<RefWunschtermin> Termine { get; }

        public List<int> Tage { get; }

        public List<int> UnbedingteKoppeln { get; }

        /// <summary>Holt die Zahl der Heimspiele, für die es einen Termin mit freier Halle gibt (Koppeltage zählen doppelt).</summary>
        public int Plaetze { get; }

        public int OhnePlatz { get; }

        public int MitParallelen { get; }

        public int PlaetzeOhneParallele { get; }
    }
}

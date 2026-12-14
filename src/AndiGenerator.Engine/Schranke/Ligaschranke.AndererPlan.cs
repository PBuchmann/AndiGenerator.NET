// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Engine.Schranke;

/// <summary>Ein anderer Plan mit denselben Werten in A und B (Neustart im Automodus).</summary>
public sealed partial class Ligaschranke
{
    /// <summary>Kleinstes zufälliges Gewicht eines C-Kriteriums im Ziel (das größte ist der Kehrwert).</summary>
    private const double KleinstesGewicht = 0.2;

    /// <summary>
    /// Sucht einen anderen Plan mit denselben Werten in A und B (Peter, 08.11.2026: beim Neustart nicht wieder auf derselben
    /// Insel landen). A1, die Summe von A und die Summe von B sind auf höchstens die gegebenen Werte festgehalten; das Ziel sind
    /// die C-Kriterien mit zufälligen Gewichten (Abstand H/A und Setzliste nicht: sie machen das Modell schwer). Mit anderen
    /// Gewichten und einem anderen Startwert von HiGHS landet die Suche woanders. Der alte Plan dient nur als Startlösung: Ohne
    /// ihn fand HiGHS mit A und B beim Optimum oft in der Zeit gar keinen Plan; mit ihm hat es sofort einen und senkt von dort
    /// das zufällig gewichtete C – so entsteht ein anderer Plan.
    /// </summary>
    /// <param name="staffel">Die Staffel (bei „nur Rückrunde“ mit der Vorrunde als bestehendem Plan).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="loeser">Der Löser (HiGHS, am besten mit eigenem Startwert).</param>
    /// <param name="einteilung">Die Einteilung der Kriterien.</param>
    /// <param name="werte">Höchstens so viele Verstöße: Spiele ohne Termin, Summe A, Summe B.</param>
    /// <param name="start">Der alte Plan als Startlösung (hält die Werte), oder <c>null</c>.</param>
    /// <param name="startwert">Startwert für die zufälligen Gewichte.</param>
    /// <param name="zeit">Zeitgrenze für HiGHS.</param>
    /// <param name="aufhoeren">Bricht ab (auch mitten in einem Lauf von HiGHS), oder <c>null</c>.</param>
    /// <param name="zwischen">Bekommt jeden besseren Plan schon während der Suche, oder <c>null</c>.</param>
    /// <returns>Der beste gefundene Plan, oder <c>null</c>, wenn HiGHS in der Zeit keinen findet oder es kein Modell gibt.</returns>
    public static IReadOnlyList<Spiel>? AndererPlan(
        Staffel staffel,
        Berechnungsoptionen optionen,
        ISchrankenloeser loeser,
        Stufeneinteilung einteilung,
        (int OhneTermin, int A, int B) werte,
        IReadOnlyList<Spiel>? start,
        int startwert,
        TimeSpan zeit,
        Func<bool>? aufhoeren = null,
        Action<IReadOnlyList<Spiel>>? zwischen = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(loeser);
        ArgumentNullException.ThrowIfNull(einteilung);
        RefPlan referenz = RefPlan.Laden(optionen.Rundenplanung == Rundenplanung.NurRueckrunde ? staffel : staffel with { BestehenderSpielplan = [] }, optionen);
        var d = new KernDefinition(referenz);
        if (Grund(d) is not null)
        {
            return null;
        }

        var s = new Ligaschranke(d) { aufhoeren = aufhoeren };
        Stufeneinteilung voll = einteilung.Vervollstaendigt();

        // Erst A1 festhalten: Die genauen Formen der Kriterien gelten nur ohne Spiele ohne Termin (wie in der Kette).
        s.modell.Zeile(Zusammenfassen(s.ohneTermin.Select(u => (u.Spalte, 1.0))), double.NegativeInfinity, werte.OhneTermin);
        s.genauMoeglich = werte.OhneTermin == 0 && d.Vorgegeben.Length == 0;
        List<(int Spalte, double Faktor)> Summe(IEnumerable<Kostenkriterium> kriterien) =>
            Zusammenfassen(kriterien.Select(k => s.Ziel(k)).OfType<List<(int Spalte, double Faktor)>>().SelectMany(z => z));

        List<(int Spalte, double Faktor)> a = Summe(voll.A);
        List<(int Spalte, double Faktor)> b = Summe(voll.B);
        if (a.Count > 0)
        {
            s.modell.Zeile(a, double.NegativeInfinity, werte.A);
        }

        if (b.Count > 0)
        {
            s.modell.Zeile(b, double.NegativeInfinity, werte.B);
        }

        // Das Ziel: C mit zufälligen Gewichten (gleich verteilt im Logarithmus zwischen KleinstesGewicht und seinem Kehrwert).
        var zufall = new Random(startwert);
        var ziel = new List<(int Spalte, double Faktor)>();
        foreach (Kostenkriterium k in voll.C.Where(k => !Schwer(k)))
        {
            if (s.Ziel(k) is { } z)
            {
                double gewicht = Math.Exp(Math.Log(KleinstesGewicht) * ((2 * zufall.NextDouble()) - 1));
                ziel.AddRange(z.Select(e => (e.Spalte, e.Faktor * gewicht)));
            }
        }

        // Ohne C-Ziel (alles Schwere oder unbekannt): irgendein Plan, der A und B hält.
        if (ziel.Count == 0)
        {
            ziel.AddRange(b.Count > 0 ? b : a);
        }

        if (ziel.Count == 0)
        {
            return null;
        }

        // Ohne alten Plan: das ganze Modell auf einmal (bei A und B beim Optimum findet HiGHS dann oft keinen Plan in der Zeit).
        if (start is not { Count: > 0 })
        {
            (_, _, double[]? ganz, _) = Minimieren(s.modell, Zusammenfassen(ziel), loeser, zeit, aufhoeren: aufhoeren, zwischen: zwischen is null ? null : w => zwischen(s.Plan(w)));
            return ganz is null ? null : s.Plan(ganz);
        }

        // Jede Ansetzung des alten Plans kostet im Ziel etwas (zufällig gewichtet): Mit dem C-Ziel allein blieb HiGHS beim alten
        // Plan (R3: kein Spiel anders), weil er dort schon gut ist.
        double[] x = s.Abbilden(start, out int fremd);
        if (fremd > 0)
        {
            return null;
        }

        double abstand = Math.Exp(Math.Log(KleinstesGewicht) * ((2 * zufall.NextDouble()) - 1));
        ziel.AddRange(s.termine.Where(t => x[t.Spalte] > 0.5).Select(t => (t.Spalte, abstand)));
        List<(int Spalte, double Faktor)> alles = Zusammenfassen(ziel);
        return s.Ausschnitte(start, x, alles, loeser, zufall, zeit, aufhoeren, zwischen);
    }

    /// <summary>
    /// Wie die Teilneuplanung, aber mit eigenem Ziel: Ausgehend vom alten Plan werden immer wieder die Spiele einiger zufälliger
    /// Mannschaften freigegeben und mit HiGHS neu gesetzt (alle übrigen bleiben). Das ganze Modell auf einmal war bei A und B beim
    /// Optimum zu schwer: In 20 s fand HiGHS keinen besseren Plan als den alten (R3).
    /// </summary>
    private IReadOnlyList<Spiel>? Ausschnitte(IReadOnlyList<Spiel> start, double[] x, List<(int Spalte, double Faktor)> ziel, ISchrankenloeser loeser, Random zufall, TimeSpan zeit, Func<bool>? aufhoeren, Action<IReadOnlyList<Spiel>>? zwischen)
    {
        // Je Ansetzungsspalte eine Zeile, die sie auf ihren Wert festhält (frei: 0 bis 1).
        (int Spalte, int Heim, int Gast)[] ansetzung = [
            .. termine.Select(t => (t.Spalte, d.SpielHeim[t.Spiel], d.SpielGast[t.Spiel])),
            .. ohneTermin.Select(u => (u.Spalte, d.SpielHeim[u.Spiel], d.SpielGast[u.Spiel])),
        ];
        int ersteZeile = modell.Zeilen;
        foreach ((int spalte, _, _) in ansetzung)
        {
            modell.Zeile([spalte], x[spalte], x[spalte]);
        }

        // Hilfsspalten zum alten Plan ergänzen (Ansetzungen fest).
        double[]? aktuell = Minimieren(modell, ziel, loeser, zeit, aufhoeren: aufhoeren).Werte;
        if (aktuell is null)
        {
            return null;
        }

        var uhr = System.Diagnostics.Stopwatch.StartNew();
        int groesse = Math.Max(2, d.N / 3);
        bool geaendert = false;
        while (uhr.Elapsed < zeit && aufhoeren?.Invoke() != true)
        {
            var frei = new HashSet<int>(Enumerable.Range(0, d.N).OrderBy(_ => zufall.Next()).Take(groesse));
            for (int i = 0; i < ansetzung.Length; i++)
            {
                (int spalte, int heim, int gast) = ansetzung[i];
                double v = Math.Round(aktuell[spalte]);
                bool offen = frei.Contains(heim) && frei.Contains(gast);
                modell.ZeileGrenzen(ersteZeile + i, offen ? 0 : v, offen ? 1 : v);
            }

            TimeSpan rest = zeit - uhr.Elapsed;
            TimeSpan schritt = rest < TimeSpan.FromSeconds(5) ? rest : TimeSpan.FromSeconds(5);
            if (schritt <= TimeSpan.Zero)
            {
                break;
            }

            double[]? neu = Minimieren(modell, ziel, loeser, schritt, aktuell, aufhoeren).Werte;
            if (neu is not null && Wert(ziel, neu) < Wert(ziel, aktuell) - 0.5)
            {
                aktuell = neu;
                geaendert = true;
                zwischen?.Invoke(Plan(aktuell));
            }
        }

        return geaendert ? Plan(aktuell) : start;
    }
}

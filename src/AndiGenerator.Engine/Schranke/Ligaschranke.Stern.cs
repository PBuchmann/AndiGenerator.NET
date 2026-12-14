// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using System.Diagnostics;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Der „Stern“ zum Abwägen (Peter, 25.11.2026): je Soll- und Kann-Kriterium, wie weit es sich ohne Nachteil, mit kleinem und
/// großem Preis und bestenfalls verbessern lässt – Muss bleibt dabei immer geschützt.
/// </summary>
public sealed partial class Ligaschranke
{
    /// <summary>Gewicht des Kriteriums gegenüber den übrigen im Ziel (erst das Kriterium, dann möglichst wenig Preis).</summary>
    private const double Vorrang = 100;

    /// <summary>
    /// Berechnet den Stern eines Plans: je Soll- und Kann-Kriterium mit Verstößen im Plan eine Rechnung je
    /// <see cref="Sternstufe"/>. Gesucht wird mit der Teilneuplanung (das ganze Modell kam in einer Minute nicht vom Plan weg);
    /// für Soll-Kriterien rechnet HiGHS ohne Nachteil und bestenfalls auch die bewiesene Grenze. Ziel ist immer zuerst das
    /// Kriterium, dann möglichst wenig bei den übrigen (Soll je Verstoß 1, Kann je Kriterium so, dass sein Wert im Plan 1 zählt).
    /// Alle Rechnungen sind unabhängig und laufen gleichzeitig (höchstens <paramref name="gleichzeitig"/>), die wichtigsten
    /// Kriterien zuerst.
    /// </summary>
    /// <param name="staffel">Die Staffel (bei „nur Rückrunde“ mit der Vorrunde als bestehendem Plan).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="loeser">Der Löser (HiGHS).</param>
    /// <param name="einteilung">Die Einteilung der Kriterien.</param>
    /// <param name="plan">Der Plan.</param>
    /// <param name="regel">Zeitgrenze nach Fortschritt je Rechnung (die Teilneuplanung nutzt <see cref="Laufzeitregel.Hoechstens"/>).</param>
    /// <param name="gleichzeitig">So viele Rechnungen höchstens gleichzeitig (mindestens 1).</param>
    /// <param name="aufhoeren">Bricht ab (auch mitten in einem Lauf von HiGHS), oder <c>null</c>.</param>
    /// <param name="fertig">Bekommt jede fertige Rechnung sofort, oder <c>null</c>.</param>
    /// <param name="weitereStarts">
    /// Weitere Pläne als Startpunkte für die Soll-Achsen, z. B. die Pläne von HiGHS für „Muss + Kriterium“ (die Teilneuplanung
    /// kommt vom Plan aus oft nicht dorthin: R21 Parallele Spiele 2 → 1); eine Rechnung beginnt beim besten, der ihre Grenzen
    /// einhält. <c>null</c> = nur der Plan.
    /// </param>
    /// <param name="nur">Nur diese Achsen rechnen, oder <c>null</c> = alle.</param>
    /// <param name="achsenBekannt">Bekommt die Achsen, sobald sie feststehen (vor der ersten Rechnung), oder <c>null</c>.</param>
    /// <param name="stufen">Nur diese Stufen rechnen (z. B. nur „ohne Nachteil“), oder <c>null</c> = alle.</param>
    /// <returns>Die Achsen in der Reihenfolge der Einteilung; <c>null</c>, wenn es kein Modell gibt oder der Plan nicht passt.</returns>
    public static IReadOnlyList<Sternachse>? Stern(
        Staffel staffel,
        Berechnungsoptionen optionen,
        ISchrankenloeser loeser,
        Stufeneinteilung einteilung,
        IReadOnlyList<Spiel> plan,
        Laufzeitregel regel,
        int gleichzeitig,
        Func<bool>? aufhoeren = null,
        Action<Sternrechnung>? fertig = null,
        IReadOnlyList<IReadOnlyList<Spiel>>? weitereStarts = null,
        IReadOnlyCollection<Kostenkriterium>? nur = null,
        Action<IReadOnlyList<Kostenkriterium>>? achsenBekannt = null,
        IReadOnlyCollection<Sternstufe>? stufen = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(loeser);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(regel);
        RefPlan referenz = RefPlan.Laden(optionen.Rundenplanung == Rundenplanung.NurRueckrunde ? staffel : staffel with { BestehenderSpielplan = [] }, optionen);
        var d = new KernDefinition(referenz);
        if (Grund(d) is not null)
        {
            return null;
        }

        Stufeneinteilung voll = einteilung.Vervollstaendigt();
        Sternmodell? basis = Sternvorbereiten(d, voll, plan, loeser, aufhoeren);
        if (basis is null)
        {
            return null;
        }

        Dictionary<Kostenkriterium, int> werte = basis.Werte;
        List<Kostenkriterium> soll = [.. voll.B.Where(basis.Ziele.ContainsKey)];
        List<Kostenkriterium> kann = [.. voll.C.Where(basis.Ziele.ContainsKey)];
        List<Kostenkriterium> achsen = [.. soll.Concat(kann).Where(k => werte[k] > 0 && (nur is null || nur.Contains(k)))];
        achsenBekannt?.Invoke(achsen);

        // Erst alle Stufen des wichtigsten Kriteriums, dann des nächsten.
        Sternstufe[] gerechnet = [.. Enum.GetValues<Sternstufe>().Where(st => stufen is null || stufen.Contains(st))];
        var auftraege = achsen.SelectMany(k => gerechnet.Select(st => (Kriterium: k, Stufe: st))).ToList();
        var ergebnisse = new ConcurrentDictionary<(Kostenkriterium, Sternstufe), Sternrechnung>();
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, gleichzeitig) };
        System.Threading.Tasks.Parallel.ForEach(Partitioner.Create(auftraege, EnumerablePartitionerOptions.NoBuffering), parallel, a =>
        {
            if (aufhoeren?.Invoke() == true)
            {
                return;
            }

            // Jede Rechnung auf eigenem Modell (die Teilneuplanung hält darin Ansetzungen fest).
            var uhr = Stopwatch.StartNew();
            Sternmodell? eigen = Sternvorbereiten(d, voll, plan, loeser, aufhoeren);
            if (eigen is null)
            {
                return;
            }

            Ligaschranke s = eigen.Schranke;
            List<Kostenkriterium> andereSoll = [.. soll.Where(j => j != a.Kriterium)];
            List<Kostenkriterium> andereKann = [.. kann.Where(j => j != a.Kriterium)];
            Preisgrenzen(s.modell, eigen.Ziele, werte, andereSoll, andereKann, a.Stufe);

            // Ziel: zuerst das Kriterium, dann möglichst wenig Preis.
            List<(int Spalte, double Faktor)> ziel = Zusammenfassen(
                eigen.Ziele[a.Kriterium].Select(e => (e.Spalte, e.Faktor * Vorrang))
                    .Concat(andereSoll.SelectMany(j => eigen.Ziele[j]))
                    .Concat(andereKann.SelectMany(j => eigen.Ziele[j].Select(e => (e.Spalte, e.Faktor / Math.Max(1, werte[j]))))));

            // Die bewiesene Grenze nur für Soll ohne Nachteil und bestenfalls (für Kann blieb sie in einer Minute bei fast 0).
            int schranke = 0;
            if (soll.Contains(a.Kriterium) && a.Stufe is Sternstufe.OhneNachteil or Sternstufe.Bestenfalls)
            {
                (schranke, _, _, _) = Minimieren(s.modell.Kopie(), eigen.Ziele[a.Kriterium], loeser, regel.Hoechstens, eigen.Start, aufhoeren, regel);
            }

            // Startpunkt: der Plan oder ein weiterer, der die Grenzen dieser Rechnung einhält und im Ziel besser ist.
            (IReadOnlyList<Spiel> start, double[] ansetzung) = (plan, eigen.Ansetzung);
            if (weitereStarts is { Count: > 0 } && soll.Contains(a.Kriterium))
            {
                List<(int Spalte, double Faktor)> alle = Zusammenfassen(eigen.Ziele.Values.SelectMany(z => z));
                double bisher = Wert(ziel, eigen.Start);
                foreach (IReadOnlyList<Spiel> kandidat in weitereStarts.Where(k => k.Count > 0))
                {
                    double[] x = s.Abbilden(kandidat, out int fremd);
                    if (fremd == 0 && aufhoeren?.Invoke() != true && s.Einbetten(s.modell, kandidat, alle, loeser) is { } eingebettet && Wert(ziel, eingebettet) < bisher - 0.5)
                    {
                        (start, ansetzung, bisher) = (kandidat, x, Wert(ziel, eingebettet));
                    }
                }
            }

            IReadOnlyList<Spiel>? besser = s.Ausschnitte(start, ansetzung, ziel, loeser, new Random(((int)a.Kriterium * 8) + (int)a.Stufe), regel.Hoechstens, aufhoeren, null);
            double[]? y = besser is null ? null : s.Einbetten(s.modell, besser, Zusammenfassen(eigen.Ziele.Values.SelectMany(z => z)), loeser);
            Dictionary<Kostenkriterium, int> danach = y is null ? [] : eigen.Ziele.ToDictionary(e => e.Key, e => (int)Math.Round(Wert(e.Value, y)));
            var r = new Sternrechnung(a.Kriterium, a.Stufe, werte[a.Kriterium], danach.TryGetValue(a.Kriterium, out int g) ? g : null, schranke, danach, besser ?? [], uhr.Elapsed.TotalSeconds);
            ergebnisse[(a.Kriterium, a.Stufe)] = r;
            fertig?.Invoke(r);
        });

        return [.. achsen.Select(k => new Sternachse(k, werte[k], [.. gerechnet.Select(st => ergebnisse.GetValueOrDefault((k, st))).OfType<Sternrechnung>()]))];
    }

    /// <summary>
    /// Wie viel die übrigen Kriterien je Stufe kosten dürfen: ohne Nachteil nichts; kleiner Preis Soll zusammen +1 und jedes
    /// Kann-Kriterium +10 % (mindestens +1); großer Preis Soll +3 und Kann +30 % (mindestens +2); bestenfalls frei.
    /// </summary>
    private static void Preisgrenzen(Ganzzahlmodell m, Dictionary<Kostenkriterium, List<(int Spalte, double Faktor)>> ziele, Dictionary<Kostenkriterium, int> werte, List<Kostenkriterium> soll, List<Kostenkriterium> kann, Sternstufe stufe)
    {
        (int sollPlus, double kannAnteil, int kannMindestens) = stufe switch
        {
            Sternstufe.OhneNachteil => (0, 0.0, 0),
            Sternstufe.KleinerPreis => (1, 0.1, 1),
            Sternstufe.GrosserPreis => (3, 0.3, 2),
            _ => (-1, 0.0, 0),
        };
        if (sollPlus < 0)
        {
            return;
        }

        if (stufe == Sternstufe.OhneNachteil)
        {
            foreach (Kostenkriterium j in soll)
            {
                m.Zeile(ziele[j], double.NegativeInfinity, werte[j]);
            }
        }
        else if (soll.Count > 0)
        {
            m.Zeile(Zusammenfassen(soll.SelectMany(j => ziele[j])), double.NegativeInfinity, soll.Sum(j => werte[j]) + sollPlus);
        }

        foreach (Kostenkriterium j in kann)
        {
            int plus = Math.Max(kannMindestens, (int)Math.Floor(werte[j] * kannAnteil));
            m.Zeile(ziele[j], double.NegativeInfinity, werte[j] + plus);
        }
    }

    /// <summary>Ein Modell für den Stern: Spiele ohne Termin und jedes Muss-Kriterium höchstens wie im Plan.</summary>
    private static Sternmodell? Sternvorbereiten(KernDefinition d, Stufeneinteilung voll, IReadOnlyList<Spiel> plan, ISchrankenloeser loeser, Func<bool>? aufhoeren)
    {
        var s = new Ligaschranke(d) { aufhoeren = aufhoeren };
        double[] x = s.Abbilden(plan, out int fremd);
        if (fremd > 0)
        {
            return null;
        }

        // Spiele ohne Termin nicht mehr als im Plan; die genauen Formen gelten nur ohne sie.
        int ohne = (int)Math.Round(s.ohneTermin.Sum(u => x[u.Spalte]));
        s.modell.Zeile(Zusammenfassen(s.ohneTermin.Select(u => (u.Spalte, 1.0))), double.NegativeInfinity, ohne);
        s.genauMoeglich = ohne == 0 && d.Vorgegeben.Length == 0;

        // Je Kriterium sein Ziel (einmal: es legt Hilfsspalten an), dann der Plan im Modell mit seinen Werten.
        var ziele = new Dictionary<Kostenkriterium, List<(int Spalte, double Faktor)>>();
        foreach (Kostenkriterium k in voll.A.Concat(voll.B).Concat(voll.C).Where(Stufeneinteilung.HatAnzahl).Distinct())
        {
            if (s.Ziel(k) is { Count: > 0 } z)
            {
                ziele[k] = Zusammenfassen(z);
            }
        }

        double[]? start = s.Einbetten(s.modell, plan, Zusammenfassen(ziele.Values.SelectMany(z => z)), loeser);
        if (start is null)
        {
            return null;
        }

        Dictionary<Kostenkriterium, int> werte = ziele.ToDictionary(e => e.Key, e => (int)Math.Round(Wert(e.Value, start)));

        // Muss nie schlechter als im Plan (jedes Kriterium für sich: Muss wird nicht untereinander getauscht).
        foreach (Kostenkriterium k in voll.A.Where(ziele.ContainsKey))
        {
            s.modell.Zeile(ziele[k], double.NegativeInfinity, werte[k]);
        }

        return new Sternmodell(s, ziele, werte, start, s.Abbilden(plan, out _));
    }

    /// <summary>Ein vorbereitetes Modell des Sterns.</summary>
    private sealed record Sternmodell(Ligaschranke Schranke, Dictionary<Kostenkriterium, List<(int Spalte, double Faktor)>> Ziele, Dictionary<Kostenkriterium, int> Werte, double[] Start, double[] Ansetzung);
}

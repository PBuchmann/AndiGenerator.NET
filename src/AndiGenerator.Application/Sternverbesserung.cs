// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Application;

/// <summary>
/// Was ohne Nachteil besser geht, nimmt das Programm selbst (Peter, 25.11.2026): In Runden rechnet der Stern nur die Stufe „ohne
/// Nachteil“; von den Plänen, die nach der Bewertung kein Kriterium verschlechtern und eines verbessern, wird der beste übernommen
/// (nach der Rangfolge des Automodus), und die nächste Runde beginnt bei ihm – bis eine Runde nichts mehr findet. Erst danach
/// bleibt im Stern nur, was etwas kostet.
/// </summary>
public static class Sternverbesserung
{
    /// <summary>So viele Runden höchstens.</summary>
    public const int HoechstensRunden = 6;

    /// <summary>Verbessert einen Plan in Runden ohne Nachteil.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Kriterien.</param>
    /// <param name="plan">Der Plan.</param>
    /// <param name="weitere">Weitere Startpunkte für die Soll-Achsen (z. B. die Pläne von HiGHS für „Muss + Kriterium“).</param>
    /// <param name="regel">Zeitgrenze je Rechnung.</param>
    /// <param name="gleichzeitig">So viele Rechnungen höchstens gleichzeitig.</param>
    /// <param name="aufhoeren">Bricht ab, oder <c>null</c>.</param>
    /// <param name="schritt">Bekommt jeden übernommenen Schritt, oder <c>null</c>.</param>
    /// <param name="runde">Bekommt den Beginn jeder Runde (ab 1), oder <c>null</c>.</param>
    /// <returns>Der beste Plan (der alte, wenn nichts ohne Nachteil besser ging) und die Schritte.</returns>
    public static (IReadOnlyList<Spiel> Plan, IReadOnlyList<Sternschritt> Schritte) OhneNachteil(
        Staffel staffel,
        Berechnungsoptionen optionen,
        Stufeneinteilung einteilung,
        IReadOnlyList<Spiel> plan,
        IReadOnlyList<IReadOnlyList<Spiel>> weitere,
        Laufzeitregel regel,
        int gleichzeitig,
        Func<bool>? aufhoeren = null,
        Action<Sternschritt>? schritt = null,
        Action<int>? runde = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(weitere);
        ArgumentNullException.ThrowIfNull(regel);
        var schritte = new List<Sternschritt>();
        if (!Highsbruecke.Verfuegbar)
        {
            return (plan, schritte);
        }

        Stufeneinteilung voll = einteilung.Vervollstaendigt();
        IReadOnlyList<Spiel> bester = plan;
        for (int r = 1; r <= HoechstensRunden && aufhoeren?.Invoke() != true; r++)
        {
            runde?.Invoke(r);
            Planbewertung basis = Bewerten(staffel, optionen, bester);
            double[] vorher = Stufeneinteilung.Anzahlen(basis).Anzahl;
            Stufenwert wertVorher = voll.Zaehlen(basis);
            IReadOnlyList<Sternachse>? achsen = Ligaschranke.Stern(
                staffel,
                optionen,
                new Highsbruecke(),
                voll,
                bester,
                regel,
                gleichzeitig,
                aufhoeren,
                weitereStarts: weitere,
                stufen: [Sternstufe.OhneNachteil]);
            if (achsen is null || aufhoeren?.Invoke() == true)
            {
                break;
            }

            // Kandidaten: nach der Bewertung kein Kriterium schlechter, das der Achse besser.
            (Sternrechnung Rechnung, Stufenwert Wert, double[] Anzahl)? wahl = null;
            foreach (Sternrechnung rechnung in achsen.SelectMany(a => a.Rechnungen).Where(x => x.Plan.Count > 0))
            {
                Planbewertung b = Bewerten(staffel, optionen, rechnung.Plan);
                double[] nachher = Stufeneinteilung.Anzahlen(b).Anzahl;
                Stufenwert w = voll.Zaehlen(b);
                bool keinNachteil = w.Harte <= wertVorher.Harte
                    && Enumerable.Range(0, nachher.Length).All(i => !Stufeneinteilung.HatAnzahl((Kostenkriterium)i) || nachher[i] <= vorher[i] + 1e-9);
                int k = (int)rechnung.Kriterium;
                if (keinNachteil && nachher[k] < vorher[k] - 0.5 && (wahl is null || Stufenvergleich.Besser(w, wahl.Value.Wert)))
                {
                    wahl = (rechnung, w, nachher);
                }
            }

            if (wahl is not { } gewaehlt)
            {
                break;
            }

            int kk = (int)gewaehlt.Rechnung.Kriterium;
            var neu = new Sternschritt(r, gewaehlt.Rechnung.Kriterium, (int)Math.Round(vorher[kk]), (int)Math.Round(gewaehlt.Anzahl[kk]), gewaehlt.Rechnung.Plan);
            schritte.Add(neu);
            schritt?.Invoke(neu);
            bester = gewaehlt.Rechnung.Plan;
        }

        return (bester, schritte);
    }

    private static Planbewertung Bewerten(Staffel staffel, Berechnungsoptionen optionen, IReadOnlyList<Spiel> plan) =>
        Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen);
}

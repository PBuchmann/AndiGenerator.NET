// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Application;

/// <summary>
/// Die Kennzahlen eines Plans zur Wahl (<see cref="Planauswahl"/>), immer nach der Einteilung der Staffel gezählt, damit die
/// Schwerpunkte vergleichbar sind: Pflicht (mit harten Fehlern) und Wünsche ohne den Heim-/Auswärtswechsel.
/// </summary>
/// <param name="Pflicht">Verstöße der Pflicht und harte Fehler.</param>
/// <param name="Wuensche">Verstöße der Wünsche der Vereine.</param>
/// <param name="Wechsel">Heim-/Auswärtswechsel und lange Serien.</param>
/// <param name="Doppelbelastungen">3-Tage-Abstand und 2 Spiele pro Woche.</param>
/// <param name="Anzahl">Je Kriterium die Verstöße.</param>
public sealed record Planmerkmale(int Pflicht, int Wuensche, int Wechsel, int Doppelbelastungen, IReadOnlyDictionary<Kostenkriterium, int> Anzahl)
{
    /// <summary>Zählt einen Plan.</summary>
    /// <param name="staffel">Die Staffel (ihre Einteilung ist der Maßstab).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="plan">Der Plan.</param>
    /// <returns>Die Kennzahlen.</returns>
    public static Planmerkmale Zaehlen(Staffel staffel, Berechnungsoptionen optionen, IReadOnlyList<Spiel> plan)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        return Aus(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen), Stufeneinteilung.FuerStaffel(staffel));
    }

    /// <summary>Die Kennzahlen aus einer Bewertung.</summary>
    /// <param name="b">Die Bewertung des Plans.</param>
    /// <param name="e">Die Einteilung der Staffel (der Maßstab, nicht die des Schwerpunkts).</param>
    /// <returns>Die Kennzahlen.</returns>
    public static Planmerkmale Aus(Planbewertung b, Stufeneinteilung e)
    {
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(e);
        (double[] anzahl, _) = Stufeneinteilung.Anzahlen(b);
        Dictionary<Kostenkriterium, int> je = Enum.GetValues<Kostenkriterium>().Where(Stufeneinteilung.HatAnzahl).ToDictionary(k => k, k => (int)Math.Round(anzahl[(int)k]));
        int Summe(IEnumerable<Kostenkriterium> ks) => ks.Sum(k => je.GetValueOrDefault(k));
        Kostenkriterium[] wechsel = [Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie];
        Stufenwert w = e.Zaehlen(b);
        return new Planmerkmale(
            w.Harte + Summe(e.A.Except(wechsel)),
            Summe(e.B.Except(wechsel)),
            Summe(wechsel),
            Summe(Variantensuche.Hochstufbar),
            je);
    }
}

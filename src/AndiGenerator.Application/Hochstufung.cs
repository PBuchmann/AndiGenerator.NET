// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>
/// Kann-Kriterien hochstufen in einfachen Klassen (Peter, 15.12.2026; <see cref="Variantensuche.Hochstufbar"/>): erst als Pflicht,
/// sonst als Wunsch – wenn der Plan von HiGHS „Pflicht + Kriterium“ bzw. „Wunsch + Kriterium“ die übrige Pflicht nicht
/// verschlechtert und die Wünsche höchstens um die <see cref="Grenzversuch.Wunschtoleranz"/> steigen. Das Kriterium selbst darf
/// dabei nicht schlechter werden als jetzt. Ohne Oberfläche, damit es auch <c>andigen ablauf</c> rechnen kann.
/// </summary>
public static class Hochstufung
{
    /// <summary>Entscheidet für ein Kriterium.</summary>
    /// <param name="k">Das Kriterium (jetzt in C).</param>
    /// <param name="basis">Die Einteilung jetzt.</param>
    /// <param name="jetzt">Die Verstöße des besten Plans je Kriterium.</param>
    /// <param name="harteJetzt">Seine harten Fehler.</param>
    /// <param name="alsA">Die Verstöße des Plans von HiGHS mit dem Kriterium in A, oder <c>null</c> (noch keiner).</param>
    /// <param name="alsB">Dasselbe mit dem Kriterium in B, oder <c>null</c>.</param>
    /// <param name="e">Die Toleranz bei den Wünschen, oder <c>null</c> (Standard).</param>
    /// <returns>Das Ergebnis, wenn hochgestuft werden soll; sonst <c>null</c> (nicht oder noch nicht).</returns>
    public static Hochstufungsergebnis? Pruefen(
        Kostenkriterium k,
        Stufeneinteilung basis,
        IReadOnlyDictionary<Kostenkriterium, int> jetzt,
        int harteJetzt,
        (IReadOnlyDictionary<Kostenkriterium, int> Werte, int Harte)? alsA,
        (IReadOnlyDictionary<Kostenkriterium, int> Werte, int Harte)? alsB,
        Grenzeinstellungen? e = null)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(jetzt);
        static int Summe(IEnumerable<Kostenkriterium> ks, IReadOnlyDictionary<Kostenkriterium, int> w) => ks.Sum(j => w.GetValueOrDefault(j));
        int aJetzt = Summe(basis.A, jetzt) + harteJetzt;
        int bJetzt = Summe(basis.B, jetzt);
        int erlaubt = bJetzt + Grenzversuch.Wunschtoleranz(bJetzt, e);
        int vorher = jetzt.GetValueOrDefault(k);
        foreach ((Stufe ziel, (IReadOnlyDictionary<Kostenkriterium, int> Werte, int Harte)? plan) in new[] { (Stufe.A, alsA), (Stufe.B, alsB) })
        {
            if (plan is not { } p)
            {
                // Erst die Pflicht abwarten, bevor es als Wunsch versucht wird.
                return null;
            }

            int nachher = p.Werte.GetValueOrDefault(k);
            int wuensche = Summe(basis.B, p.Werte);
            if (p.Harte <= harteJetzt && Summe(basis.A, p.Werte) + p.Harte <= aJetzt && wuensche <= erlaubt && nachher <= vorher)
            {
                return new Hochstufungsergebnis(ziel, vorher, nachher, bJetzt, wuensche);
            }
        }

        return null;
    }
}

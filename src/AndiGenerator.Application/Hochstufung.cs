// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>
/// Kann-Kriterien in die Pflicht (Peter, 16.12.2026, nach <c>andigen ablauf</c>: in der Kreisklasse und der Verbandsliga gingen
/// 3-Tage-Abstand und 2 Spiele pro Woche als Pflicht ohne Preis auf null, in der Verbandsoberliga kostete es eine Pflicht und
/// 23 Wünsche; Grenzversuche brachten nichts über die Streuung hinaus). Verglichen wird der Plan von HiGHS „Pflicht + alle
/// <see cref="Variantensuche.Hochstufbar"/>“ mit dem besten Plan jetzt: Die Pflicht darf nicht schlechter werden, die Wünsche
/// höchstens um die <see cref="Grenzversuch.Wunschtoleranz"/> steigen, und die Kriterien selbst dürfen nicht schlechter werden.
/// Ohne Oberfläche, damit es auch <c>andigen ablauf</c> rechnen kann.
/// </summary>
public static class Hochstufung
{
    /// <summary>Vergleicht den Plan „alle in die Pflicht“ mit dem Plan jetzt.</summary>
    /// <param name="kriterien">Die Kriterien, die in die Pflicht sollen (jetzt in C).</param>
    /// <param name="basis">Die Einteilung jetzt.</param>
    /// <param name="jetzt">Die Verstöße des besten Plans je Kriterium.</param>
    /// <param name="harteJetzt">Seine harten Fehler.</param>
    /// <param name="alsPflicht">Die Verstöße und harten Fehler des Plans von HiGHS mit den Kriterien in A.</param>
    /// <param name="e">Die Toleranz bei den Wünschen, oder <c>null</c> (Standard).</param>
    /// <returns>Der Vergleich.</returns>
    public static Hochstufungsergebnis Pruefen(
        IReadOnlyCollection<Kostenkriterium> kriterien,
        Stufeneinteilung basis,
        IReadOnlyDictionary<Kostenkriterium, int> jetzt,
        int harteJetzt,
        (IReadOnlyDictionary<Kostenkriterium, int> Werte, int Harte) alsPflicht,
        Grenzeinstellungen? e = null)
    {
        ArgumentNullException.ThrowIfNull(kriterien);
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(jetzt);
        static int Summe(IEnumerable<Kostenkriterium> ks, IReadOnlyDictionary<Kostenkriterium, int> w) => ks.Sum(j => w.GetValueOrDefault(j));
        int pflichtVorher = Summe(basis.A, jetzt) + harteJetzt;
        int pflichtNachher = Summe(basis.A, alsPflicht.Werte) + alsPflicht.Harte;
        int wuenscheVorher = Summe(basis.B, jetzt);
        int wuenscheNachher = Summe(basis.B, alsPflicht.Werte);
        int vorher = Summe(kriterien, jetzt);
        int nachher = Summe(kriterien, alsPflicht.Werte);
        bool lohnt = pflichtNachher <= pflichtVorher
            && wuenscheNachher <= wuenscheVorher + Grenzversuch.Wunschtoleranz(wuenscheVorher, e)
            && nachher <= vorher;
        return new Hochstufungsergebnis(lohnt, vorher, nachher, pflichtVorher, pflichtNachher, wuenscheVorher, wuenscheNachher);
    }
}

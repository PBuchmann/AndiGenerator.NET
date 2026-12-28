// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Der Maßstab der Punkte im Meinl-Generator (28.12.2026): Die leichten Verstöße haben überall dasselbe Verhältnis zueinander, aber je
/// nach Verband und Klasse kostet jeder 100.000 / (1 + Summe) Punkte, aufgerundet. Damit gehen 19 Pläne des DTTB, elf des BaTTV, fünf des
/// TTVWH und vier des BTTV auf den Punkt genau auf. Die schweren Verstöße haben feste Preise.
/// </summary>
/// <param name="Summe">Der Teiler: BTTV, BaTTV und HTTV 80, DTTB 100, TTVWH 70; in Klassen mit Koppelterminen 50 mehr, wo Koppeln zählen.</param>
/// <param name="Pflichtspiel">Ein fehlendes Pflichtspiel.</param>
/// <param name="Heimkoppel">Ein fehlendes unbedingtes Heimkoppelspiel.</param>
/// <param name="ZuVieleSpiele">Ein Spiel zu viel an einem Tag.</param>
public sealed record Meinlmassstab(int Summe, int Pflichtspiel, int Heimkoppel, int ZuVieleSpiele)
{
    /// <summary>Holt einen Wert, der angibt, ob parallele Spiele einer Schwestermannschaft Punkte kosten (nur im BTTV).</summary>
    public bool MitParallelen { get; init; }

    /// <summary>Holt den Maßstab von BaTTV und HTTV.</summary>
    public static Meinlmassstab Standard { get; } = new(80, 69566, 0, 34783);

    /// <summary>Der Maßstab des DTTB.</summary>
    /// <param name="mitKoppeln">Ob es in der Klasse Koppeltermine gibt.</param>
    /// <returns>Der Maßstab.</returns>
    public static Meinlmassstab Dttb(bool mitKoppeln) => new(mitKoppeln ? 150 : 100, 80000, 60000, 80000);

    /// <summary>Der Maßstab des BTTV.</summary>
    /// <param name="mitKoppeln">Ob es in der Klasse Koppeltermine gibt.</param>
    /// <returns>Der Maßstab.</returns>
    public static Meinlmassstab Bttv(bool mitKoppeln) => new(mitKoppeln ? 130 : 80, 66667, 50000, 66667) { MitParallelen = true };

    /// <summary>Der Maßstab des TTVWH.</summary>
    /// <param name="mitKoppeln">Ob es in der Klasse Koppeltermine gibt.</param>
    /// <returns>Der Maßstab.</returns>
    public static Meinlmassstab Ttvwh(bool mitKoppeln) => new(mitKoppeln ? 120 : 70, 80000, 60000, 80000);

    /// <summary>Was ein leichter Verstoß kostet, gemessen an einer Mannschaft ohne Spiel in der letzten Woche (BaTTV: 1.235 Punkte).</summary>
    /// <param name="zehntel">Sein Gewicht in Zehnteln; ein Tag zu langer Pause hat eines.</param>
    /// <returns>Die Punkte.</returns>
    public int Punkte(int zehntel) => (int)Math.Ceiling(zehntel * 10_000.0 / (1 + Summe));
}

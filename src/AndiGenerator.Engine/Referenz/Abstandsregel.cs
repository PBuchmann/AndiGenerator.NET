// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Referenz;

/// <summary>
/// Wann zwei Spiele einer Mannschaft zu eng beieinander liegen (Kriterium „Mindestabstand“, Peter, 20.12.2026; bis dahin fest
/// höchstens drei Tage, Original <c>mktEngeTermine</c>). Gilt für Kostenrechnung, Referenz und Schranke gleich.
/// </summary>
internal static class Abstandsregel
{
    /// <summary>Ob zwei Spieltage zu eng beieinander liegen.</summary>
    /// <param name="tag1">Der frühere Tag (Delphi-Tageszahl).</param>
    /// <param name="tag2">Der spätere Tag.</param>
    /// <param name="mindestabstand">Mindestabstand in Tagen: weniger ist ein Verstoß.</param>
    /// <param name="wochenende">
    /// Statt des Mindestabstands: höchstens ein Spiel je Kalenderwoche (Montag bis Sonntag), gezählt wie Meinl beim HTTV (25.12.2026);
    /// Sonntag und Montag danach bleiben zu eng.
    /// </param>
    /// <returns><c>true</c> bei einem Verstoß.</returns>
    public static bool ZuEng(int tag1, int tag2, int mindestabstand, bool wochenende)
    {
        int abstand = tag2 - tag1;
        if (abstand < 0)
        {
            return false;
        }

        if (!wochenende)
        {
            return abstand < mindestabstand;
        }

        // Delphi-Tag 0 ist ein Samstag, Tag 2 ein Montag.
        return abstand <= 1 || (tag1 + 5) / 7 == (tag2 + 5) / 7;
    }

    /// <summary>Wie viele Tage auseinander zwei Spiele höchstens sein können, um zu eng zu sein.</summary>
    /// <param name="mindestabstand">Mindestabstand in Tagen.</param>
    /// <param name="wochenende">Ein Wochenende muss dazwischen liegen.</param>
    /// <returns>Die Reichweite in Tagen.</returns>
    public static int Reichweite(int mindestabstand, bool wochenende) => wochenende ? 6 : mindestabstand - 1;

    /// <summary>Die Basis der Kosten (<c>(Basis / (Abstand + 1))^4,3</c>; im Original 4).</summary>
    /// <param name="mindestabstand">Mindestabstand in Tagen.</param>
    /// <param name="wochenende">Ein Wochenende muss dazwischen liegen.</param>
    /// <returns>Die Basis.</returns>
    public static double Basis(int mindestabstand, bool wochenende) => wochenende ? 7.0 : mindestabstand;
}

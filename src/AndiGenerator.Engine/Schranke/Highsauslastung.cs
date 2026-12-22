// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Wie viele HiGHS-Rechnungen gerade laufen (untere Schranke, Alternativen, Teilneuplanung; je Rechnung ein Kern). Der
/// Automodus lässt dafür ebenso viele Rechen-Threads der Inseln ruhen (Vorrang für HiGHS). Mehr als
/// <see cref="Rechnerausstattung.HighsGleichzeitig"/> + 1 Rechnungen der Schranke laufen nicht gleichzeitig; weitere warten
/// (Peter, 15.12.2026: jede kostet einige Hundert MB, auf Rechnern mit vielen Kernen kamen sonst mehrere GB zusammen).
/// </summary>
public static class Highsauslastung
{
    /// <summary>
    /// Die Plätze: so viele, wie gleichzeitig gerechnet werden darf, und einer mehr – Stufe C und die Proben füllen die übrigen
    /// (<see cref="Rechnerausstattung.HighsGleichzeitig"/>), und eine Rechnung daneben (Hauptkette, Stern, Varianten) soll nicht
    /// warten, bis eine ganze Runde fertig ist.
    /// </summary>
    private static readonly SemaphoreSlim Plaetze = new(Rechnerausstattung.HighsGleichzeitig + 1);

    private static int laufend;

    /// <summary>Holt die Zahl der Fäden, auf denen HiGHS und CP-SAT gerade rechnen.</summary>
    public static int Laufend => Volatile.Read(ref laufend);

    /// <summary>
    /// Wartet auf einen freien Platz für eine Rechnung der Schranke (alle 0,2 s prüft es <paramref name="aufhoeren"/>).
    /// </summary>
    /// <param name="aufhoeren">Bricht das Warten ab, oder <c>null</c>.</param>
    /// <returns><c>true</c> mit Platz (danach <see cref="Freigeben"/>), <c>false</c> nach Abbruch.</returns>
    internal static bool PlatzNehmen(Func<bool>? aufhoeren)
    {
        while (!Plaetze.Wait(200))
        {
            if (aufhoeren?.Invoke() == true)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gibt den Platz einer Rechnung der Schranke frei.</summary>
    internal static void Freigeben() => Plaetze.Release();

    /// <summary>Eine Rechnung beginnt.</summary>
    /// <param name="faeden">So viele Fäden nutzt sie.</param>
    internal static void Beginnt(int faeden) => Interlocked.Add(ref laufend, faeden);

    /// <summary>Eine Rechnung endet.</summary>
    /// <param name="faeden">So viele Fäden hat sie genutzt.</param>
    internal static void Endet(int faeden) => Interlocked.Add(ref laufend, -faeden);
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

namespace AndiGenerator.Cli;

/// <summary>
/// Bittet Windows, während der langen Vergleiche (<c>andigen ablauf</c>, <c>andigen schwerpunkte</c>) nicht in den
/// Energiesparmodus zu gehen (Peter, 17.12.2026: der Laptop schlief mitten im Test ein). Wie in der Oberfläche
/// (<c>AndiGenerator.UI.Energiesparen</c>): ändert keine Einstellung, der Bildschirm darf ausgehen, und die Bitte endet mit dem
/// Befehl (spätestens mit dem Programm).
/// </summary>
internal sealed class Energiesparen : IDisposable
{
    /// <summary>Die Bitte gilt fortlaufend (bis zum nächsten Aufruf).</summary>
    private const uint FortlaufendFlag = 0x80000000;

    /// <summary>Das System soll nicht in den Energiesparmodus gehen.</summary>
    private const uint SystemFlag = 0x00000001;

    /// <summary>Auch der Bildschirm soll an bleiben.</summary>
    private const uint BildschirmFlag = 0x00000002;

    private Energiesparen(bool bildschirm)
    {
        Setzen(bildschirm ? SystemFlag | BildschirmFlag : SystemFlag);
    }

    /// <summary>Hält den Rechner wach, bis das Ergebnis entsorgt wird (auf dem Hauptfaden aufrufen).</summary>
    /// <param name="bildschirm">
    /// Ob auch der Bildschirm an bleibt (Peter, 27.12.2026: Test ohne Netzteil). Im Akkubetrieb beendet Windows auf neueren Laptops die
    /// Bitte sonst einige Minuten nach der eingestellten Schlafenszeit.
    /// </param>
    /// <returns>Gibt beim Entsorgen den Energiesparmodus wieder frei.</returns>
    public static Energiesparen Verhindern(bool bildschirm = false) => new(bildschirm);

    /// <inheritdoc/>
    public void Dispose() => Setzen(0);

    private static void Setzen(uint bitte)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = SetThreadExecutionState(FortlaufendFlag | bitte);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);
}

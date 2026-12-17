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

    private Energiesparen()
    {
        Setzen(wach: true);
    }

    /// <summary>Hält den Rechner wach, bis das Ergebnis entsorgt wird (auf dem Hauptfaden aufrufen).</summary>
    /// <returns>Gibt beim Entsorgen den Energiesparmodus wieder frei.</returns>
    public static Energiesparen Verhindern() => new();

    /// <inheritdoc/>
    public void Dispose() => Setzen(wach: false);

    private static void Setzen(bool wach)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = SetThreadExecutionState(wach ? FortlaufendFlag | SystemFlag : FortlaufendFlag);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);
}

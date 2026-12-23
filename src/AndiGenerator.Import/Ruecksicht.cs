// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;

namespace AndiGenerator.Import;

/// <summary>
/// Lässt andere Programme vor, solange ein Löser mit eigenen Fäden rechnet (23.12.2026): Die Fäden von CP-SAT laufen mit normaler
/// Priorität und bremsten sonst den ganzen Rechner. Nur unter Windows – andere Systeme erlauben die Rückkehr zur alten Priorität nicht.
/// </summary>
internal static class Ruecksicht
{
    private static readonly Lock Sperre = new();
    private static int laufend;
    private static ProcessPriorityClass vorher;

    /// <summary>Ein Löser beginnt; beim Freigeben endet er.</summary>
    /// <returns>Zum Freigeben.</returns>
    public static IDisposable Nehmen()
    {
        lock (Sperre)
        {
            if (laufend++ == 0)
            {
                Setzen(prozess =>
                {
                    vorher = prozess.PriorityClass;
                    prozess.PriorityClass = ProcessPriorityClass.BelowNormal;
                });
            }
        }

        return new Ende();
    }

    private static void Setzen(Action<Process> aendern)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            using Process prozess = Process.GetCurrentProcess();
            aendern(prozess);
        }
        catch (Exception fehler) when (fehler is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            // Ohne Rücksicht weiterrechnen.
        }
    }

    private sealed class Ende : IDisposable
    {
        private bool fertig;

        public void Dispose()
        {
            if (!Interlocked.Exchange(ref fertig, true))
            {
                Zurueckgeben();
            }
        }

        private static void Zurueckgeben()
        {
            lock (Sperre)
            {
                if (--laufend == 0 && vorher != 0)
                {
                    Setzen(prozess => prozess.PriorityClass = vorher);
                }
            }
        }
    }
}

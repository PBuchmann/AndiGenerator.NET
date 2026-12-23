// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;

namespace AndiGenerator.Import;

/// <summary>
/// Hält die Oberfläche und andere Programme flüssig, solange CP-SAT rechnet (Peter, 23.12.2026: Selbst die Uhr der Anzeige blieb
/// stehen). CP-SAT startet eigene Fäden mit normaler Priorität; sie verdrängten die Oberfläche und auch Fäden der Suche, die gerade
/// eine Sperre hielten. Deshalb bekommen unter Windows alle Rechenfäden dieselbe niedrige Priorität, und ein bis zwei Kerne bleiben
/// für die Oberfläche frei. Andere Systeme verteilen die Rechenzeit von selbst gleichmäßig.
/// </summary>
internal static class Ruecksicht
{
    /// <summary>Ab diesem Anteil eines Kerns gilt ein neuer Faden als Rechenfaden.</summary>
    private const double AnteilRechenfaden = 0.15;

    private static readonly TimeSpan Takt = TimeSpan.FromMilliseconds(400);
    private static readonly Lock Sperre = new();

    /// <summary>Je Faden die zuletzt gemessene Rechenzeit.</summary>
    private static readonly Dictionary<int, TimeSpan> Zeiten = [];

    /// <summary>Die angepassten Fäden mit ihrem Beginn: Windows vergibt die Nummern beendeter Fäden neu.</summary>
    private static readonly Dictionary<int, DateTime> Angepasst = [];

    private static readonly Stopwatch Uhr = Stopwatch.StartNew();
    private static DateTime? ersterLauf;
    private static TimeSpan letzteMessung;
    private static Timer? waechter;
    private static int laufend;

    /// <summary>CP-SAT beginnt; beim Freigeben endet er.</summary>
    /// <returns>Zum Freigeben (auf demselben Faden).</returns>
    public static IDisposable Nehmen()
    {
        lock (Sperre)
        {
            if (laufend++ == 0 && OperatingSystem.IsWindows())
            {
                // Etwas früher, damit die Fäden dieses Laufs sicher dazugehören.
                ersterLauf ??= DateTime.Now.AddMilliseconds(-50);
                Zeiten.Clear();
                letzteMessung = Uhr.Elapsed;
                waechter = new Timer(_ => Takten(), null, Takt / 4, Takt);
            }
        }

        return new Ende(new Fadenvorrang());
    }

    /// <summary>
    /// Die Kerne, auf denen gerechnet wird: alle bis auf die ersten – ab vier Kernen bleibt einer frei, ab acht zwei; darunter und bei
    /// mehr als 64 keine Vorgabe.
    /// </summary>
    /// <param name="kerne">Logische Prozessoren.</param>
    /// <returns>Die Maske, 0 = keine Vorgabe.</returns>
    internal static long Rechenkerne(int kerne)
    {
        if (kerne is < 4 or > 64)
        {
            return 0;
        }

        long alle = kerne == 64 ? -1L : (1L << kerne) - 1;
        return alle & ~(kerne >= 8 ? 3L : 1L);
    }

    private static void Takten()
    {
        if (!OperatingSystem.IsWindows() || !Sperre.TryEnter())
        {
            return;
        }

        try
        {
            if (laufend > 0)
            {
                Anpassen();
            }
        }
        catch (Exception fehler) when (fehler is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            // Beim nächsten Takt wieder.
        }
        finally
        {
            Sperre.Exit();
        }
    }

    [SupportedOSPlatform("windows")]
    private static void Anpassen()
    {
        TimeSpan jetzt = Uhr.Elapsed;
        double vergangen = Math.Max(1, (jetzt - letzteMessung).TotalMilliseconds);
        letzteMessung = jetzt;
        using Process prozess = Process.GetCurrentProcess();
        long maske = Rechenkerne(Environment.ProcessorCount) & (long)prozess.ProcessorAffinity;
        foreach (ProcessThread faden in prozess.Threads)
        {
            using (faden)
            {
                try
                {
                    if (!(Angepasst.TryGetValue(faden.Id, out DateTime beginn) && beginn == faden.StartTime) && Rechnet(faden, vergangen))
                    {
                        faden.PriorityLevel = ThreadPriorityLevel.BelowNormal;
                        if (maske != 0)
                        {
                            faden.ProcessorAffinity = checked((IntPtr)maske);
                        }

                        Angepasst[faden.Id] = faden.StartTime;
                    }
                }
                catch (Exception fehler) when (fehler is Win32Exception or InvalidOperationException)
                {
                    // Faden inzwischen beendet.
                }
            }
        }
    }

    /// <summary>Ein Faden der Suche (niedrige Priorität) oder einer, der seit dem ersten Lauf entstand und viel rechnet.</summary>
    [SupportedOSPlatform("windows")]
    private static bool Rechnet(ProcessThread faden, double vergangen)
    {
        if (faden.PriorityLevel == ThreadPriorityLevel.BelowNormal)
        {
            return true;
        }

        TimeSpan zeit = faden.TotalProcessorTime;
        TimeSpan vorher = Zeiten.GetValueOrDefault(faden.Id);
        Zeiten[faden.Id] = zeit;
        return faden.StartTime >= ersterLauf && (zeit - vorher).TotalMilliseconds >= AnteilRechenfaden * vergangen;
    }

    /// <summary>Senkt die Priorität des Fadens, der den Löser aufruft, und stellt sie beim Freigeben wieder her.</summary>
    internal sealed class Fadenvorrang : IDisposable
    {
        private readonly ThreadPriority vorher = Thread.CurrentThread.Priority;

        /// <summary>Initialisiert den Vorrang.</summary>
        public Fadenvorrang() => Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;

        public void Dispose() => Thread.CurrentThread.Priority = vorher;
    }

    private sealed class Ende(Fadenvorrang vorrang) : IDisposable
    {
        private bool fertig;

        public void Dispose()
        {
            if (!fertig)
            {
                fertig = true;
                vorrang.Dispose();
                Beenden();
            }
        }

        private static void Beenden()
        {
            lock (Sperre)
            {
                if (--laufend == 0)
                {
                    waechter?.Dispose();
                    waechter = null;

                    // Windows vergibt die Nummern beendeter Fäden neu.
                    Angepasst.Clear();
                }
            }
        }
    }
}

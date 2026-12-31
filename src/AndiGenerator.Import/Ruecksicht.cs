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
/// von Anfang an für die Oberfläche frei (<see cref="Kernreserve"/>). Andere Systeme verteilen die Rechenzeit von selbst gleichmäßig.
/// </summary>
internal static class Ruecksicht
{
    /// <summary>Ab diesem Anteil eines Kerns gilt ein neuer Faden als Rechenfaden.</summary>
    private const double AnteilRechenfaden = 0.15;

    private static readonly TimeSpan Takt = TimeSpan.FromMilliseconds(200);

    /// <summary>So lange nach dem letzten Lauf wacht der Wächter weiter: Im Feinschliff folgt ein kurzer Lauf auf den anderen.</summary>
    private static readonly TimeSpan Nachlauf = TimeSpan.FromSeconds(5);
    private static readonly Lock Sperre = new();

    /// <summary>Je Faden sein Beginn und die zuletzt gemessene Rechenzeit.</summary>
    private static readonly Dictionary<int, (DateTime Beginn, TimeSpan Zeit)> Zeiten = [];

    /// <summary>Die angepassten Fäden mit ihrem Beginn: Windows vergibt die Nummern beendeter Fäden neu.</summary>
    private static readonly Dictionary<int, DateTime> Angepasst = [];

    /// <summary>Fäden, die ihre Priorität behalten.</summary>
    private static readonly HashSet<int> Bevorzugt = [];

    private static readonly DateTime Uhrbeginn = DateTime.Now;
    private static readonly Stopwatch Uhr = Stopwatch.StartNew();
    private static DateTime? ersterLauf;
    private static TimeSpan letzteMessung;
    private static Timer? waechter;
    private static int laufend;
    private static TimeSpan ruheSeit;
    private static bool eingerichtet;

    /// <summary>CP-SAT beginnt; beim Freigeben endet er.</summary>
    /// <param name="bevorzugt">
    /// Ob der Lauf auf dem aufrufenden Faden allein rechnet und seine Priorität behält: Einer allein stört die Oberfläche nicht, und zwischen
    /// den vielen anderen bekäme er nur einen Bruchteil eines Kerns.
    /// </param>
    /// <returns>Zum Freigeben (auf demselben Faden).</returns>
    public static IDisposable Nehmen(bool bevorzugt = false)
    {
        int eigener = bevorzugt && OperatingSystem.IsWindows() ? (int)Kernreserve.DieserFaden() : 0;
        lock (Sperre)
        {
            laufend++;
            if (eigener != 0)
            {
                Bevorzugt.Add(eigener);
            }

            if (waechter is null && OperatingSystem.IsWindows())
            {
                if (!eingerichtet)
                {
                    eingerichtet = true;
                    Kernreserve.Einrichten(Rechenkerne(Environment.ProcessorCount));
                }

                // Etwas früher, damit die Fäden dieses Laufs sicher dazugehören.
                ersterLauf ??= DateTime.Now.AddMilliseconds(-50);
                Zeiten.Clear();
                letzteMessung = Uhr.Elapsed;
                waechter = new Timer(_ => Takten(), null, Takt / 4, Takt);
            }
        }

        return new Ende(bevorzugt ? null : new Fadenvorrang(), eigener);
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
            else if (Uhr.Elapsed - ruheSeit >= Nachlauf)
            {
                waechter?.Dispose();
                waechter = null;
                Angepasst.Clear();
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
                    if (!Bevorzugt.Contains(faden.Id) && !(Angepasst.TryGetValue(faden.Id, out DateTime beginn) && beginn == faden.StartTime))
                    {
                        Anpassen(faden, vergangen, maske);
                    }
                }
                catch (Exception fehler) when (fehler is Win32Exception or InvalidOperationException)
                {
                    // Faden inzwischen beendet.
                }
            }
        }
    }

    /// <summary>
    /// Die Fäden der Suche haben schon eine niedrige Priorität und dürfen auf alle Kerne: Räumt einer von ihnen den Speicher auf, steht so
    /// lange das ganze Programm, also auch die Oberfläche. Die Fäden der Löser bleiben auf den Kernen zum Rechnen.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static void Anpassen(ProcessThread faden, double vergangen, long maske)
    {
        if (faden.PriorityLevel == ThreadPriorityLevel.BelowNormal)
        {
            Kernreserve.AlleKerne(faden.Id);
        }
        else if (Rechnet(faden, vergangen))
        {
            faden.PriorityLevel = ThreadPriorityLevel.BelowNormal;
            if (maske != 0)
            {
                faden.ProcessorAffinity = checked((IntPtr)maske);
            }
        }
        else
        {
            return;
        }

        Angepasst[faden.Id] = faden.StartTime;
    }

    /// <summary>Ein Faden, der seit dem ersten Lauf entstand und viel rechnet – ein neuer gemessen an seiner bisherigen Lebenszeit.</summary>
    [SupportedOSPlatform("windows")]
    private static bool Rechnet(ProcessThread faden, double vergangen)
    {
        TimeSpan zeit = faden.TotalProcessorTime;
        DateTime beginn = faden.StartTime;
        TimeSpan vorher = Zeiten.TryGetValue(faden.Id, out (DateTime Beginn, TimeSpan Zeit) alt) && alt.Beginn == beginn ? alt.Zeit : TimeSpan.Zero;
        Zeiten[faden.Id] = (beginn, zeit);
        double spanne = Math.Min(vergangen, Math.Max(1, (Uhrbeginn + Uhr.Elapsed - beginn).TotalMilliseconds));
        return beginn >= ersterLauf && zeit > vorher && (zeit - vorher).TotalMilliseconds >= AnteilRechenfaden * spanne;
    }

    /// <summary>Senkt die Priorität des Fadens, der den Löser aufruft, und stellt sie beim Freigeben wieder her.</summary>
    internal sealed class Fadenvorrang : IDisposable
    {
        private readonly ThreadPriority vorher = Thread.CurrentThread.Priority;

        /// <summary>Initialisiert den Vorrang.</summary>
        public Fadenvorrang() => Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;

        public void Dispose() => Thread.CurrentThread.Priority = vorher;
    }

    private sealed class Ende(Fadenvorrang? vorrang, int bevorzugt) : IDisposable
    {
        private bool fertig;

        public void Dispose()
        {
            if (!fertig)
            {
                fertig = true;
                vorrang?.Dispose();
                Beenden(bevorzugt);
            }
        }

        private static void Beenden(int bevorzugt)
        {
            lock (Sperre)
            {
                Bevorzugt.Remove(bevorzugt);
                if (--laufend == 0)
                {
                    ruheSeit = Uhr.Elapsed;
                }
            }
        }
    }
}

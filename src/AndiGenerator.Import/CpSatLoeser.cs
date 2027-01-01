// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Globalization;
using Google.OrTools.Sat;

namespace AndiGenerator.Import;

/// <summary>
/// Löst ein ganzzahliges lineares Programm (<see cref="Ganzzahlproblem"/>) mit CP-SAT aus Google OR-Tools (nicht im Original;
/// https://developers.google.com/optimization). Versuch vom 22.12.2026: Pflicht und Wünsche löst CP-SAT am selben Modell deutlich
/// besser als HiGHS (Verbandsoberliga: 3 statt 20 offene Wünsche). Er rechnet mit mehreren Fäden an einem Problem.
/// </summary>
public static class CpSatLoeser
{
    /// <summary>CP-SAT rechnet nur ganzzahlig: Zeilen und Kosten mit gebrochenen Faktoren gelten in Tausendsteln.</summary>
    private const double Tausendstel = 1000;

    private const double Genau = 1e-6;

    private static readonly TimeSpan Abfrage = TimeSpan.FromMilliseconds(200);

    private static readonly Lazy<bool> Geladen = new(Laden);

    /// <summary>Jeder Lauf sucht mit anderen Zufallszahlen, sonst bliebe eine Wiederholung an derselben Stelle stehen.</summary>
    private static int laeufe;

    /// <summary>Holt einen Wert, der angibt, ob CP-SAT auf diesem Rechner geladen werden kann.</summary>
    public static bool Verfuegbar => Geladen.Value;

    /// <summary>Löst das Problem bis zur Zeitgrenze und meldet die beweisbare untere Schranke.</summary>
    /// <param name="problem">Das Problem.</param>
    /// <param name="faeden">So viele Fäden rechnen gemeinsam.</param>
    /// <param name="zeitgrenze">Zeitgrenze.</param>
    /// <param name="start">Eine bekannte Lösung als Startpunkt, oder <c>null</c>.</param>
    /// <param name="aufhoeren">Wird alle 0,2 s gefragt; <c>true</c> beendet die Suche mit der bis dahin besten Lösung, oder <c>null</c>.</param>
    /// <param name="fortschritt">Zeitgrenze nach Fortschritt (<paramref name="zeitgrenze"/> ist dann die Obergrenze), oder <c>null</c>.</param>
    /// <param name="loesung">Bekommt jede bessere Lösung schon während der Suche (Werte der Spalten), oder <c>null</c>.</param>
    /// <param name="beweisen">
    /// Auf einem Faden die untere Schranke Kern für Kern anheben, ohne lineare Relaxation: So ist der beste Wert bei Koppeln und Serien nach
    /// ein bis zwei Minuten bewiesen, mit acht verschiedenen Verfahren nebeneinander nach drei bis vier (31.12.2026).
    /// </param>
    /// <param name="nachrangig">Ob der Faden, der die Schranke anhebt, hinter den anderen zurücksteht.</param>
    /// <param name="grenze">Bekommt jede höhere untere Schranke schon während der Suche, oder <c>null</c>.</param>
    /// <param name="mindestens">Was schon bewiesen ist: Kleiner wird das Ziel nicht, eine Lösung mit diesem Wert beendet die Suche. Oder <c>null</c>.</param>
    /// <returns>Wie <see cref="HighsLoeser.LoesenMitSchranke"/>.</returns>
    public static (double[]? Werte, double Wert, double Schranke, bool Optimal, bool Unloesbar) Loesen(Ganzzahlproblem problem, int faeden, TimeSpan zeitgrenze, double[]? start = null, Func<bool>? aufhoeren = null, Fortschrittsgrenze? fortschritt = null, Action<double[]>? loesung = null, bool beweisen = false, bool nachrangig = false, Action<double>? grenze = null, double? mindestens = null)
    {
        ArgumentNullException.ThrowIfNull(problem);
        using IDisposable ruecksicht = Ruecksicht.Nehmen(bevorzugt: beweisen && !nachrangig);
        CpModel modell = Modell(problem, start);
        if (mindestens is { } bekannt && modell.Model.Objective is { Vars.Count: > 0 } ziel)
        {
            ziel.Domain.Add(Grenze(bekannt * Kostenfaktor(problem), auf: true));
            ziel.Domain.Add(long.MaxValue);
        }

        using var loeser = new CpSolver();
        string verfahren = beweisen ? "num_workers:1 optimize_with_core:true linearization_level:0" : string.Create(CultureInfo.InvariantCulture, $"num_workers:{Math.Max(1, faeden)}");
        loeser.StringParameters = string.Create(CultureInfo.InvariantCulture, $"max_time_in_seconds:{zeitgrenze.TotalSeconds} random_seed:{Interlocked.Increment(ref laeufe)} {verfahren}");

        // Fortschritt ist eine bessere Lösung oder eine höhere Schranke.
        var uhr = Stopwatch.StartNew();
        long zuletzt = 0;
        void Weiter() => Interlocked.Exchange(ref zuletzt, uhr.ElapsedMilliseconds);
        using var rueckruf = new Loesungsrueckruf(problem.Kosten.Length, Weiter, loesung);
        double faktor = Kostenfaktor(problem);
        loeser.SetBestBoundCallback(schranke =>
        {
            Weiter();
            grenze?.Invoke(schranke / faktor);
        });
        CpSolverStatus status;
        using (new Timer(_ => Pruefen(), null, Abfrage, Abfrage))
        {
            status = loeser.Solve(modell, rueckruf);
        }

        void Pruefen()
        {
            bool steht = fortschritt is not null
                && uhr.Elapsed.TotalSeconds >= fortschritt.Mindestens
                && (uhr.ElapsedMilliseconds - Interlocked.Read(ref zuletzt)) / Tausendstel >= fortschritt.Stillstand;
            if (steht || aufhoeren?.Invoke() == true)
            {
                loeser.StopSearch();
            }
        }

        if (status is not (CpSolverStatus.Optimal or CpSolverStatus.Feasible))
        {
            return (null, double.PositiveInfinity, double.NegativeInfinity, false, status == CpSolverStatus.Infeasible);
        }

        return ([.. loeser.Response!.Solution.Select(x => (double)x)], loeser.ObjectiveValue / faktor, loeser.BestObjectiveBound / faktor, status == CpSolverStatus.Optimal, false);
    }

    private static CpModel Modell(Ganzzahlproblem problem, double[]? start)
    {
        var modell = new CpModel();
        IntVar[] spalten = [.. problem.SpalteOben.Select(o => modell.NewIntVar(0, (long)Math.Round(o), string.Empty))];
        for (int z = 0; z < problem.ZeileUnten.Length; z++)
        {
            int von = problem.ZeilenAnfang[z];
            int bis = problem.ZeilenAnfang[z + 1];
            double faktor = Ganz(problem.Werte.AsSpan(von, bis - von)) ? 1 : Tausendstel;
            long unten = Grenze(problem.ZeileUnten[z] * faktor, auf: true);
            long oben = Grenze(problem.ZeileOben[z] * faktor, auf: false);
            if (unten == long.MinValue && oben == long.MaxValue)
            {
                continue;
            }

            modell.AddLinearConstraint(LinearExpr.WeightedSum(Auswahl(spalten, problem.Spalten.AsSpan(von, bis - von)), Ganzzahlen(problem.Werte.AsSpan(von, bis - von), faktor)), unten, oben);
        }

        modell.Minimize(LinearExpr.WeightedSum(spalten, Ganzzahlen(problem.Kosten, Kostenfaktor(problem))));
        for (int s = 0; start is not null && s < Math.Min(start.Length, spalten.Length); s++)
        {
            modell.AddHint(spalten[s], (long)Math.Round(start[s]));
        }

        return modell;
    }

    private static IntVar[] Auswahl(IntVar[] spalten, ReadOnlySpan<int> nummern)
    {
        var auswahl = new IntVar[nummern.Length];
        for (int i = 0; i < auswahl.Length; i++)
        {
            auswahl[i] = spalten[nummern[i]];
        }

        return auswahl;
    }

    private static double Kostenfaktor(Ganzzahlproblem problem) => Ganz(problem.Kosten) ? 1 : Tausendstel;

    private static bool Ganz(ReadOnlySpan<double> werte)
    {
        foreach (double w in werte)
        {
            if (Math.Abs(w - Math.Round(w)) > Genau)
            {
                return false;
            }
        }

        return true;
    }

    private static long[] Ganzzahlen(ReadOnlySpan<double> werte, double faktor)
    {
        long[] ganz = new long[werte.Length];
        for (int i = 0; i < ganz.Length; i++)
        {
            ganz[i] = (long)Math.Round(werte[i] * faktor);
        }

        return ganz;
    }

    private static long Grenze(double wert, bool auf) => wert switch
    {
        double.NegativeInfinity => long.MinValue,
        double.PositiveInfinity => long.MaxValue,
        _ => (long)(auf ? Math.Ceiling(wert - Genau) : Math.Floor(wert + Genau)),
    };

    /// <summary>Lädt die native Bibliothek mit einem winzigen Problem.</summary>
    private static bool Laden()
    {
        try
        {
            using var loeser = new CpSolver();
            var modell = new CpModel();
            modell.AddLinearConstraint(modell.NewIntVar(0, 1, string.Empty), 1, 1);
            loeser.StringParameters = "num_workers:1";
            return loeser.Solve(modell) == CpSolverStatus.Optimal;
        }
        catch (Exception fehler) when (fehler is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or TypeInitializationException)
        {
            return false;
        }
    }

    /// <summary>Meldet jede bessere Lösung.</summary>
    private sealed class Loesungsrueckruf(int spalten, Action weiter, Action<double[]>? loesung) : CpSolverSolutionCallback
    {
        public override void OnSolutionCallback()
        {
            weiter();
            if (loesung is null)
            {
                return;
            }

            double[] werte = new double[spalten];
            for (int s = 0; s < spalten; s++)
            {
                werte[s] = SolutionIntegerValue(s);
            }

            loesung(werte);
        }
    }
}

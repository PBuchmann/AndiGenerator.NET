// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only
#:package Google.OrTools@9.15.6755
#:property PublishAot=false

// Probe für das selbst gebaute OR-Tools-Paket (.github/workflows/cpsat-paket.yml): benutzt CP-SAT so wie CpSatLoeser – mehrere
// Fäden, der Beweiser auf einem Faden, Startpunkt, Meldungen über Lösungen und Schranken, Abbruch von außen.
// Das Programm endet mit einem Fehler, sobald etwas nicht stimmt. Nicht Teil der Solution.
using System.Diagnostics;
using Google.OrTools.Sat;

const int Spalten = 50;
const int Zeilen = 120;

// Auf 16 Fäden laufen alle Verfahren, die CP-SAT von sich aus wählt – auch die, denen ohne SCIP etwas fehlen könnte.
Ergebnis viele = Rechnen("num_workers:16", Spalten, Zeilen);
Ergebnis beweiser = Rechnen("num_workers:1 optimize_with_core:true linearization_level:0", Spalten, Zeilen);
Pruefen(viele.Status == CpSolverStatus.Optimal, "16 Fäden: bewiesen");
Pruefen(beweiser.Status == CpSolverStatus.Optimal, "Beweiser: bewiesen");
Pruefen(viele.Wert == beweiser.Wert, "beide finden denselben besten Wert");
Pruefen(viele.Loesungen > 0 && beweiser.Loesungen > 0, "Lösungen werden gemeldet");
Pruefen(viele.Schranken > 0 && beweiser.Schranken > 0, "Schranken werden gemeldet");

Ergebnis abgebrochen = Rechnen("num_workers:16",Spalten * 20, Zeilen * 20, TimeSpan.FromSeconds(3));
Pruefen(abgebrochen.Status == CpSolverStatus.Feasible && abgebrochen.Dauer < TimeSpan.FromSeconds(20), "Abbruch von außen mit der bis dahin besten Lösung");
Console.WriteLine("Probe bestanden.");

// Überdeckung mit zufälligen, aber immer gleichen Zahlen: Jede Zeile braucht mindestens eine ihrer fünf Spalten.
static Ergebnis Rechnen(string verfahren, int spalten, int zeilen, TimeSpan? abbruch = null)
{
    var zufall = new Random(7);
    var modell = new CpModel();
    IntVar[] x = [.. Enumerable.Range(0, spalten).Select(_ => modell.NewIntVar(0, 1, string.Empty))];
    for (int z = 0; z < zeilen; z++)
    {
        IntVar[] auswahl = [.. Enumerable.Range(0, 5).Select(_ => zufall.Next(spalten)).Distinct().Select(s => x[s])];
        modell.AddLinearConstraint(LinearExpr.Sum(auswahl), 1, long.MaxValue);
    }

    long[] kosten = [.. x.Select(_ => (long)zufall.Next(10, 30))];
    modell.Minimize(LinearExpr.WeightedSum(x, kosten));
    foreach (IntVar spalte in x)
    {
        modell.AddHint(spalte, 1);
    }

    using var loeser = new CpSolver { StringParameters = $"max_time_in_seconds:60 random_seed:1 {verfahren}" };
    using var rueckruf = new Zaehler(spalten);
    int schranken = 0;
    loeser.SetBestBoundCallback(_ => Interlocked.Increment(ref schranken));
    var uhr = Stopwatch.StartNew();
    using Timer? ende = abbruch is { } nach ? new Timer(_ => loeser.StopSearch(), null, nach, TimeSpan.FromSeconds(1)) : null;
    CpSolverStatus status = loeser.Solve(modell, rueckruf);
    Console.WriteLine($"{verfahren}: {status}, Wert {loeser.ObjectiveValue}, Schranke {loeser.BestObjectiveBound}, {rueckruf.Anzahl} Lösungen, {schranken} Schranken, {uhr.Elapsed.TotalSeconds:0.0} s");
    return new Ergebnis(status, loeser.ObjectiveValue, rueckruf.Anzahl, schranken, uhr.Elapsed);
}

static void Pruefen(bool stimmt, string was)
{
    Console.WriteLine($"  {(stimmt ? "ok" : "FEHLER")}: {was}");
    if (!stimmt)
    {
        Environment.Exit(1);
    }
}

internal sealed record Ergebnis(CpSolverStatus Status, double Wert, int Loesungen, int Schranken, TimeSpan Dauer);

internal sealed class Zaehler(int spalten) : CpSolverSolutionCallback
{
    public int Anzahl { get; private set; }

    public override void OnSolutionCallback()
    {
        Anzahl++;
        _ = SolutionIntegerValue(spalten - 1);
    }
}

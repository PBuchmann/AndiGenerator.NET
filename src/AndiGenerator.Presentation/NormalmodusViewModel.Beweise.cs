// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Presentation;

/// <summary>
/// Was frühere Läufe bewiesen haben, gilt weiter, solange sich an der Staffel nichts ändert (Peter, 01.01.2027): Kurve, Liste und Löser
/// kennen es von Anfang an. Nur ein Lauf beweist Neues.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private Grenzgedaechtnis gedaechtnis = new();
    private Grenzwissen? wissen;
    private int wissensstand;

    /// <summary>Holt, was über die Staffel schon bewiesen ist; ob es noch gilt, klärt sich nebenher, das Modell aufzubauen dauert etwas.</summary>
    private void WissenLaden(Plansitzung s)
    {
        (gedaechtnis, Grenzwissen? gespeichert) = Grenzablage.Laden(s.Staffelordner);
        wissen = null;
        int stand = ++wissensstand;
        Staffel staffel = s.Staffel;
        Stufeneinteilung einteilung = basisEinteilung;
        _ = Task.Run(
            () =>
            {
                string? abdruck = Ligaschranke.Abdruck(staffel, s.Optionen, einteilung);
                hauptfenster.Oberflaeche.AufOberflaeche(() =>
                {
                    if (stand != wissensstand || abdruck is null)
                    {
                        return;
                    }

                    wissen = gespeichert?.Abdruck == abdruck ? gespeichert : new Grenzwissen(abdruck, null, null, []);
                    ListeNeu();
                });
            },
            CancellationToken.None);
    }

    /// <summary>Der Stand der Suche mit dem, was schon vorher bewiesen war.</summary>
    private Schwerpunktstand MitWissen(Schwerpunktstand stand) => wissen is null ? stand : stand with { Lauf = MitWissen(stand.Lauf) };

    private Schwerpunktlauf MitWissen(Schwerpunktlauf lauf)
    {
        Schwerpunktlauf mit = wissen?.Ergaenzen(lauf) ?? lauf;
        return mit.Merkmale is { } m && mit.Grenzen.FirstOrDefault(g => g.Art == Grenzart.Vorn) is { } vorn && vorn.Summe(m.Anzahl) <= vorn.Wert && (mit.SchrankeB is null || mit.WuenscheVorn <= mit.SchrankeB)
            ? mit with { Bewiesen = [.. mit.Bewiesen.Union(vorn.Gewichte.Keys)] }
            : mit;
    }

    /// <summary>Hebt auf, was ein beendeter Lauf bewiesen hat.</summary>
    private void WissenAufheben(Plansitzung s, Schwerpunktlauf lauf)
    {
        wissen = wissen?.Mit(lauf);
        try
        {
            Grenzablage.Speichern(s.Staffelordner, gedaechtnis, wissen);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            // Dann rechnet der nächste Lauf es noch einmal aus.
        }
    }
}

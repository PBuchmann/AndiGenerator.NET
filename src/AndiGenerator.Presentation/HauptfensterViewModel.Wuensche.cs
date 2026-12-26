// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Presentation;

/// <summary>Die Hinweisseite „Wünsche der Vereine“ der Einrichtung (<see cref="Wunschpruefung"/>).</summary>
public sealed partial class HauptfensterViewModel
{
    private const string Wunschtext =
        "Einige Wünsche lassen sich nicht oder nur schwer erfüllen. Sie müssen nichts ändern: Das Programm plant mit allen Wünschen und erfüllt so viele wie möglich. "
        + "Hier sehen Sie vorab, warum im fertigen Plan etwas offen bleiben wird – und bei wem sich eine Rückfrage lohnt.";

    /// <summary>
    /// Die erste Seite der Einrichtung, wenn bei den gemeldeten Wünschen etwas auffällt (Peter, 26.12.2026): was gar nicht und was nur
    /// schwer geht, mit den Mannschaften. Nur zum Lesen – geändert wird nichts; nach der Wahl eines anderen Verbands wird neu geprüft,
    /// denn nicht jeder berücksichtigt alle Wünsche.
    /// </summary>
    private static Einrichtungsschritt? WunschschrittErstellen(Plansitzung neu, Einrichtungsschritt profilschritt)
    {
        IReadOnlyList<Wunschbefund> befunde = Wunschpruefung.Pruefen(neu.Staffel, neu.Optionen);
        if (befunde.Count == 0)
        {
            return null;
        }

        var schritt = new Einrichtungsschritt(
            1,
            "Wünsche der Vereine",
            Wunschtext,
            [],
            [])
        {
            IstHinweis = true,
            Wunschbefunde = befunde,
        };
        profilschritt.VerbandGeaendert += (_, _) => schritt.Wunschbefunde = Wunschpruefung.Pruefen(neu.Staffel, neu.Optionen);
        return schritt;
    }
}

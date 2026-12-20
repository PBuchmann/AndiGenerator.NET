// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;

namespace AndiGenerator.Presentation;

/// <summary>
/// Kleines Fenster beim ersten Start (Peter, 20.12.2026): Wahl des Verbands. Die Wahl wird für die folgenden Starts gespeichert
/// und lässt sich in den Einstellungen wieder ändern.
/// </summary>
public sealed class VerbandswahlViewModel
{
    /// <summary>Der Hinweis unter der Auswahl.</summary>
    public const string Hinweis = "Die Regeln des Verbands bestimmen, welche Wünsche zählen. Die Wahl wird für die folgenden Starts gespeichert; ändern lässt sie sich jederzeit in den Einstellungen (Bereich „Verband“).";

    /// <summary>Holt die Verbände zur Auswahl.</summary>
    public static IReadOnlyList<Verband> Verbaende => Verband.Alle;

    /// <summary>Holt oder setzt den gewählten Verband.</summary>
    public Verband GewaehlterVerband { get; set; } = Verband.Standard;
}

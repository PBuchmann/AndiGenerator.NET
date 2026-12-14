// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Presentation;

/// <summary>Eine Variante zur Wahl (normaler Modus): der beste Plan eines Laufs der Suche.</summary>
public sealed class Normalvariante
{
    /// <summary>Initialisiert die Variante.</summary>
    /// <param name="titel">Ihr Name, z. B. „Weniger Wechselverletzungen“.</param>
    /// <param name="untertitel">Was sie ausmacht.</param>
    /// <param name="plan">Der Plan.</param>
    /// <param name="bewertung">Seine Bewertung.</param>
    internal Normalvariante(string titel, string untertitel, IReadOnlyList<Spiel> plan, Planbewertung bewertung)
    {
        Titel = titel;
        Untertitel = untertitel;
        Plan = plan;
        Bewertung = bewertung;
    }

    /// <summary>Holt den Namen.</summary>
    public string Titel { get; }

    /// <summary>Holt, was sie ausmacht.</summary>
    public string Untertitel { get; }

    /// <summary>Holt einen Wert, der angibt, ob sie empfohlen ist (nach Pflicht, Wünschen und Feinschliff die beste).</summary>
    public bool Empfohlen { get; internal set; }

    /// <summary>Holt die Marke über dem Namen.</summary>
    public string Marke => Empfohlen ? "EMPFOHLEN" : "VARIANTE";

    /// <summary>Holt den Plan.</summary>
    public IReadOnlyList<Spiel> Plan { get; }

    /// <summary>Holt seine Bewertung.</summary>
    internal Planbewertung Bewertung { get; }

    /// <summary>Holt die Einteilung, mit der sie gerechnet wurde.</summary>
    internal Engine.Inseln.Stufeneinteilung? Einteilung { get; init; }
}

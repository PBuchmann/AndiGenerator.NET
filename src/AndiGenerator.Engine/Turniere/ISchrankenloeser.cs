// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Turniere;

/// <summary>
/// Löst ein <see cref="Ganzzahlmodell"/> und meldet neben der besten Lösung die beweisbare untere Schranke des Lösers (nicht
/// im Original; für <see cref="Schranke.Ligaschranke"/>).
/// </summary>
public interface ISchrankenloeser
{
    /// <summary>
    /// Holt, mit wie vielen Fäden der Löser an einem Modell rechnet. Bei mehr als einem bekommt er die Stufen A und B gleich als
    /// Ganzes, ohne Kriterien einzeln, Varianten und Stufe C (<see cref="Schranke.Ligaschranke"/>).
    /// </summary>
    int Faeden => 1;

    /// <summary>Holt den Löser für Schritte, neben denen schon andere Suchen rechnen (mit weniger Fäden).</summary>
    ISchrankenloeser Nebenher => this;

    /// <summary>
    /// Holt den Löser, der auf einem einzigen Faden die untere Schranke anhebt, bis der beste Wert bewiesen ist, oder <c>null</c>, wenn er
    /// das nicht kann. Er findet lange keinen guten Plan und dann gleich den besten.
    /// </summary>
    ISchrankenloeser? Beweiser => null;

    /// <summary>Holt den Löser, der wie der <see cref="Beweiser"/> Grenzen anhebt, aber hinter der Suche zurücksteht, oder <c>null</c>.</summary>
    ISchrankenloeser? Grenzrechner => Beweiser;

    /// <summary>Löst das Modell bis zur Zeitgrenze.</summary>
    /// <param name="modell">Das Modell.</param>
    /// <param name="zeitgrenze">Zeitgrenze.</param>
    /// <param name="start">Eine bekannte Lösung als Startpunkt, oder <c>null</c>.</param>
    /// <param name="aufhoeren">
    /// Wird während der Suche gefragt; <c>true</c> beendet sie mit der bis dahin besten Lösung (Abbruch, Pause), oder <c>null</c>.
    /// </param>
    /// <param name="regel">
    /// Zeitgrenze nach Fortschritt statt der festen <paramref name="zeitgrenze"/>, oder <c>null</c>.
    /// </param>
    /// <param name="zwischenloesung">Bekommt jede bessere Lösung schon während der Suche (Werte der Spalten), oder <c>null</c>.</param>
    /// <param name="grenze">Bekommt jede höhere untere Schranke schon während der Suche, wenn der Löser das kann, oder <c>null</c>.</param>
    /// <param name="mindestens">Was schon bewiesen ist: Kleiner wird das Ziel nicht; eine Lösung mit diesem Wert ist die beste. Oder <c>null</c>.</param>
    /// <returns>Das Ergebnis.</returns>
    Schrankenloesung Loesen(Ganzzahlmodell modell, TimeSpan zeitgrenze, double[]? start = null, Func<bool>? aufhoeren = null, Laufzeitregel? regel = null, Action<double[]>? zwischenloesung = null, Action<double>? grenze = null, double? mindestens = null);
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Referenz;

/// <summary>
/// Anzahlen für Kriterien, die im Original nur Kosten haben (nicht im Original): Lücken der Spielverteilung je Mannschaft,
/// zu lange und überlappende Spieltage; dazu der Zuschlag, mit dem der Wechsel H/A steigend zählt.
/// </summary>
/// <param name="Spielverteilung">Je Mannschaft (in der Reihenfolge der Bewertung) die zu langen Pausen.</param>
/// <param name="SpieltageLaenge">Spieltage, die länger als eine Woche dauern (auf 10 Mannschaften bezogen).</param>
/// <param name="SpieltageUeberlappung">Spieltage, die beginnen, bevor ein früherer zu Ende ist.</param>
/// <param name="LetzterLaenge">1, wenn der letzte Spieltag zu lang ist; mit <paramref name="Meinl"/> je Runde die Mannschaften ohne Spiel in ihrer letzten Woche.</param>
/// <param name="LetzterUeberlappung">1, wenn der letzte Spieltag überlappt.</param>
/// <param name="Spieltagmeldungen">Meldungen zu den Spieltagen (leer, wenn nicht angefordert).</param>
/// <param name="Verteilungsmeldungen">Je Mannschaft die Meldungen zu ihren Pausen (leer, wenn nicht angefordert).</param>
/// <param name="LetzterMeldungen">Die Meldungen zum letzten Spieltag (leer, wenn nicht angefordert).</param>
/// <param name="Pausen">Je Mannschaft Beginn und Ende ihrer zu langen Pausen (Delphi-Datum); <c>null</c> = nicht ermittelt.</param>
/// <param name="ZuLangeSpieltage">Die zu langen Spieltage (0 = erster); <c>null</c> = nicht ermittelt.</param>
/// <param name="UeberlappendeSpieltage">Die überlappenden Spieltage (0 = erster); <c>null</c> = nicht ermittelt.</param>
/// <param name="Wechselzuschlag">
/// Je Mannschaft der Zuschlag zum Wechsel H/A, der damit steigend zählt (Peter, 29.10.2026: mehrfach hintereinander zu Hause
/// fällt mehr auf): Das Original zählt jede Folge gleicher Art einmal (drei Heimspiele in Folge 2), steigend zählt das zweite
/// 1, das dritte 2 … (drei in Folge 1 + 2 = 3, vier 6); der Zuschlag ist der Unterschied. Nur Anzahl (Automodus, einfacher
/// Modus, Qualitätsansicht), die Kostentabelle bleibt wie im Original; <c>null</c> = nicht ermittelt.
/// </param>
/// <param name="Koppeln">
/// Je Mannschaft die Heimkoppel getrennt nach „unbedingt“ und „wenn möglich“ (Peter, 12.11.2026; nur Automodus und
/// Qualitätsansicht – die Kostentabelle zählt wie im Original beide zusammen); <c>null</c> = nicht ermittelt.
/// </param>
/// <param name="HinRueckAusserhalb">
/// Je Mannschaft die Gegner, bei denen Hin- und Rückspiel mehr als zwei Spiele vom Ideal (Spiele je Runde) entfernt liegen
/// (Peter, 28.11.2026: so zählen Automodus, Qualitätsansicht und normaler Modus den Abstand H/A – wie das grüne Band im
/// Diagramm; das Original zählt die größte Abweichung vom eigenen Mittel, die Kostentabelle bleibt so); <c>null</c> = nicht ermittelt.
/// </param>
/// <param name="WechselFenster">
/// Je Mannschaft die Verstöße des Heim/Auswärts-Wechsels im Fenster (Peter, 01.12.2026: Heim +1, Auswärts −1; je Woche der
/// Überschuss über 1 im schlechtesten Fenster von höchstens fünf Kalenderwochen, das mit ihr endet; gekoppelte Spiele zählen wie beim
/// Wechsel H/A als ein Termin); <c>null</c> = nicht ermittelt.
/// </param>
/// <param name="WechselSerie">
/// Je Mannschaft der Serienzuschlag (Peter, 16.12.2026, <see cref="Inseln.Kostenkriterium.WechselSerie"/>); nicht in
/// <paramref name="WechselFenster"/> enthalten; <c>null</c> = nicht ermittelt.
/// </param>
/// <param name="VieleSperrtermine">
/// Je Mannschaft, ob ihre Sperrtermine als Wunsch zählen (<see cref="Inseln.Sperrterminregel"/>, Peter, 15.12.2026);
/// <c>null</c> = nicht ermittelt (dann zählen alle als <see cref="Inseln.Kostenkriterium.Sperrtermine"/>).
/// </param>
/// <param name="Meinl">Gezählt wie im Meinl-Generator (<see cref="Inseln.Meinlwertung"/>).</param>
/// <param name="DichteTage">Je Mannschaft der Preis zu enger Spiele (<see cref="Inseln.Meinlwertung.DichterAbstand"/>); <c>null</c> = nicht ermittelt.</param>
public sealed record Zusatzverstoesse(
    IReadOnlyList<int> Spielverteilung,
    int SpieltageLaenge,
    int SpieltageUeberlappung,
    int LetzterLaenge,
    int LetzterUeberlappung,
    IReadOnlyList<string> Spieltagmeldungen,
    IReadOnlyList<IReadOnlyList<string>> Verteilungsmeldungen,
    IReadOnlyList<string> LetzterMeldungen,
    IReadOnlyList<IReadOnlyList<(double Start, double Ende)>>? Pausen = null,
    IReadOnlyList<int>? ZuLangeSpieltage = null,
    IReadOnlyList<int>? UeberlappendeSpieltage = null,
    IReadOnlyList<int>? Wechselzuschlag = null,
    IReadOnlyList<Koppelstand>? Koppeln = null,
    IReadOnlyList<int>? HinRueckAusserhalb = null,
    IReadOnlyList<int>? WechselFenster = null,
    IReadOnlyList<bool>? VieleSperrtermine = null,
    IReadOnlyList<int>? WechselSerie = null,
    Inseln.Meinlwerte Meinl = Inseln.Meinlwerte.Nein,
    IReadOnlyList<int>? DichteTage = null)
{
    /// <summary>Holt einen Wert, der angibt, ob nach den Preisen des Meinl-Generators gewertet wird.</summary>
    public bool WieMeinl => Meinl != Inseln.Meinlwerte.Nein;
}

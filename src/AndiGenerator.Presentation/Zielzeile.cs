// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Ein Ziel, das der Plan noch nicht ganz erreicht (Seite „Ihr Plan“): wie oft, bei wem, und wie es im ersten Plan war.</summary>
/// <param name="Name">Der Name der Regel, überall derselbe.</param>
/// <param name="Erklaerung">Was gezählt wird und warum (Hinweis).</param>
/// <param name="Farbe">Die Farbe, dieselbe wie in der Kurve.</param>
/// <param name="Anfang">Wie oft es im ersten Plan verfehlt wurde.</param>
/// <param name="Wert">Wie oft es jetzt verfehlt wird.</param>
/// <param name="Bewiesen">Ob bewiesen ist, dass es nicht besser geht.</param>
/// <param name="Zellen">Je Mannschaft, wie oft es sie trifft; leer, wenn es nicht je Mannschaft zählt.</param>
/// <param name="Kriterien">Das Kriterium; leer bei Spielen ohne Termin (dazu gibt es kein Fenster).</param>
public sealed record Zielzeile(
    string Name,
    string Erklaerung,
    Zielfarbe Farbe,
    int Anfang,
    int Wert,
    bool Bewiesen,
    IReadOnlyList<Zielzelle> Zellen,
    IReadOnlyList<Kostenkriterium> Kriterien) : IZielauswahl
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt die Zahl als Text.</summary>
    public string Zahl => Wert.ToString("N0", Deutsch);

    /// <summary>Holt den Wert des ersten Plans mit Pfeil, z. B. „48 →“.</summary>
    public string Vorher => Anfang.ToString("N0", Deutsch) + " →";

    /// <summary>Holt einen Wert, der angibt, ob ein Klick zeigt, wen es trifft.</summary>
    public bool IstWaehlbar => Kriterien.Count > 0;
}

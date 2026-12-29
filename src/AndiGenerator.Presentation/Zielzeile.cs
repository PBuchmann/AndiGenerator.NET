// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Ein Ziel, das der Plan noch nicht ganz erreicht (Seite „Ihr Plan“): was gezählt wird, wie oft, und wie es seit dem ersten Plan gesunken ist.</summary>
/// <param name="Name">Der Name der Regel, überall derselbe.</param>
/// <param name="Gezaehlt">Was die Zahl zählt, z. B. „zwei Spiele in einer Woche“.</param>
/// <param name="Erklaerung">Die ausführliche Erklärung (Hinweis).</param>
/// <param name="Wert">Wie oft es verfehlt wird.</param>
/// <param name="Verlauf">Der Verlauf seit dem ersten Plan.</param>
/// <param name="Ende">Die Rechenzeit jetzt (das rechte Ende der Kurve).</param>
/// <param name="Stand">Der Weg bis hierher und was noch zu erwarten ist.</param>
/// <param name="Bewiesen">Ob bewiesen ist, dass es nicht besser geht.</param>
/// <param name="Kriterien">Das Kriterium; leer bei Spielen ohne Termin (dazu gibt es kein Fenster).</param>
public sealed record Zielzeile(
    string Name,
    string Gezaehlt,
    string Erklaerung,
    int Wert,
    IReadOnlyList<Zielpunkt> Verlauf,
    TimeSpan Ende,
    string Stand,
    bool Bewiesen,
    IReadOnlyList<Kostenkriterium> Kriterien) : IZielauswahl
{
    /// <summary>Holt die Zahl als Text.</summary>
    public string Zahl => Wert.ToString("N0", CultureInfo.GetCultureInfo("de-DE"));

    /// <summary>Holt einen Wert, der angibt, ob ein Klick zeigt, wen es trifft.</summary>
    public bool IstWaehlbar => Kriterien.Count > 0;
}

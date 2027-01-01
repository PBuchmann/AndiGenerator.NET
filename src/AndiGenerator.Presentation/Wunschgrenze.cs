// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Ein Wunsch beim Nachoptimieren (Peter, 01.01.2027: „Weniger davon“ und „Halten“): höchstens so viele Verstöße bei einem Ziel. Halten ist
/// dasselbe mit der Zahl, die der Plan schon hat.
/// </summary>
/// <param name="Kriterium">Das Ziel.</param>
/// <param name="Farbe">Seine Farbe.</param>
/// <param name="Hoechstens">So viele sind erlaubt.</param>
/// <param name="Mindestens">So viele hat bewiesen jeder Plan.</param>
public sealed record Wunschgrenze(Kostenkriterium Kriterium, Zielfarbe Farbe, int Hoechstens, int Mindestens)
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt den Wunsch in Worten, z. B. „Lange Serien höchstens 16“.</summary>
    public string Text => $"{Laufvergleichsspalte.Kurzname(Kriterium)} höchstens {Hoechstens.ToString("N0", Deutsch)}";

    /// <summary>Holt einen Wert, der angibt, ob es noch weniger sein dürfen.</summary>
    public bool KannWeniger => Hoechstens > Mindestens;

    private int Schritt => Math.Max(1, (int)Math.Round(Hoechstens / 5.0));

    /// <summary>Ein Fünftel weniger, mindestens einer, aber nie unter dem, was bewiesen ist.</summary>
    /// <returns>Der strengere Wunsch.</returns>
    public Wunschgrenze Weniger() => this with { Hoechstens = Math.Max(Mindestens, Hoechstens - Schritt) };

    /// <summary>Ein Fünftel mehr, mindestens einer.</summary>
    /// <returns>Der lockerere Wunsch.</returns>
    public Wunschgrenze Mehr() => this with { Hoechstens = Hoechstens + Schritt };

    /// <summary>Wie ein Plan heißt, der dazu gefunden ist; kurz, damit es in die Liste passt.</summary>
    /// <param name="erreicht">So viele hat er; sind es mehr als gewünscht, steht diese Zahl da.</param>
    /// <returns>Zum Beispiel „Lange Serien max. 16“.</returns>
    public string Planname(int erreicht) => $"{Laufvergleichsspalte.Kurzname(Kriterium)} max. {Math.Max(erreicht, Hoechstens).ToString("N0", Deutsch)}";
}

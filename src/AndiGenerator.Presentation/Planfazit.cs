// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;

namespace AndiGenerator.Presentation;

/// <summary>
/// Der Kopf eines Plans der Seite „Ihr Plan“ (Peter, 26.12.2026): nur drei Fragen – wie weit ist die Optimierung, wie gut ist der
/// Plan und ginge es theoretisch noch besser, und lohnt es sich zu warten. Alles Übrige steht in der Tabelle und im Hinweis am Namen.
/// </summary>
/// <param name="Stufe">Wie weit die Optimierung ist, 0 (wartet) bis 4 (ausgereizt).</param>
/// <param name="Optimierung">Dasselbe in Worten.</param>
/// <param name="Empfehlung">Ob man warten soll oder ihn nehmen kann; leer ohne Plan.</param>
/// <param name="Rat">Die Farbe dazu.</param>
public sealed record Planfazit(int Stufe, string Optimierung, string Empfehlung, Planrat Rat)
{
    /// <summary>Die höchste Stufe: ausgereizt.</summary>
    public const int Fertig = 4;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt einen Wert, der angibt, ob es eine Empfehlung gibt.</summary>
    public bool HatEmpfehlung => Empfehlung.Length > 0;

    /// <summary>Holt einen Wert, der angibt, ob man ihn nehmen kann, obwohl er noch nicht fertig ist.</summary>
    public bool IstMoeglich => Rat == Planrat.Moeglich;

    /// <summary>Holt einen Wert, der angibt, ob er fertig ist und genommen werden kann.</summary>
    public bool IstZuNehmen => Rat == Planrat.Nehmen;

    /// <summary>Holt die vier Felder der Fortschrittsanzeige, gefüllte zuerst.</summary>
    public IReadOnlyList<bool> Felder => [.. Enumerable.Range(1, Fertig).Select(i => i <= Stufe)];

    /// <summary>Bildet den Kopf.</summary>
    /// <param name="lauf">Der Lauf.</param>
    /// <param name="laeuft">Ob die Suche noch läuft (auch angehalten).</param>
    /// <param name="spielbar">Ob alle Spiele gültige Termine haben, oder <c>null</c> ohne Plan.</param>
    /// <param name="ruhe">So lange ohne Verbesserung rechnet ein Plan, bis er als ausgereizt gilt (doppelt, solange der Löser rechnet).</param>
    /// <returns>Der Kopf.</returns>
    public static Planfazit Bilden(Schwerpunktlauf lauf, bool laeuft, bool? spielbar, TimeSpan ruhe)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        bool rechnet = lauf.Zustand != Schwerpunktzustand.Ausgereizt;
        double still = lauf.SeitVerbesserung / (lauf.LoeserRechnet ? 2 * ruhe : ruhe);
        int stufe = still switch
        {
            _ when !rechnet => Fertig,
            < 0.25 => 1,
            < 0.6 => 2,
            _ => 3,
        };
        string zuletzt = "zuletzt besser vor " + Dauer(lauf.SeitVerbesserung);
        string optimierung = stufe switch
        {
            Fertig => "ausgereizt",
            _ when !laeuft => "vorzeitig beendet",
            _ when spielbar is null => "sucht den ersten Plan",
            1 => "wird noch besser",
            2 => "wird nur noch langsam besser, " + zuletzt,
            _ => "fast ausgereizt, " + zuletzt,
        };
        (string empfehlung, Planrat rat) = (spielbar, stufe) switch
        {
            (null, _) => (string.Empty, Planrat.Warten),
            (false, _) => (laeuft ? "Weiterrechnen lassen" : "Nicht nehmen – nicht spielbar", Planrat.Warten),
            (_, Fertig) => ("Fertig – kann genommen werden", Planrat.Nehmen),
            (_, < 3) when !laeuft => ("Kann genommen werden – mehr Zeit hätte ihn wohl verbessert", Planrat.Moeglich),
            _ when !laeuft => ("Kann genommen werden", Planrat.Moeglich),
            (_, < 3) when lauf.Bewiesen.Count > 0 => ("Kann genommen werden – es geht nur noch um den Feinschliff", Planrat.Moeglich),
            (_, < 3) => ("Weiterrechnen lohnt sich", Planrat.Warten),
            _ => ("Kann genommen werden – viel kommt nicht mehr", Planrat.Moeglich),
        };
        return new Planfazit(stufe, optimierung, empfehlung, rat);
    }

    /// <summary>Der Kopf für den Plan eines früheren Laufs.</summary>
    /// <param name="bezeichnung">Wie der Lauf heißt.</param>
    /// <param name="spielbar">Ob alle Spiele gültige Termine haben, nach den heutigen Daten.</param>
    /// <returns>Der Kopf.</returns>
    public static Planfazit Frueher(string bezeichnung, bool spielbar) => spielbar
        ? new Planfazit(Fertig, bezeichnung, "Kann genommen werden", Planrat.Nehmen)
        : new Planfazit(Fertig, bezeichnung, "Nicht nehmen – nach den jetzigen Daten nicht spielbar", Planrat.Warten);

    /// <summary>Eine Dauer in Worten.</summary>
    /// <param name="zeit">Die Dauer.</param>
    /// <returns>z. B. „45 s“ oder „1:21 min“.</returns>
    internal static string Dauer(TimeSpan zeit) => zeit.TotalSeconds < 60
        ? string.Create(Deutsch, $"{zeit.TotalSeconds:0} s")
        : string.Create(Deutsch, $"{(int)zeit.TotalMinutes}:{zeit.Seconds:00} min");
}

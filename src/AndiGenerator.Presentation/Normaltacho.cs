// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Ein Tacho des normalen Modus (Peter, 17.11.2026): wie viel Prozent der Regeln eines Gewichts der Plan erfüllt, dazu die
/// bewiesene Bestmarke.
/// </summary>
/// <param name="Name">Der Name, z. B. „Muss-Kriterien“.</param>
/// <param name="Stufe">Das Gewicht (Farbe).</param>
/// <param name="Prozent">Erfüllt in Prozent (0 bis 100).</param>
/// <param name="Bestmarke">Bestenfalls erreichbar in Prozent (von HiGHS bewiesen), oder <c>null</c>.</param>
/// <param name="Unterzeile">Z. B. „1 offen · bestmöglich“.</param>
public sealed record Normaltacho(string Name, Stufe Stufe, double Prozent, double? Bestmarke, string Unterzeile)
{
    /// <summary>Holt den Wert als Text, z. B. „98 %“.</summary>
    public string ProzentText => string.Create(System.Globalization.CultureInfo.GetCultureInfo("de-DE"), $"{Math.Floor(Prozent):0} %");

    /// <summary>Holt die Bestmarke für die Zeichnung (negativ: keine).</summary>
    public double Marke => Bestmarke ?? -1;

    /// <summary>Holt, wie weit das Programm mit diesem Gewicht ist.</summary>
    public Tachozustand Zustand { get; init; } = Tachozustand.InArbeit;

    /// <summary>Holt, was über dieses Gewicht bewiesen ist.</summary>
    public Beweisstand Beweis { get; init; } = Beweisstand.NichtBeweisbar;

    /// <summary>Holt den Beweis in Worten, z. B. „BEWIESEN: 10 sind unvermeidbar“.</summary>
    public string BeweisText { get; init; } = string.Empty;

    /// <summary>Holt den Zustand für das Band über dem Tacho („FERTIG“, „IN ARBEIT“, „KOMMT NOCH“).</summary>
    public string ZustandText => Zustand switch
    {
        Tachozustand.Fertig => "FERTIG",
        Tachozustand.InArbeit => "IN ARBEIT",
        _ => "KOMMT NOCH",
    };

    /// <summary>Holt einen Wert, der angibt, ob das Gewicht fertig ist.</summary>
    public bool IstFertig => Zustand == Tachozustand.Fertig;

    /// <summary>Holt einen Wert, der angibt, ob das Programm gerade an diesem Gewicht arbeitet.</summary>
    public bool IstInArbeit => Zustand == Tachozustand.InArbeit;

    /// <summary>Holt einen Wert, der angibt, ob das Gewicht noch drankommt.</summary>
    public bool KommtNoch => Zustand == Tachozustand.KommtNoch;

    /// <summary>Holt einen Wert, der angibt, ob bewiesen ist, dass es nicht besser geht (Siegel, grüne Bestmarke).</summary>
    public bool IstBewiesen => Beweis == Beweisstand.Bewiesen;

    /// <summary>Holt einen Wert, der angibt, ob HiGHS gerade prüft.</summary>
    public bool WirdGeprueft => Beweis == Beweisstand.WirdGeprueft;
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Presentation;

/// <summary>Die Liste „Pläne im Vergleich“ (Peter, 01.01.2027): der jetzige Lauf und die besten Pläne früherer, je Ziel eine Spalte.</summary>
/// <param name="Spalten">Die Ziele, bei denen sich die Pläne unterscheiden, das wichtigste zuerst; bei nur einem Plan alle, die er verfehlt.</param>
/// <param name="Zeilen">Die Pläne.</param>
/// <param name="Gleich">Was alle Pläne gleich oft verfehlen, z. B. „Pflichtspieltage 2“; leer, wenn es nichts gibt.</param>
public sealed record Laufvergleich(IReadOnlyList<Laufvergleichsspalte> Spalten, IReadOnlyList<Laufvergleichszeile> Zeilen, string Gleich)
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt einen Wert, der angibt, ob alle Pläne etwas gleich oft verfehlen.</summary>
    public bool HatGleiche => Gleich.Length > 0;

    /// <summary>Bildet die Liste.</summary>
    /// <param name="plaene">Je Plan Name, Zusatz, Kennzahlen und, bei einem früheren, der gespeicherte Lauf.</param>
    /// <param name="gezeigt">Die Nummer des gezeigten Plans; an ihm werden die anderen gemessen.</param>
    /// <param name="ziele">Die Ziele mit ihrer Farbe, das wichtigste zuerst.</param>
    /// <returns>Die Liste.</returns>
    public static Laufvergleich Bilden(
        IReadOnlyList<(string Name, string Zusatz, Planmerkmale Merkmale, Laufplan? Lauf)> plaene,
        int gezeigt,
        IEnumerable<(Kostenkriterium Kriterium, Zielfarbe Farbe)> ziele)
    {
        ArgumentNullException.ThrowIfNull(plaene);
        (Kostenkriterium Kriterium, Zielfarbe Farbe)[] verfehlt = [.. ziele.Where(z => plaene.Any(p => Anzahl(p.Merkmale, z.Kriterium) > 0))];
        bool Ueberall(Kostenkriterium k) => plaene.Count > 1 && plaene.Select(p => Anzahl(p.Merkmale, k)).Distinct().Count() == 1;
        (Kostenkriterium Kriterium, Zielfarbe Farbe)[] spalten = [.. verfehlt.Where(z => !Ueberall(z.Kriterium))];
        return new Laufvergleich(
            [.. spalten.Select(z => new Laufvergleichsspalte(Planqualitaet.Name(z.Kriterium), z.Farbe))],
            [.. plaene.Select((p, i) => new Laufvergleichszeile(p.Name, p.Zusatz, i == gezeigt, [.. spalten.Select(z => Zelle(plaene, i, gezeigt, z.Kriterium))], p.Lauf))],
            string.Join(", ", verfehlt.Where(z => Ueberall(z.Kriterium)).Select(z => $"{Planqualitaet.Name(z.Kriterium)} {Anzahl(plaene[0].Merkmale, z.Kriterium).ToString("N0", Deutsch)}")));
    }

    private static Laufvergleichszelle Zelle(IReadOnlyList<(string Name, string Zusatz, Planmerkmale Merkmale, Laufplan? Lauf)> plaene, int nummer, int gezeigt, Kostenkriterium k)
    {
        int[] alle = [.. plaene.Select(p => Anzahl(p.Merkmale, k))];
        int mehr = alle[nummer] - alle[gezeigt];
        string unterschied = mehr switch
        {
            0 => string.Empty,
            < 0 => "−" + (-mehr).ToString("N0", Deutsch),
            _ => "+" + mehr.ToString("N0", Deutsch),
        };
        return new Laufvergleichszelle(alle[nummer].ToString("N0", Deutsch), unterschied, mehr < 0, alle[nummer] == alle.Min() && alle.Max() > alle.Min());
    }

    private static int Anzahl(Planmerkmale merkmale, Kostenkriterium k) => merkmale.Anzahl.GetValueOrDefault(k);
}

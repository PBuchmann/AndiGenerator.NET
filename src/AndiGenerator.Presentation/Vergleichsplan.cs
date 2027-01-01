// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Presentation;

/// <summary>Ein Plan für die Liste <see cref="Laufvergleich"/>.</summary>
/// <param name="Name">Wie er heißt.</param>
/// <param name="Zusatz">Die Rechenzeit, und ob nach der Wertung des Meinl-Generators gerechnet wurde.</param>
/// <param name="OhneTermin">So viele Spiele haben keinen gültigen Termin.</param>
/// <param name="Merkmale">Die Verstöße je Kriterium.</param>
/// <param name="Punkte">Seine Strafpunkte je Kriterium.</param>
/// <param name="Bewiesen">Bei welchen Kriterien es bewiesen nicht besser geht.</param>
/// <param name="Lauf">Der gespeicherte Lauf, oder <c>null</c> beim jetzigen.</param>
public sealed record Vergleichsplan(string Name, string Zusatz, int OhneTermin, Planmerkmale Merkmale, Planpunkte Punkte, IReadOnlyCollection<Kostenkriterium> Bewiesen, Laufplan? Lauf)
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt einen Wert, der angibt, ob er gerade entsteht.</summary>
    public bool Rechnet { get; init; }

    /// <summary>Holt, was der Meinl-Generator dazu ungefähr sagen würde, oder <c>null</c>, wenn es nichts zu vergleichen gibt.</summary>
    public double? Meinlpunkte { get; init; }

    /// <summary>Holt alle Strafpunkte; weniger ist besser.</summary>
    public double Strafpunkte => Punkte.Summe + (OhneTermin * (double)Abkuehlsuche.PunkteOhneTermin);

    /// <summary>Holt, woraus sich die Strafpunkte zusammensetzen, das Schwerste zuerst.</summary>
    public string Zusammensetzung
    {
        get
        {
            var zeilen = new List<string> { $"{Zahl(Strafpunkte)} Strafpunkte, weniger ist besser:" };
            if (OhneTermin > 0)
            {
                zeilen.Add($"{Zahl(OhneTermin * (double)Abkuehlsuche.PunkteOhneTermin)}  {OhneTermin} ohne gültigen Termin");
            }

            zeilen.AddRange(Punkte.JeKriterium.Where(p => p.Value > 0).OrderByDescending(p => p.Value)
                .Select(p => $"{Zahl(p.Value)}  {Zahl(Merkmale.Anzahl.GetValueOrDefault(p.Key))} × {Laufvergleichsspalte.Kurzname(p.Key)}"));
            if (Punkte.Verteilung >= 0.5)
            {
                zeilen.Add($"{Zahl(Punkte.Verteilung)}  Zuschlag, weil es einzelne Mannschaften öfter trifft");
            }

            if (Meinlpunkte is { } m)
            {
                zeilen.Add($"Im Meinl-Generator wären es etwa {Zahl(m)} (nur zum Vergleich).");
            }

            return string.Join(Environment.NewLine, zeilen);
        }
    }

    private static string Zahl(double punkte) => punkte.ToString("N0", Deutsch);
}

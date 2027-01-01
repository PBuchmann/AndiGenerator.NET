// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.RegularExpressions;
using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Ein Ziel in der Liste <see cref="Laufvergleich"/>; ein Klick zeigt darunter nur dieses.</summary>
/// <param name="Name">Sein Name.</param>
/// <param name="Farbe">Seine Farbe, überall dieselbe.</param>
/// <param name="Kriterien">Die Kriterien, die es zusammenzählt.</param>
/// <param name="Gewaehlt">Ob gerade nur dieses Ziel zu sehen ist.</param>
public sealed partial record Laufvergleichsspalte(string Name, Zielfarbe Farbe, IReadOnlyList<Kostenkriterium> Kriterien, bool Gewaehlt) : IZielauswahl
{
    /// <summary>Holt den Namen mit Trennstellen: Sonst bräche die schmale Spalte lange Wörter mittendrin um.</summary>
    public string Kopf => Fugen().Replace(Kurz, "-" + Environment.NewLine);

    /// <summary>Holt den Namen ohne das, was sich von selbst versteht.</summary>
    private string Kurz => Kriterien.Count != 1 ? Name : Kurzname(Kriterien[0]);

    /// <summary>Der Name eines Ziels ohne das, was sich von selbst versteht.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Zum Beispiel „Lange Serien“.</returns>
    public static string Kurzname(Kostenkriterium k) => k switch
    {
        Kostenkriterium.WechselSerie => "Lange Serien",
        Kostenkriterium.Spielverteilung => "Lange Pausen",
        Kostenkriterium.Auswaertskoppel => "Auswärtskoppeln",
        Kostenkriterium.HeimkoppelWennMoeglich => "Heimkoppeln wenn möglich",
        _ => Planqualitaet.Name(k),
    };

    [GeneratedRegex(@"(?<=\p{L}{5})(?=(koppeln?|spieltage|abstand|serien|wechsel|belegung)\b)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Fugen();
}

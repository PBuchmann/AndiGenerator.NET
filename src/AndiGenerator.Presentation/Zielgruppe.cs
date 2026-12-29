// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Eine der vier Gruppen von Zielen auf der Seite „Ihr Plan“ (Peter, 29.12.2026): Pflicht, Wünsche der Vereine, Güte, Feinschliff. Was noch
/// offen ist, steht je Ziel in einer Zeile; was erreicht ist, zusammen in einer.
/// </summary>
/// <param name="Name">Der Name der Gruppe.</param>
/// <param name="Erklaerung">Was sie bedeutet, in einem Satz.</param>
/// <param name="Offene">Die Ziele, die der Plan noch nicht ganz erreicht.</param>
/// <param name="Erreichte">Die Namen der erreichten Ziele.</param>
/// <param name="Kriterien">Alle offenen Kriterien der Gruppe, wenn sie sich zusammen zeigen lassen.</param>
public sealed record Zielgruppe(string Name, string Erklaerung, IReadOnlyList<Zielzeile> Offene, IReadOnlyList<string> Erreichte, IReadOnlyList<Kostenkriterium> Kriterien) : IZielauswahl
{
    /// <summary>Holt einen Wert, der angibt, ob alle Ziele der Gruppe erreicht sind.</summary>
    public bool IstErreicht => Offene.Count == 0;

    /// <summary>Holt, wie viele Ziele erreicht sind, z. B. „3 von 5 Zielen erreicht“.</summary>
    public string Stand
    {
        get
        {
            int alle = Offene.Count + Erreichte.Count;
            return (IstErreicht, alle) switch
            {
                (true, 1) => "erreicht",
                (true, _) => string.Create(CultureInfo.InvariantCulture, $"alle {alle} Ziele erreicht"),
                (_, 1) => "noch offen",
                _ => string.Create(CultureInfo.InvariantCulture, $"{Erreichte.Count} von {alle} Zielen erreicht"),
            };
        }
    }

    /// <summary>Holt die erreichten Ziele in einer Zeile.</summary>
    public string ErreichteZeile => string.Join(" · ", Erreichte);

    /// <summary>Holt einen Wert, der angibt, ob es erreichte Ziele gibt.</summary>
    public bool HatErreichte => Erreichte.Count > 0;

    /// <summary>Holt einen Wert, der angibt, ob ein Klick alle offenen Ziele der Gruppe zusammen zeigt.</summary>
    public bool IstWaehlbar => Kriterien.Count > 1;
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>Der Stand eines Laufs der <see cref="Variantensuche"/>.</summary>
/// <param name="Art">Welcher Lauf.</param>
/// <param name="Auftrag">Sein Auftrag.</param>
/// <param name="Plan">Sein bester Plan bis jetzt.</param>
/// <param name="Zeit">Seine Rechenzeit.</param>
/// <param name="Fertig">Er ist zu Ende.</param>
/// <param name="Schritte">Bei weniger Verstößen: die Schritte, z. B. „114 → 108 → 100 (nicht mehr)“; sonst leer.</param>
/// <param name="Erreicht">Bei weniger Verstößen: die zuletzt erreichte Grenze, oder <c>null</c>.</param>
public sealed record Laufstand(Laufart Art, Suchauftrag Auftrag, IReadOnlyList<Spiel> Plan, TimeSpan Zeit, bool Fertig, string Schritte, int? Erreicht)
{
    /// <summary>Holt die Schritte der Kette (Hauptlauf, Peter 17.11.2026); leer bei den anderen Läufen.</summary>
    public IReadOnlyList<Kettenschritt> Kette { get; init; } = [];

    /// <summary>Holt die weichen Grenzen, die die Kette bis jetzt erreicht hat; leer ohne Kette.</summary>
    public IReadOnlyDictionary<Kostenkriterium, int> KetteErreicht { get; init; } = new Dictionary<Kostenkriterium, int>();

    /// <summary>Holt den Stand des Ausgleichs, oder <c>null</c> ohne Ausgleich.</summary>
    public Ausgleichsstand? Ausgleich { get; init; }
}

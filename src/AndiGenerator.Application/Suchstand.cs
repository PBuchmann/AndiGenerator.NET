// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Application;

/// <summary>Der Stand der <see cref="Variantensuche"/>.</summary>
/// <param name="Phase">0 = HiGHS rechnet, 1 = die Läufe rechnen, 2 = fertig.</param>
/// <param name="Zeit">Zeit seit dem Start.</param>
/// <param name="Gesamt">Geplante Dauer.</param>
/// <param name="SchrankeA">Bewiesene Untergrenze der Pflicht, oder <c>null</c>.</param>
/// <param name="SchrankeB">Bewiesene Untergrenze der Wünsche, oder <c>null</c>.</param>
/// <param name="HighsSekunden">Nach so vielen Sekunden war HiGHS fertig (leer ohne HiGHS oder solange es rechnet).</param>
/// <param name="Tausch">Die Wünsche, die sich nur gegen andere tauschen lassen.</param>
/// <param name="Laeufe">Die Läufe.</param>
/// <param name="Pausiert">Die Suche ist angehalten.</param>
public sealed record Suchstand(int Phase, TimeSpan Zeit, TimeSpan Gesamt, int? SchrankeA, int? SchrankeB, string HighsSekunden, IReadOnlyList<Kostenkriterium> Tausch, IReadOnlyList<Laufstand> Laeufe, bool Pausiert)
{
    /// <summary>Holt die Rechnungen von HiGHS in Phase 1 (Basis zuerst; leer ohne HiGHS).</summary>
    public IReadOnlyList<Highsstand> Highs { get; init; } = [];

    /// <summary>Holt einen Wert, der angibt, ob der Löser (CP-SAT bzw. HiGHS) an der Einteilung der Staffel noch rechnet.</summary>
    public bool LoeserRechnet { get; init; }

    /// <summary>Holt den Beweis für die Kriterien, die nach der Pflicht am meisten zählen, oder <c>null</c>.</summary>
    public Gruppenbeweis? Beweis { get; init; }

    /// <summary>Holt die Grenzen, die der Löser bis jetzt bewiesen hat, je Gruppe von Kriterien die höchste.</summary>
    public IReadOnlyList<Gruppengrenze> Grenzen { get; init; } = [];

    /// <summary>Holt einen Wert, der angibt, ob die Suche zu Ende ist.</summary>
    public bool Fertig => Phase == 2;
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Presentation;

/// <summary>Was eine Verbesserung des besten Plans bei einem Kriterium geändert hat.</summary>
/// <param name="Text">Kriterium und Änderung, z. B. „A · Hallenbelegung 3 → 1“.</param>
/// <param name="Besser">Das Kriterium ist besser geworden (sonst schlechter).</param>
public sealed record Planaenderung(string Text, bool Besser)
{
    private const int AenderungenHoechstens = 4;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>
    /// Was sich zwischen zwei besten Plänen geändert hat: die Änderungen der Verstöße, wichtigste
    /// Stufe zuerst. Leer, wenn die beiden nicht vergleichbar sind.
    /// </summary>
    /// <param name="alt">Die Kriterien des vorigen besten Plans.</param>
    /// <param name="neu">Die Kriterien des jetzigen besten Plans.</param>
    /// <returns>Höchstens vier Änderungen.</returns>
    public static IReadOnlyList<Planaenderung> Vergleichen(IReadOnlyList<Kriterienwert>? alt, IReadOnlyList<Kriterienwert>? neu)
    {
        if (!Vergleichbar(alt, neu))
        {
            return [];
        }

        Dictionary<Kostenkriterium, double> vorige = alt.ToDictionary(k => k.Kriterium, k => k.Wert);
        return neu
            .Select(k => (Neu: k, Alt: vorige.GetValueOrDefault(k.Kriterium)))
            .Where(u => Math.Abs(u.Neu.Wert - u.Alt) >= 0.5)
            .OrderBy(u => u.Neu.Stufe)
            .ThenByDescending(u => Math.Abs(u.Neu.Wert - u.Alt))
            .Take(AenderungenHoechstens)
            .Select(u => Aenderung(u.Neu, u.Alt))
            .ToArray();
    }

    /// <summary>Gibt an, ob sich zwei beste Pläne vergleichen lassen (beide nach Verstößen je Stufe).</summary>
    /// <param name="alt">Die Kriterien des vorigen besten Plans.</param>
    /// <param name="neu">Die Kriterien des jetzigen besten Plans.</param>
    /// <returns><c>true</c>, wenn sie vergleichbar sind.</returns>
    public static bool Vergleichbar([NotNullWhen(true)] IReadOnlyList<Kriterienwert>? alt, [NotNullWhen(true)] IReadOnlyList<Kriterienwert>? neu) =>
        alt is { Count: > 0 } && neu is { Count: > 0 } && alt[0].Stufe is not null && neu[0].Stufe is not null;

    private static Planaenderung Aenderung(Kriterienwert neu, double alt) =>
        new(string.Create(Deutsch, $"{neu.Stufe} · {Planqualitaet.Name(neu.Kriterium)}  {alt:0} → {neu.Wert:0}"), neu.Wert < alt);
}

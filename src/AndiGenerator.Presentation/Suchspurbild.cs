// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was die Rechenkerne gerade tun (Seite „Ihr Plan“, solange gerechnet wird).</summary>
/// <param name="Kerne">Je Rechenkern der Balken seines Versuchs.</param>
/// <param name="Versuche">Die letzten beendeten Versuche, alt nach neu.</param>
/// <param name="Text">Die Zahlen dazu, z. B. „54,6 Mio. Pläne geprüft“.</param>
/// <param name="Bilanz">Was die beendeten Versuche gebracht haben, in einem Satz.</param>
public sealed record Suchspurbild(IReadOnlyList<Kernbalken> Kerne, IReadOnlyList<Versuchspunkt> Versuche, string Text, string Bilanz)
{
    /// <summary>Holt einen Wert, der angibt, ob schon ein Versuch zu Ende ist.</summary>
    public bool HatVersuche => Versuche.Count > 0;
}

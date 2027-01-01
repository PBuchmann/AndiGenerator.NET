// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Was die Rechenkerne gerade tun (Seite „Ihr Plan“, solange gerechnet wird).</summary>
/// <param name="Kerne">Je Rechenkern der Balken seines Versuchs.</param>
/// <param name="Text">Die Zahlen dazu, z. B. „54,6 Mio. Pläne geprüft“.</param>
/// <param name="Bilanz">Was die beendeten Versuche gebracht haben, in einem Satz; leer, solange keiner zu Ende ist.</param>
public sealed record Suchspurbild(IReadOnlyList<Kernbalken> Kerne, string Text, string Bilanz)
{
    /// <summary>Holt, was die Balken bedeuten und was sie gebracht haben.</summary>
    public string Hinweis => "Jeder Balken ist ein Rechenkern, der gerade einen besseren Plan sucht. Ist er voll, beginnt der nächste Versuch."
        + (Bilanz.Length == 0 ? string.Empty : Environment.NewLine + Bilanz + ".");
}

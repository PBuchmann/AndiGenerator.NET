// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Die Arten von Verstößen eines Gewichts als Schalter unter seinem Tacho (Saisonmatrix).</summary>
/// <param name="Stufe">Das Gewicht.</param>
/// <param name="Titel">Z. B. „Pflicht“.</param>
/// <param name="Arten">Die Arten mit Anzahl.</param>
/// <param name="NurDiese">Ob die Matrix gerade nur dieses Gewicht zeigt.</param>
/// <param name="LeerText">Was ohne Schalter dasteht, z. B. „keine Verstöße“ oder „2 Spiele ohne gültigen Termin“.</param>
public sealed record Saisongruppe(Stufe Stufe, string Titel, IReadOnlyList<Saisonart> Arten, bool NurDiese, string LeerText)
{
    /// <summary>Holt den Text des Knopfs, der nur dieses Gewicht zeigt (oder wieder alle).</summary>
    public string KnopfText => NurDiese ? "Wieder alle zeigen" : "Nur " + Titel + " zeigen";

    /// <summary>Holt einen Wert, der angibt, ob es Arten gibt.</summary>
    public bool HatArten => Arten.Count > 0;
}

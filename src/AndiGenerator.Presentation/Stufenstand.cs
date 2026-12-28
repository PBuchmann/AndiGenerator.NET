// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Presentation;

/// <summary>Eine Stufe im Leitstand: was der beste Plan dort hat und ob es besser geht.</summary>
/// <param name="Titel">Z. B. „A · Pflicht“.</param>
/// <param name="Wert">Verstöße (A und B) bzw. Punkte (C und D).</param>
/// <param name="Einheit">„Verstöße“ oder „Punkte“.</param>
/// <param name="Urteil">Was darüber bekannt ist, z. B. „bestmöglich (bewiesen)“.</param>
/// <param name="Zustand">Färbt das Urteil.</param>
public sealed record Stufenstand(string Titel, string Wert, string Einheit, string Urteil, Spielraumzustand Zustand);

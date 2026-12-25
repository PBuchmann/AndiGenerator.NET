// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Persistence.ClickTt;

/// <summary>Ein Wunsch „zusammen mit“ (<c>together</c>) oder „im Wechsel mit“ (<c>avoid</c>) einer anderen Mannschaft des Vereins.</summary>
/// <param name="Zusammen"><c>true</c> für „zusammen mit“, <c>false</c> für „im Wechsel mit“.</param>
/// <param name="Geschlecht">Art der anderen Mannschaft (Attribut <c>gender</c>).</param>
/// <param name="Nummer">Nummer der anderen Mannschaft (Attribut <c>number</c>).</param>
public sealed record ClickTtVereinswunsch(bool Zusammen, string Geschlecht, int Nummer);

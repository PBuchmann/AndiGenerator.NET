// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Presentation;

/// <summary>Ein Plan im Diagrammvergleich unter der Tabelle „Pläne zur Wahl“.</summary>
/// <param name="Name">Der Name des Plans, z. B. „Ausgewogen“.</param>
/// <param name="Wert">Der Wert des Kriteriums, z. B. „3-Tage-Abstand: 4“.</param>
/// <param name="Daten">Die Diagrammdaten des Plans.</param>
/// <param name="Hervorgehoben">Ob es der angeklickte Plan ist.</param>
public sealed record Plandiagramm(string Name, string Wert, Diagrammdaten Daten, bool Hervorgehoben);

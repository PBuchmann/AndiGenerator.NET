// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Etwas Anklickbares auf der Seite „Ihr Plan“, nach dem sich die Ansichten des Plans richten: ein Ziel oder die ganze Pflicht.</summary>
public interface IZielauswahl
{
    /// <summary>Holt den Namen.</summary>
    string Name { get; }

    /// <summary>Holt die Kriterien, die in der Zahl stecken (leer: nicht anklickbar).</summary>
    IReadOnlyList<Kostenkriterium> Kriterien { get; }
}

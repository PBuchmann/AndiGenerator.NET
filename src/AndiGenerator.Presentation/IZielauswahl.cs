// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Etwas Anklickbares auf der Seite „Ihr Plan“, zu dem ein Fenster zeigt, wen es trifft und wann: ein Ziel oder eine ganze Gruppe.</summary>
public interface IZielauswahl
{
    /// <summary>Holt den Namen für die Überschrift des Fensters.</summary>
    string Name { get; }

    /// <summary>Holt die Kriterien, die in der Zahl stecken (leer: nicht anklickbar).</summary>
    IReadOnlyList<Kostenkriterium> Kriterien { get; }
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Rendering;

namespace AndiGenerator.Presentation;

/// <summary>Das Bild zu einer angeklickten Zahl der Seite „Ihr Plan“, für einen Plan.</summary>
/// <param name="Name">Der Plan, z. B. „Ausgewogen“.</param>
/// <param name="Daten">Die Diagrammdaten des Plans, oder <c>null</c>, wenn das Kriterium kein eigenes Diagramm hat.</param>
/// <param name="Teile">Der Teil der Diagramme, der zum Kriterium gehört.</param>
public sealed record Plandiagramm(string Name, Diagrammdaten? Daten, IReadOnlyList<Diagrammteil> Teile)
{
    /// <summary>Holt das Kriterium, um das es geht, oder <c>null</c> bei einer ganzen Gruppe.</summary>
    public Kostenkriterium? Kriterium { get; init; }

    /// <summary>Holt die Farben der Ziele auf der Seite „Ihr Plan“; das Fenster zeigt jedes in derselben.</summary>
    public IReadOnlyDictionary<Kostenkriterium, Zielfarbe> Farben { get; init; } = new Dictionary<Kostenkriterium, Zielfarbe>();

    /// <summary>Holt einen Wert, der angibt, ob es ein Diagramm gibt.</summary>
    public bool HatDiagramm => Daten is not null;

    /// <summary>Holt die betroffenen Mannschaften mit Tagen oder Wünschen (ohne eigenes Diagramm und beim Wechsel).</summary>
    public IReadOnlyList<Verstosszeile> Zeilen { get; init; } = [];

    /// <summary>Holt einen Wert, der angibt, ob Mannschaften aufgeführt sind.</summary>
    public bool HatZeilen => Zeilen.Count > 0;

    /// <summary>Holt die Saison mit genau diesen Verstößen (Pflicht und Wünsche insgesamt), oder <c>null</c>.</summary>
    public Saisonmatrix? Matrix { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob es die Saison dazu gibt.</summary>
    public bool HatMatrix => Matrix is { Wochen.Count: > 0 };

    /// <summary>Holt einen Wert, der angibt, ob der Plan hier gar nichts verletzt.</summary>
    public bool OhneVerstoss => !HatDiagramm && !HatZeilen;
}

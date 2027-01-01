// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Ein Ziel, das der Plan noch nicht ganz erreicht (Seite „Ihr Plan“): wie oft, bei wem, und wie es im ersten Plan war.</summary>
/// <param name="Name">Der Name der Regel, überall derselbe.</param>
/// <param name="Erklaerung">Was gezählt wird und warum (Hinweis).</param>
/// <param name="Farbe">Die Farbe, dieselbe wie in der Liste der Pläne.</param>
/// <param name="Anfang">Wie oft es im ersten Plan verfehlt wurde.</param>
/// <param name="Wert">Wie oft es jetzt verfehlt wird.</param>
/// <param name="Grenze">Wie oft es bewiesen mindestens verfehlt wird, oder <c>null</c>, solange nichts bewiesen ist.</param>
/// <param name="Partner">Die Ziele, mit denen zusammen die Grenze gilt; leer, wenn sie für dieses allein gilt.</param>
/// <param name="Zellen">Je Mannschaft, wie oft es sie trifft; leer, wenn es nicht je Mannschaft zählt.</param>
/// <param name="Kriterien">Das Kriterium; leer bei Spielen ohne Termin (dazu gibt es kein Fenster).</param>
public sealed record Zielzeile(
    string Name,
    string Erklaerung,
    Zielfarbe Farbe,
    int Anfang,
    int Wert,
    int? Grenze,
    string Partner,
    IReadOnlyList<Zielzelle> Zellen,
    IReadOnlyList<Kostenkriterium> Kriterien) : IZielauswahl
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt einen Wert, der angibt, ob ein anderes Ziel gewählt ist.</summary>
    public bool Blass { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob beim Nachoptimieren ein Wunsch dazu möglich ist; die Pflicht ist immer geschützt.</summary>
    public bool MitWunsch { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob es dazu schon einen Wunsch gibt.</summary>
    public bool Gewuenscht { get; init; }

    /// <summary>Holt, wie oft es bewiesen in jedem Plan mindestens verfehlt wird.</summary>
    public int Mindestens { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob noch weniger davon möglich sein könnte.</summary>
    public bool WenigerGeht => Wert > Mindestens;

    /// <summary>Holt die Aufschrift des Knopfs beim Nachoptimieren.</summary>
    public string Wenigertext => WenigerGeht ? "Weniger davon" : "Geht nicht besser";

    /// <summary>Holt die Aufschrift des Knopfs, mit dem es nicht schlechter werden darf.</summary>
    public string Haltentext => Gewuenscht ? "Loslassen" : "Halten";

    /// <summary>Holt die Zahl als Text.</summary>
    public string Zahl => Wert.ToString("N0", Deutsch);

    /// <summary>Holt einen Wert, der angibt, ob bewiesen ist, dass es nicht besser geht.</summary>
    public bool Bewiesen => Grenze >= Wert;

    /// <summary>Holt die Grenze als Text; ein Strich, solange nichts bewiesen ist.</summary>
    public string Grenztext => (Grenze, Partner.Length > 0 && !Bewiesen) switch
    {
        (null, _) => "–",
        ({ } g, true) => "≈ " + g.ToString("N0", Deutsch),
        ({ } g, _) => g.ToString("N0", Deutsch),
    };

    /// <summary>Holt, was die Grenze bedeutet.</summary>
    public string Grenzhinweis => (Grenze, Bewiesen, Partner.Length > 0) switch
    {
        (null, _, _) => "Dafür ist noch nichts bewiesen.",
        (_, true, false) => "Weniger geht nicht, das ist bewiesen.",
        (_, true, true) => $"Bewiesen, zusammen mit: {Partner}. Weniger geht hier nur, wenn es dort mehr wird.",
        (_, _, false) => "Bewiesen: Darunter kommt kein Plan, der bei allem Wichtigeren so gut ist. Ob es dazwischen noch besser geht, ist offen.",
        _ => $"Bewiesen ist die Grenze zusammen mit: {Partner}. Hier steht der Anteil; wird es dort mehr, geht es hier auch tiefer.",
    };

    /// <summary>Holt den Wert des ersten Plans mit Pfeil, z. B. „48 →“.</summary>
    public string Vorher => Anfang.ToString("N0", Deutsch) + " →";

    /// <summary>Holt einen Wert, der angibt, ob ein Klick zeigt, wen es trifft.</summary>
    public bool IstWaehlbar => Kriterien.Count > 0;
}

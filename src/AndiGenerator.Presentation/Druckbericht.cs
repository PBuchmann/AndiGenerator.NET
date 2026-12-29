// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Referenz;
using AndiGenerator.Rendering;

namespace AndiGenerator.Presentation;

/// <summary>
/// Baut die Abschnitte des Ausdrucks (Original <c>TFormPrintSelection</c>/<c>PlanPanel</c>) aus denselben Zeilen wie die
/// Ansichten. Überschriften mit den Tippfehlern des Originals („letzer“, „Nachbarmanschaften“) sind korrigiert.
/// </summary>
internal static class Druckbericht
{
    /// <summary>Schriftgröße für Text und Tabellen.</summary>
    internal const double Groesse = 9;

    private const double Einzug = 16;

    /// <summary>
    /// Abschnitt „Terminwünsche“: das Raster der Wünsche mit Legende, dann die Hinweise und je Mannschaft ihre Wünsche
    /// und die Auswertung.
    /// </summary>
    /// <param name="uebersicht">Die Terminwünsche oder <c>null</c>.</param>
    /// <returns>Der Abschnitt.</returns>
    internal static Abschnitt Terminwuensche(Terminwunschuebersicht? uebersicht)
    {
        var bausteine = new List<Baustein>();
        if (uebersicht is Terminwunschuebersicht u && new Terminwunschzeichner(u, null, mitLegende: true).Zeichnen() is { Breite: > 0 } raster)
        {
            bausteine.Add(new Grafik(raster.Breite, raster.Hoehe, f => new Terminwunschzeichner(u, f, mitLegende: true).Zeichnen()));
        }

        bausteine.AddRange(Terminwunschzeile.Bilden(uebersicht)
            .Select(z => new Textzeile(z.Text, Groesse, Wunschfarbe(z.Farbe), z.Ebene < 2, z.Ebene * Einzug, z.Ebene == 0 ? Groesse : 0)));
        return new Abschnitt("Terminwünsche", OderHinweis(bausteine));
    }

    /// <summary>Abschnitt mit Terminzeilen (Spielplan, Mannschaftspläne, Termine der Nachbarmannschaften).</summary>
    /// <param name="titel">Der Titel.</param>
    /// <param name="zeilen">Die Zeilen der Ansicht.</param>
    /// <returns>Der Abschnitt.</returns>
    internal static Abschnitt Termine(string titel, IReadOnlyList<Terminzeile> zeilen)
    {
        List<Baustein> bausteine = zeilen.Count == 0 ? [] : [new Tabelle(null, zeilen.Select(Zeile).ToList(), Groesse, LetzteSpalteUmbrechen: true)];
        return new Abschnitt(titel, OderHinweis(bausteine));
    }

    /// <summary>Abschnitt „Meldungen“: je Mannschaft, was der Plan bei ihr verletzt.</summary>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <returns>Der Abschnitt.</returns>
    internal static Abschnitt Meldungen(Planbewertung bewertung)
    {
        var bausteine = new List<Baustein>();
        foreach (Mannschaftsbewertung m in bewertung.Mannschaften.Where(m => m.Meldungen.Count > 0))
        {
            bausteine.Add(new Textzeile(m.Name, Groesse, Farbe.Tinte, Fett: true, AbstandDavor: Groesse));
            bausteine.AddRange(m.Meldungen.Select(t => new Textzeile(t, Groesse, Farbe.Tinte2, Einzug: Einzug)));
        }

        return new Abschnitt("Meldungen", OderHinweis(bausteine));
    }

    /// <summary>Abschnitt „Diagramme“: jedes Diagramm des Originals als eigene, bei Bedarf verkleinerte Grafik.</summary>
    /// <param name="daten">Die Diagrammdaten.</param>
    /// <returns>Der Abschnitt.</returns>
    internal static Abschnitt Diagramme(Diagrammdaten daten)
    {
        var bausteine = new List<Baustein>();
        foreach (Diagrammteil teil in Diagrammzeichner.Teile(daten))
        {
            Zeichengroesse groesse = new Diagrammzeichner(daten, null).Zeichnen(teil, 0);
            double abstand = bausteine.Count == 0 ? 0 : Groesse * 2;
            bausteine.Add(new Grafik(groesse.Breite, groesse.Hoehe, f => new Diagrammzeichner(daten, f).Zeichnen(teil, 0), abstand));
        }

        return new Abschnitt("Diagramme", bausteine.Count > 0 ? bausteine : [new Textzeile("Keine Spiele terminiert.", Groesse, Farbe.Grau)]);
    }

    private static List<Baustein> OderHinweis(List<Baustein> bausteine) =>
        bausteine.Count > 0 ? bausteine : [new Textzeile("Keine Einträge.", Groesse, Farbe.Grau)];

    private static Tabellenzeile Zeile(Terminzeile z) => z.Art switch
    {
        Planzeilenart.Abstand => Tabellenzeile.Leer,
        Planzeilenart.Ueberschrift => Tabellenzeile.Ueberschrift(z.Heim),
        _ => new Tabellenzeile([new(z.Datum), new(z.Zeit), new(z.Heim), new(z.Trenner), new(z.Gast), new(z.Hinweis, Farbe: Hinweisfarbe(z))], Zeilenfarbe(z.Art)),
    };

    /// <summary>Hinweise wie die Chips der Ansicht: rot bei Verstößen, ocker bei zu Beachtendem, sonst grau.</summary>
    private static Farbe? Hinweisfarbe(Terminzeile z)
    {
        if (z.Hinweis.Length == 0 || z.Art != Planzeilenart.Spiel)
        {
            return null;
        }

        IReadOnlyList<Hinweischip> chips = Hinweischip.Aus(z.Hinweis);
        if (chips.Any(c => c.Art == Hinweisart.Problem))
        {
            return Farbe.Schlecht;
        }

        return chips.Any(c => c.Art == Hinweisart.Warnung) ? Farbe.WarnungDunkel : Farbe.Grau;
    }

    private static Farbe Zeilenfarbe(Planzeilenart art) => art switch
    {
        Planzeilenart.Nachbarspiel => Farbe.Grau,
        Planzeilenart.EchtesNachbarspiel => Farbe.Akzent,
        _ => Farbe.Tinte,
    };

    private static Farbe Wunschfarbe(Terminwunschfarbe farbe) => farbe switch
    {
        Terminwunschfarbe.Gelb => Farbe.WarnungDunkel,
        Terminwunschfarbe.Rot => Farbe.Schlecht,
        Terminwunschfarbe.Gruen => Farbe.Gut,
        _ => Farbe.Tinte,
    };
}

// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Application;

/// <summary>Die Datei <c>Grenzen.xml</c> im Staffelordner: was alle Läufe bewiesen haben. Fehlt sie oder ist sie unlesbar, wird neu gerechnet.</summary>
public static class Grenzablage
{
    /// <summary>Der Name der Datei.</summary>
    public const string Dateiname = "Grenzen.xml";

    private static readonly CultureInfo Fest = CultureInfo.InvariantCulture;

    /// <summary>Liest die Datei.</summary>
    /// <param name="ordner">Der Staffelordner.</param>
    /// <returns>Das Gedächtnis des Lösers und, was zuletzt galt (oder <c>null</c>).</returns>
    public static (Grenzgedaechtnis Gedaechtnis, Grenzwissen? Wissen) Laden(string ordner)
    {
        string pfad = Path.Combine(ordner, Dateiname);
        try
        {
            if (File.Exists(pfad) && XDocument.Load(pfad).Root is { } wurzel)
            {
                Grenzeintrag[] eintraege = [.. wurzel.Elements("aufgabe").Select(e => new Grenzeintrag(
                    Text(e, "schluessel"),
                    Zahl(e, "wert"),
                    Text(e, "erreicht") == "true",
                    TimeSpan.FromSeconds(Zahl(e, "sekunden")),
                    DateTime.Parse(Text(e, "zuletzt"), Fest, DateTimeStyles.RoundtripKind)))];
                Grenzwissen? wissen = wurzel.Element("bewiesen") is { } b
                    ? new Grenzwissen(Text(b, "abdruck"), Vielleicht(b, "pflicht"), Vielleicht(b, "wuensche"), [.. b.Elements("grenze").Select(Grenze)])
                    : null;
                return (new Grenzgedaechtnis(eintraege), wissen);
            }
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException or XmlException or FormatException or ArgumentException or OverflowException)
        {
            // Grenzen lassen sich wieder ausrechnen.
        }

        return (new Grenzgedaechtnis(), null);
    }

    /// <summary>Schreibt die Datei.</summary>
    /// <param name="ordner">Der Staffelordner.</param>
    /// <param name="gedaechtnis">Das Gedächtnis des Lösers.</param>
    /// <param name="wissen">Was jetzt gilt, oder <c>null</c>.</param>
    public static void Speichern(string ordner, Grenzgedaechtnis gedaechtnis, Grenzwissen? wissen)
    {
        ArgumentNullException.ThrowIfNull(gedaechtnis);
        var wurzel = new XElement("grenzen");
        if (wissen is not null)
        {
            wurzel.Add(new XElement(
                "bewiesen",
                new XAttribute("abdruck", wissen.Abdruck),
                wissen.Pflicht is { } p ? new XAttribute("pflicht", p) : null,
                wissen.Wuensche is { } w ? new XAttribute("wuensche", w) : null,
                wissen.Grenzen.Select(g => new XElement(
                    "grenze",
                    new XAttribute("art", g.Art),
                    new XAttribute("wert", g.Wert),
                    g.Gewichte.Select(k => new XElement("ziel", new XAttribute("name", k.Key), new XAttribute("gewicht", k.Value)))))));
        }

        wurzel.Add(gedaechtnis.Eintraege().Select(e => new XElement(
            "aufgabe",
            new XAttribute("schluessel", e.Schluessel),
            new XAttribute("wert", e.Wert),
            new XAttribute("erreicht", e.Erreicht),
            new XAttribute("sekunden", (int)Math.Round(e.Gerechnet.TotalSeconds)),
            new XAttribute("zuletzt", e.Zuletzt.ToString("O", Fest)))));
        Directory.CreateDirectory(ordner);
        string pfad = Path.Combine(ordner, Dateiname);
        new XDocument(wurzel).Save(pfad + ".tmp");
        File.Move(pfad + ".tmp", pfad, overwrite: true);
    }

    private static Gruppengrenze Grenze(XElement e) => new(
        e.Elements("ziel").ToDictionary(z => Enum.Parse<Kostenkriterium>(Text(z, "name")), z => Zahl(z, "gewicht")),
        Zahl(e, "wert")) { Art = Enum.Parse<Grenzart>(Text(e, "art")) };

    private static string Text(XElement e, string name) => e.Attribute(name)?.Value ?? throw new FormatException(name);

    private static int Zahl(XElement e, string name) => int.Parse(Text(e, name), Fest);

    private static int? Vielleicht(XElement e, string name) => e.Attribute(name) is null ? null : Zahl(e, name);
}

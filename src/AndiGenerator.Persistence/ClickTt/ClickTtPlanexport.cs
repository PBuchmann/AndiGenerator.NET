// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using AndiGenerator.Persistence.Gemeinsam;

namespace AndiGenerator.Persistence.ClickTt;

/// <summary>
/// Schreibt die click-TT-Datei einer Staffel mit einem Plan als bestehendem Spielplan (Element <c>existingSchedule</c>), so dass
/// der Meinl-Generator ihn bewerten kann („vorhandenen Spielplan bewerten“; Peter, 22.12.2026). Alles andere bleibt, wie click-TT
/// es geliefert hat.
/// </summary>
public static class ClickTtPlanexport
{
    private const string Plan = "existingSchedule";

    /// <summary>Schreibt die Datei.</summary>
    /// <param name="quelle">Die click-TT-Datei der Staffel.</param>
    /// <param name="ziel">Die Zieldatei.</param>
    /// <param name="spiele">Die Spiele des Plans (ohne Termin werden übergangen): Zeitpunkt, Heim- und Gastmannschaft.</param>
    /// <exception cref="IOException">Eine Datei konnte nicht gelesen oder geschrieben werden.</exception>
    /// <exception cref="ClickTtFormatException">Die Quelle ist keine click-TT-Datei.</exception>
    public static void Schreiben(string quelle, string ziel, IEnumerable<(DateTime? Zeitpunkt, string Heim, string Gast)> spiele)
    {
        ArgumentException.ThrowIfNullOrEmpty(quelle);
        ArgumentException.ThrowIfNullOrEmpty(ziel);
        ArgumentNullException.ThrowIfNull(spiele);
        DelphiKompatibel.CodepagesRegistrieren();
        XDocument dokument;
        try
        {
            dokument = XDocument.Load(quelle, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException fehler)
        {
            throw new ClickTtFormatException("Die click-TT-Datei ist kein gültiges XML: " + fehler.Message, fehler);
        }

        XElement wurzel = dokument.Root ?? throw new ClickTtFormatException("Die click-TT-Datei ist leer.");
        XNamespace ns = wurzel.Name.Namespace;
        XElement plan = wurzel.Elements().FirstOrDefault(e => e.Name.LocalName == Plan) ?? Anlegen(wurzel, ns);
        plan.RemoveNodes();
        foreach ((DateTime zeitpunkt, string heim, string gast) in spiele.Where(s => s.Zeitpunkt.HasValue).Select(s => (s.Zeitpunkt.GetValueOrDefault(), s.Heim, s.Gast)))
        {
            plan.Add(new XElement(
                ns + "game",
                new XAttribute("day", zeitpunkt.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)),
                new XAttribute("time", zeitpunkt.ToString("HH:mm", CultureInfo.InvariantCulture)),
                new XAttribute("homeTeam", heim),
                new XAttribute("guestTeam", gast)));
        }

        var einstellungen = new XmlWriterSettings { Encoding = Encoding.GetEncoding("iso-8859-15"), Indent = true };
        using XmlWriter schreiber = XmlWriter.Create(ziel, einstellungen);
        dokument.Save(schreiber);
    }

    private static XElement Anlegen(XElement wurzel, XNamespace ns)
    {
        var plan = new XElement(ns + Plan);
        wurzel.AddFirst(plan);
        return plan;
    }
}

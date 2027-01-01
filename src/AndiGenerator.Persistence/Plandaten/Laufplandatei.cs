// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using System.Xml;

namespace AndiGenerator.Persistence.Plandaten;

/// <summary>
/// Die Pläne früherer Läufe einer Staffel: im Staffelordner unter <c>Laeufe</c> eine Datei je Lauf, im Format eines gemerkten Plans
/// (<see cref="GespeicherterPlanDatei"/>) mit Name, Zeitpunkt, Rechenzeit und Wertung am Wurzelknoten. Im Unterordner stehen sie nicht
/// zwischen den gemerkten Plänen.
/// </summary>
public static class Laufplandatei
{
    /// <summary>So viele Läufe ohne eigenen Namen bleiben; kommt einer dazu, fällt der älteste weg.</summary>
    public const int Hoechstens = 20;

    private const string Ordnername = "Laeufe";

    private const string Zeitformat = "yyyy-MM-dd HH.mm.ss";

    /// <summary>Speichert den Plan eines Laufs.</summary>
    /// <param name="staffelordner">Der Ordner der Staffel.</param>
    /// <param name="name">Ein eigener Name, oder leer.</param>
    /// <param name="zeitpunkt">Wann der Lauf zu Ende war.</param>
    /// <param name="rechenzeit">Wie lange er gerechnet hat.</param>
    /// <param name="wieMeinl">Ob nach der Wertung des Meinl-Generators gerechnet wurde.</param>
    /// <param name="spiele">Die Spiele.</param>
    /// <param name="wunsch">Was beim Nachoptimieren gewünscht war, oder leer.</param>
    /// <returns>Der gespeicherte Lauf.</returns>
    public static Laufplan Speichern(string staffelordner, string name, DateTime zeitpunkt, TimeSpan rechenzeit, bool wieMeinl, IEnumerable<GespeichertesSpiel> spiele, string wunsch = "")
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(wunsch);
        string ordner = Path.Combine(staffelordner, Ordnername);
        Directory.CreateDirectory(ordner);
        DatenKnoten plan = GespeicherterPlanDatei.Erzeugen(spiele);
        plan.Setzen("name", name);
        plan.Setzen("zeitpunkt", zeitpunkt.ToString(Zeitformat, CultureInfo.InvariantCulture));
        plan.Setzen("rechenzeit", (int)Math.Round(rechenzeit.TotalSeconds));
        plan.Setzen("wiemeinl", wieMeinl);
        if (wunsch.Length > 0)
        {
            plan.Setzen("wunsch", wunsch);
        }

        // Zwei Läufe in derselben Sekunde gibt es nur im Test.
        string stamm = Path.Combine(ordner, zeitpunkt.ToString(Zeitformat, CultureInfo.InvariantCulture));
        string pfad = Enumerable.Range(1, int.MaxValue).Select(i => stamm + (i == 1 ? string.Empty : " " + i.ToString(CultureInfo.InvariantCulture)) + ".xml").First(p => !File.Exists(p));

        PlanDatenDatei.Speichern(pfad + ".tmp", plan);
        File.Move(pfad + ".tmp", pfad);
        foreach (Laufplan alt in Alle(staffelordner).Where(l => l.Name.Length == 0).Skip(Hoechstens))
        {
            File.Delete(alt.Pfad);
        }

        return Lesen(pfad) ?? throw new IOException("Der Plan des Laufs ließ sich nicht wieder lesen.");
    }

    /// <summary>Gibt einem gespeicherten Lauf einen anderen Namen; einer mit Namen bleibt, bis man ihn löscht.</summary>
    /// <param name="lauf">Der Lauf.</param>
    /// <param name="name">Der Name, oder leer: Dann heißt er wieder nach seinem Zeitpunkt.</param>
    /// <returns>Der Lauf mit dem neuen Namen.</returns>
    public static Laufplan Umbenennen(Laufplan lauf, string name)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        ArgumentNullException.ThrowIfNull(name);
        DatenKnoten plan = PlanDatenDatei.Laden(lauf.Pfad);
        plan.Setzen("name", name);
        PlanDatenDatei.Speichern(lauf.Pfad + ".tmp", plan);
        File.Move(lauf.Pfad + ".tmp", lauf.Pfad, overwrite: true);
        return lauf with { Name = name };
    }

    /// <summary>Die Läufe einer Staffel, der neueste zuerst; unlesbare Dateien fehlen.</summary>
    /// <param name="staffelordner">Der Ordner der Staffel.</param>
    /// <returns>Die Läufe.</returns>
    public static IReadOnlyList<Laufplan> Alle(string staffelordner)
    {
        string ordner = Path.Combine(staffelordner, Ordnername);
        return Directory.Exists(ordner)
            ? [.. Directory.EnumerateFiles(ordner, "*.xml").Select(Lesen).OfType<Laufplan>().OrderByDescending(l => l.Zeitpunkt).ThenByDescending(l => l.Pfad, StringComparer.Ordinal)]
            : [];
    }

    private static Laufplan? Lesen(string pfad)
    {
        try
        {
            DatenKnoten plan = PlanDatenDatei.Laden(pfad);
            return DateTime.TryParseExact(plan.Lesen("zeitpunkt"), Zeitformat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime zeitpunkt)
                ? new Laufplan(pfad, plan.Lesen("name"), zeitpunkt, TimeSpan.FromSeconds(plan.LesenZahl("rechenzeit")), plan.LesenBool("wiemeinl"), GespeicherterPlanDatei.AusKnoten(plan)) { Wunsch = plan.Lesen("wunsch") }
                : null;
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException or PlanDatenFormatException or XmlException)
        {
            return null;
        }
    }
}

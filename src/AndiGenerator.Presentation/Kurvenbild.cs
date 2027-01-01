// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Kurve der Seite „Ihr Plan“ (Peter, 01.01.2027): Die Strafpunkte des Plans kommen von oben, die bewiesene Grenze von unten; treffen
/// sie sich, geht es nicht besser. Zu sehen ist das Ende des Laufs, so weit vergrößert, dass die Lücke zwischen beiden gut zu erkennen ist.
/// </summary>
/// <param name="Staende">Die Stände in zeitlicher Folge.</param>
/// <param name="Ende">Die Rechenzeit jetzt.</param>
public sealed record Kurvenbild(IReadOnlyList<Kurvenstand> Staende, TimeSpan Ende)
{
    /// <summary>So weit über dem jetzigen Plan beginnt der Ausschnitt, gemessen an der Lücke.</summary>
    private const double Davor = 1.4;

    /// <summary>Mindestens diesen Anteil der bisherigen Rechenzeit zeigt er.</summary>
    private const double Zeitanteil = 0.6;

    /// <summary>So viel Rand bleibt oben, damit die Linie nicht anstößt.</summary>
    private const double RandOben = 0.12;

    /// <summary>So viel von der Grenze ist unten zu sehen.</summary>
    private const double RandUnten = 0.35;

    /// <summary>Kleiner als diese Lücke in Strafpunkten wird nicht weiter vergrößert: Sonst sähe ein Pausentag nach einem großen Schritt aus.</summary>
    private const double KleinsteLuecke = 20;

    /// <summary>So viele Ziele nennt eine Änderung höchstens.</summary>
    private const int Genannt = 4;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly TimeSpan Mindestdauer = TimeSpan.FromSeconds(4);

    /// <summary>Holt den jetzigen Stand.</summary>
    public Kurvenstand Jetzt => Staende[^1];

    /// <summary>Holt die Beschriftung der Linie des Plans.</summary>
    public string Plantext => "Dieser Lauf: " + Zahl(Jetzt.Plan);

    /// <summary>Holt die Beschriftung der Grenze.</summary>
    public string Grenztext => "Bewiesene Grenze: " + Zahl(Math.Floor(Jetzt.Grenze));

    /// <summary>Holt die letzte Verbesserung in Worten, z. B. „Letzte Verbesserung vor 12 s: Lange Serien −2“.</summary>
    public string Zuletzt => Staende.LastOrDefault(s => s.Aenderung.Length > 0) is { } letzte
        ? $"Letzte Verbesserung vor {Dauer(Ende - letzte.Zeit)}: {letzte.Aenderung}"
        : "Noch keine Verbesserung gefunden.";

    /// <summary>Eine Rechenzeit als Text.</summary>
    /// <param name="zeit">Die Zeit.</param>
    /// <returns>Zum Beispiel „1:05 min“.</returns>
    public static string Uhr(TimeSpan zeit) => string.Create(Deutsch, $"{(int)zeit.TotalMinutes}:{zeit.Seconds:00} min");

    /// <summary>Nennt, was sich zwischen zwei Plänen geändert hat, das Wichtigste zuerst.</summary>
    /// <param name="aenderungen">Je Ziel der Name und wie viel häufiger es verfehlt wird.</param>
    /// <returns>Zum Beispiel „Lange Serien −2, Pausen +7“.</returns>
    public static string Geaendert(IEnumerable<(string Name, int Mehr)> aenderungen)
    {
        (string Name, int Mehr)[] alle = [.. aenderungen.Where(a => a.Mehr != 0)];
        string text = string.Join(", ", alle.Take(Genannt).Select(a => a.Name + (a.Mehr < 0 ? " −" : " +") + Math.Abs(a.Mehr).ToString("N0", Deutsch)));
        return alle.Length > Genannt ? text + " …" : text;
    }

    /// <summary>
    /// Welcher Teil zu sehen ist: Er beginnt kurz bevor der Plan etwa so gut war wie jetzt. Je kleiner die Lücke, desto stärker ist er
    /// vergrößert.
    /// </summary>
    /// <returns>Der Ausschnitt.</returns>
    public Kurvenausschnitt Ausschnitt()
    {
        (double plan, double grenze) = (Jetzt.Plan, Jetzt.Grenze);
        double luecke = Math.Max(plan - grenze, KleinsteLuecke);
        Kurvenstand ab = Staende.First(s => s.Plan <= plan + (Davor * luecke));
        double oben = Math.Max(ab.Plan, plan + ((Davor - 0.03) * luecke)) + (RandOben * luecke);
        double unten = grenze - (RandUnten * luecke);
        TimeSpan lang = Ende - ab.Zeit > Mindestdauer ? Ende - ab.Zeit : Mindestdauer;
        TimeSpan von = Ende - (lang * 1.12);
        if (von > Ende - ((Ende - Staende[0].Zeit) * Zeitanteil))
        {
            von = Ende - ((Ende - Staende[0].Zeit) * Zeitanteil);
        }

        return new Kurvenausschnitt(von > Staende[0].Zeit ? von : Staende[0].Zeit, oben, unten);
    }

    /// <summary>Der Stand zu einer Rechenzeit.</summary>
    /// <param name="zeit">Die Rechenzeit.</param>
    /// <returns>Seine Nummer.</returns>
    public int Standnummer(TimeSpan zeit)
    {
        int nummer = 0;
        for (int i = 1; i < Staende.Count && Staende[i].Zeit <= zeit; i++)
        {
            nummer = i;
        }

        return nummer;
    }

    /// <summary>Was unter der Maus liegt.</summary>
    /// <param name="stand">Die Nummer des Stands.</param>
    /// <param name="hoehe">Die Höhe (<see cref="Kurvenausschnitt.Hoehe"/>).</param>
    /// <param name="ausschnitt">Der Ausschnitt.</param>
    /// <param name="spielraum">So weit daneben trifft man die Linie des Plans noch.</param>
    /// <returns>Der Text, mehrzeilig; leer über dem Plan.</returns>
    public string Hinweis(int stand, double hoehe, Kurvenausschnitt ausschnitt, double spielraum)
    {
        ArgumentNullException.ThrowIfNull(ausschnitt);
        Kurvenstand s = Staende[stand];
        (double unten, double oben) = (ausschnitt.Hoehe(s.Grenze), ausschnitt.Hoehe(s.Plan));
        if (Math.Abs(hoehe - oben) <= spielraum)
        {
            string plan = $"Nach {Uhr(s.Zeit)}: {Zahl(s.Plan)} Strafpunkte";
            return s.Aenderung.Length > 0 ? plan + Environment.NewLine + s.Aenderung : plan;
        }

        if (hoehe > oben)
        {
            return string.Empty;
        }

        return hoehe < unten
            ? $"Weniger als {Zahl(Math.Floor(s.Grenze))} Strafpunkte geht bewiesen nicht,{Environment.NewLine}ohne dass ein wichtigeres Ziel schlechter wird."
            : $"Hier kann noch ein besserer Plan liegen:{Environment.NewLine}höchstens {Zahl(Math.Ceiling(s.Plan - s.Grenze))} Strafpunkte weniger";
    }

    private static string Zahl(double punkte) => punkte.ToString("N0", Deutsch);

    private static string Dauer(TimeSpan d) => d.TotalSeconds < 60 ? string.Create(Deutsch, $"{Math.Max(0, d.TotalSeconds):0} s") : Uhr(d);
}

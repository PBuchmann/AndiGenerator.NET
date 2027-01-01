// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Kurve der Seite „Ihr Plan“ (Peter, 01.01.2027): Der Plan kommt von oben, die bewiesene Grenze von unten; treffen sie sich, geht es
/// nicht besser. Dazwischen liegt je Ziel eine Farbe, die wichtigsten unten. Ist ein Ziel bewiesen erreicht, verschwindet seine Farbe, und
/// übrig bleibt, woraus die Lücke besteht.
/// </summary>
/// <param name="Staende">Die Stände in zeitlicher Folge.</param>
/// <param name="Schichten">Die Ziele von unten nach oben.</param>
/// <param name="Ende">Die Rechenzeit jetzt.</param>
public sealed record Kurvenbild(IReadOnlyList<Kurvenstand> Staende, IReadOnlyList<Kurvenschicht> Schichten, TimeSpan Ende)
{
    /// <summary>
    /// So weit über dem jetzigen Plan beginnt der vergrößerte Ausschnitt, gemessen an der Lücke (Peter, 01.01.2027: „etwas mehr von der
    /// Kurve“; vorher 0,28). Wer es genauer will, nimmt die Lupe.
    /// </summary>
    private const double Davor = 1.4;

    /// <summary>Mindestens diesen Anteil der bisherigen Rechenzeit zeigt er.</summary>
    private const double Zeitanteil = 0.6;

    /// <summary>So viel Rand bleibt oben, damit die Linie nicht anstößt.</summary>
    private const double RandOben = 0.12;

    /// <summary>So viel von der Grenze ist unten zu sehen.</summary>
    private const double RandUnten = 0.35;

    /// <summary>So viele Ziele nennt eine Änderung höchstens.</summary>
    private const int Genannt = 4;

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private static readonly TimeSpan Mindestdauer = TimeSpan.FromSeconds(4);

    /// <summary>Holt den jetzigen Stand.</summary>
    public Kurvenstand Jetzt => Staende[^1];

    /// <summary>Holt die Ziele, aus denen die Lücke besteht, das wichtigste zuerst.</summary>
    public IReadOnlyList<Kurvenschicht> Offen => [.. Schichten.Where((_, i) => Jetzt.Luecke[i] > 0)];

    /// <summary>Holt einen Wert, der angibt, ob eine Lücke bleibt.</summary>
    public bool HatOffene => Offen.Count > 0;

    /// <summary>Holt die Ziele, bei denen es bewiesen nicht besser geht, als Aufzählung; leer, solange es keine gibt.</summary>
    public string AmZiel => string.Join(", ", Schichten.Where((s, i) => Jetzt.Luecke[i] <= 0 && s.Plan > 0).Select(s => s.Name));

    /// <summary>Holt einen Wert, der angibt, ob es solche Ziele gibt.</summary>
    public bool HatAmZiel => AmZiel.Length > 0;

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
    /// Welcher Teil zu sehen ist. Der ganze Verlauf reicht von den zufällig verteilten Spielen bis jetzt; weil der Abstand am Ende gegen
    /// den Anfang winzig ist, ist die Skala zu beiden Seiten hin gestaucht. Der vergrößerte Ausschnitt beginnt kurz bevor der Plan etwa so
    /// gut war wie jetzt: Je kleiner die Lücke, desto stärker ist er vergrößert.
    /// </summary>
    /// <param name="ganz">Ob der ganze Verlauf zu sehen ist.</param>
    /// <param name="lupe">Wievielmal stärker der Ausschnitt vergrößert ist (ab 1).</param>
    /// <returns>Der Ausschnitt.</returns>
    public Kurvenausschnitt Ausschnitt(bool ganz, int lupe)
    {
        (double plan, double grenze) = (Jetzt.Plan, Jetzt.Grenze);
        double luecke = Math.Max(plan - grenze, Math.Max(1e-6, plan * 1e-4));
        if (ganz)
        {
            // Unten so weit, wie die Grenze schon gestiegen ist, höchstens bis zum Sechzehnfachen der Lücke: Sie beginnt bei null.
            double mitte = (plan + grenze) / 2;
            double unten = Math.Max(Staende.Min(s => s.Grenze), mitte - (8 * luecke));
            return new Kurvenausschnitt(Staende[0].Zeit, Staende.Max(s => s.Plan), Math.Min(unten, mitte - luecke), mitte, luecke / 2);
        }

        Kurvenstand ab = Staende.First(s => s.Plan <= plan + (Davor * luecke));
        double oben = Math.Max(ab.Plan, plan + ((Davor - 0.03) * luecke)) + (RandOben * luecke);
        double tief = grenze - (RandUnten * luecke);
        if (lupe > 1)
        {
            double spanne = (oben - tief) / lupe;
            oben = plan + (0.38 * spanne);
            tief = oben - spanne;
            ab = Staende.First(s => s.Plan <= oben);
        }

        TimeSpan lang = Ende - ab.Zeit > Mindestdauer ? Ende - ab.Zeit : Mindestdauer;
        TimeSpan von = Ende - (lang * 1.12);
        if (lupe == 1 && von > Ende - ((Ende - Staende[0].Zeit) * Zeitanteil))
        {
            von = Ende - ((Ende - Staende[0].Zeit) * Zeitanteil);
        }

        return new Kurvenausschnitt(von > Staende[0].Zeit ? von : Staende[0].Zeit, oben, tief);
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

    /// <summary>Was unter der Maus liegt: ein Ziel der Lücke oder, darüber und darunter, was das bedeutet.</summary>
    /// <param name="stand">Die Nummer des Stands.</param>
    /// <param name="hoehe">Die Höhe (<see cref="Kurvenausschnitt.Hoehe"/>).</param>
    /// <param name="ausschnitt">Der Ausschnitt.</param>
    /// <param name="spielraum">So weit daneben trifft man die Linie des Plans noch.</param>
    /// <returns>Der Text, mehrzeilig, und die Nummer der Schicht oder −1.</returns>
    public (string Text, int Schicht) Hinweis(int stand, double hoehe, Kurvenausschnitt ausschnitt, double spielraum)
    {
        ArgumentNullException.ThrowIfNull(ausschnitt);
        Kurvenstand s = Staende[stand];
        (double unten, double oben) = (ausschnitt.Hoehe(s.Grenze), ausschnitt.Hoehe(s.Plan));
        string wann = "nach " + Uhr(s.Zeit);
        if (Math.Abs(hoehe - oben) <= spielraum && s.Aenderung.Length > 0)
        {
            return ($"Besserer Plan {wann}{Environment.NewLine}{s.Aenderung}", -1);
        }

        if (hoehe > oben)
        {
            return (string.Empty, -1);
        }

        if (hoehe < unten)
        {
            return ($"So gut ist kein Plan,{Environment.NewLine}das ist bewiesen.", -1);
        }

        double summe = 0;
        double ganz = Math.Max(1e-9, s.Luecke.Sum());
        for (int i = 0; i < Schichten.Count; i++)
        {
            summe += s.Luecke[i];
            if (s.Luecke[i] > 0 && hoehe <= unten + ((oben - unten) * summe / ganz))
            {
                Kurvenschicht k = Schichten[i];
                string weiter = k.Spielraum.Length > 0 ? k.Spielraum : "Grenze noch offen";
                string jetzt = Jetzt.Luecke[i] <= 0 ? "jetzt: am Ziel" : $"jetzt: {k.Zahl}, {weiter}";
                string[] zeilen = k.Gruppe.Length == 0 || k.Zahl.Length == 0 ? [k.Name] : [k.Name, k.Gruppe, jetzt];
                return (string.Join(Environment.NewLine, zeilen), i);
            }
        }

        return (string.Empty, -1);
    }

    private static string Dauer(TimeSpan d) => d.TotalSeconds < 60 ? string.Create(Deutsch, $"{Math.Max(0, d.TotalSeconds):0} s") : Uhr(d);
}

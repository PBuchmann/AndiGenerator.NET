// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Summenkurve der Seite „Ihr Plan“ (Peter, 29.12.2026: „eine monoton sinkende Summen-Kurve, die aus den jeweils andern Kriterien
/// aufsummiert ist“): was noch offen ist, gewichtet wie in der Suche, je Ziel eine Schicht, die wichtigsten unten.
/// </summary>
/// <param name="Zeiten">Ab wann jeder Stand galt.</param>
/// <param name="Ende">Die Rechenzeit jetzt.</param>
/// <param name="Schichten">Die Schichten von unten nach oben.</param>
/// <param name="Titel">Was die Kurve zeigt.</param>
/// <param name="Stand">Der letzte Stand in Worten, z. B. „97 % weniger“.</param>
/// <param name="Zusatz">Die Zeile darunter, z. B. „als am Anfang“.</param>
public sealed record Summenbild(IReadOnlyList<TimeSpan> Zeiten, TimeSpan Ende, IReadOnlyList<Summenschicht> Schichten, string Titel, string Stand, string Zusatz)
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt, wie viel vom Rest bewiesen unvermeidbar ist, z. B. „19 % unvermeidbar“; leer, wenn nichts bewiesen ist.</summary>
    public string Unvermeidbar { get; init; } = string.Empty;

    /// <summary>Holt, was die letzte Minute gebracht hat, z. B. „letzte Minute: −8 %“; leer am Anfang und nach dem Ende.</summary>
    public string Zuletzt { get; init; } = string.Empty;

    /// <summary>Holt den späten Teil vergrößert, oder <c>null</c>, solange es nichts zu vergrößern gibt.</summary>
    public Feinbild? Fein { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob es die Vergrößerung gibt.</summary>
    public bool HatFein => Fein is not null;

    /// <summary>Holt, über wie viele Spalten die ganze Kurve geht: Ohne Vergrößerung gehört ihr der ganze Platz.</summary>
    public int Spalten => Fein is null ? 2 : 1;

    /// <summary>Holt die Werte, an denen die Skala beschriftet ist: der Anfang, dann runde Zahlen.</summary>
    public IReadOnlyList<double> Skala => Punkte is { } p
        ? [1, .. new double[] { 5_000_000, 2_000_000, 1_000_000, 500_000, 100_000, 10_000 }.Select(w => w / p).Where(w => w is < 0.7 and > 0.008).Aggregate(new List<double>(), Abstand), 0]
        : [1, 0.5, 0.1, 0.01, 0];

    /// <summary>Holt die Strafpunkte des ersten Plans, wenn die Kurve Punkte zeigt; <c>null</c> bei Prozent.</summary>
    public double? Punkte { get; init; }

    /// <summary>
    /// Wie hoch ein Wert steht (0 bis 1). Die Skala ist unten gedehnt (Wurzel): Gegen den Anfang ist der Rest winzig, und gerade dort sieht man,
    /// was noch offen ist (Peter, 29.12.2026: Bei so steilen Kurven wünscht man sich eine logarithmische Skala; die hätte keine Null).
    /// </summary>
    /// <param name="wert">Der Wert, 1 = Anfang.</param>
    /// <returns>Die Höhe.</returns>
    public static double Hoehe(double wert) => Math.Sqrt(Math.Max(0, wert));

    /// <summary>
    /// Wie hoch eine Grenze zwischen zwei Schichten steht. Gedehnt wird nur die Summe; darin sind die Schichten im richtigen Verhältnis geteilt.
    /// Sonst sähe die unterste viel größer aus als eine gleich schwere darüber (Peter, 29.12.2026).
    /// </summary>
    /// <param name="stand">Der Stand (Stelle in <see cref="Zeiten"/>).</param>
    /// <param name="bis">Die Summe der Schichten bis zu dieser Grenze.</param>
    /// <returns>Die Höhe.</returns>
    public double Grenze(int stand, double bis)
    {
        double ganz = Schichten.Sum(s => s.Werte[stand]);
        return ganz > 0 ? Hoehe(ganz) * bis / ganz : 0;
    }

    /// <summary>Die Beschriftung der Skala.</summary>
    /// <param name="wert">Der Wert, 1 = Anfang.</param>
    /// <returns>Prozent oder Strafpunkte.</returns>
    public string Beschriftung(double wert) => (wert, Punkte) switch
    {
        (0, _) => "0",
        (_, { } p) => (wert * p).ToString("N0", Deutsch),
        _ => string.Create(Deutsch, $"{100 * wert:0} %"),
    };

    /// <summary>Welche Schicht an einer Stelle liegt. Eine dünne daneben geht vor, sonst träfe man sie mit der Maus kaum.</summary>
    /// <param name="stand">Der Stand (Stelle in <see cref="Zeiten"/>).</param>
    /// <param name="hoehe">Die Höhe (<see cref="Hoehe"/>).</param>
    /// <param name="spielraum">So weit darf eine Schicht danebenliegen.</param>
    /// <returns>Ihre Nummer, oder −1.</returns>
    public int Schichtnummer(int stand, double hoehe, double spielraum)
    {
        int beste = -1;
        double duennste = double.MaxValue;
        double summe = 0;
        for (int i = 0; i < Schichten.Count; i++)
        {
            double unten = Grenze(stand, summe);
            summe += Schichten[i].Werte[stand];
            double dicke = Grenze(stand, summe) - unten;
            double rand = dicke < 2 * spielraum ? spielraum : 0;
            if (Schichten[i].Werte[stand] > 0 && hoehe >= unten - rand && hoehe <= unten + dicke + rand && dicke < duennste)
            {
                (beste, duennste) = (i, dicke);
            }
        }

        return beste;
    }

    /// <summary>Was beim Überfahren einer Schicht steht: das Ziel, seine Gruppe und wie viel es hier und jetzt ausmacht.</summary>
    /// <param name="schicht">Die Nummer der Schicht.</param>
    /// <param name="stand">Der Stand unter der Maus.</param>
    /// <returns>Der Text, mehrzeilig.</returns>
    public string Hinweis(int schicht, int stand)
    {
        Summenschicht s = Schichten[schicht];
        List<string> zeilen = [s.Name];
        if (s.Gruppe.Length > 0)
        {
            zeilen.Add(s.Gruppe);
        }

        if (stand < Zeiten.Count - 1)
        {
            zeilen.Add("hier: " + Anteil(s, stand));
        }

        zeilen.Add("jetzt: " + Anteil(s, Zeiten.Count - 1));
        return string.Join(Environment.NewLine, zeilen);
    }

    /// <summary>Nimmt einen Wert nur auf, wenn seine Schrift nicht in die vorige ragt.</summary>
    private static List<double> Abstand(List<double> bisher, double wert)
    {
        if (Hoehe(bisher.Count > 0 ? bisher[^1] : 1) - Hoehe(wert) > 0.12 && Hoehe(wert) > 0.08)
        {
            bisher.Add(wert);
        }

        return bisher;
    }

    private string Anteil(Summenschicht s, int stand)
    {
        double ganz = Schichten.Sum(x => x.Werte[stand]);
        return Punkte is { } p
            ? string.Create(Deutsch, $"{s.Werte[stand] * p:N0} von {ganz * p:N0} Strafpunkten")
            : string.Create(Deutsch, $"{100 * s.Werte[stand]:0.#} von {100 * ganz:0.#} %");
    }
}

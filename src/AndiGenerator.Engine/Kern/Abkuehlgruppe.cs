// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Einige Ketten, die gemeinsam abkühlen: Nach jedem Temperaturschritt verdoppeln sich gute Pläne, schlechte sterben aus. Mehrere Gruppen
/// bleiben unter sich, damit nicht alle bei demselben Plan landen.
/// </summary>
internal sealed class Abkuehlgruppe
{
    /// <summary>Temperatur am Anfang einer Runde von einem leeren Plan aus, in Tagen zu langer Pause.</summary>
    private const double Heiss = 7;

    /// <summary>Temperatur am Anfang einer Runde von den besten Plänen aus: Sie ändern sich noch, aber nicht mehr von Grund auf.</summary>
    private const double Warm = 4.5;

    /// <summary>Temperatur am Ende einer Runde; darunter wird kaum noch etwas besser.</summary>
    private const double Kalt = 2.5;

    /// <summary>
    /// So viel mehr wiegen Verstöße bei Pflicht und Wünschen von einem Plan aus, den nur der Löser findet: Er verlöre sie sonst wieder.
    /// </summary>
    private const double Streng = 5;

    /// <summary>Nach so vielen Runden ohne besseren Plan beginnt die Gruppe von vorn.</summary>
    private const int Geduld = 3;

    private readonly Random zufall;
    private readonly Loesung leer;
    private double heiss = Heiss;
    private double strenge = 1;
    private long wert = long.MaxValue;
    private int ohneErfolg;

    /// <summary>Initialisiert die Gruppe.</summary>
    /// <param name="ketten">Die Ketten mit leerem Plan.</param>
    /// <param name="startwert">Startwert der Zufallszahlen.</param>
    public Abkuehlgruppe(Abkuehlkette[] ketten, int startwert)
    {
        Ketten = ketten;
        zufall = new Random(startwert);
        leer = ketten[0].Bester.Kopie();
    }

    /// <summary>Holt die Ketten.</summary>
    public Abkuehlkette[] Ketten { get; }

    /// <summary>Holt die Temperatur des laufenden Schritts.</summary>
    public double Temperatur { get; private set; } = Heiss;

    /// <summary>Holt die Kette mit dem besten Plan.</summary>
    public Abkuehlkette Beste => Ketten.MinBy(k => k.BesterWert)!;

    /// <summary>Kühlt um einen Schritt ab und wählt aus.</summary>
    /// <param name="anteil">So viel der Runde ist vorbei (0 bis 1).</param>
    public void Abkuehlen(double anteil)
    {
        double vorher = Temperatur;
        Temperatur = heiss * Math.Pow(Kalt / heiss, anteil);
        Auslesen((1 / Temperatur) - (1 / vorher));
    }

    /// <summary>
    /// Beginnt die nächste Runde: vom besten bekannten Plan aus, wenn nur der Löser Pflicht und Wünsche so gut schafft; von den eigenen
    /// besten Plänen aus, solange das hilft; sonst von vorn.
    /// </summary>
    /// <param name="bester">Der beste bekannte Plan, auch vom Löser.</param>
    /// <param name="zurueck">Ob der Löser bei Pflicht und Wünschen besser war als alle Gruppen.</param>
    public void NeueRunde(Loesung bester, bool zurueck)
    {
        long jetzt = Beste.BesterWert;
        ohneErfolg = jetzt < wert ? 0 : ohneErfolg + 1;
        wert = jetzt;
        if (zurueck)
        {
            strenge = Streng;
        }

        bool vonVorn = !zurueck && ohneErfolg >= Geduld;
        heiss = vonVorn && strenge <= 1 ? Heiss : Warm;
        foreach (Abkuehlkette k in Ketten)
        {
            Loesung start = (zurueck, vonVorn, strenge <= 1) switch
            {
                (true, _, _) or (_, true, false) => bester,
                (_, true, true) => leer,
                _ => k.Bester.Kopie(),
            };
            if (zurueck || vonVorn)
            {
                k.BestenVergessen();
            }

            k.Strenge(strenge);
            k.Uebernehmen(start);
            if (zurueck || vonVorn)
            {
                k.BestenVergessen();
            }
        }

        if (zurueck || vonVorn)
        {
            ohneErfolg = 0;
            wert = long.MaxValue;
        }

        Temperatur = heiss;
    }

    /// <summary>
    /// Jede Kette bekommt im Mittel so viele Nachkommen, wie ihr Plan bei der neuen Temperatur wahrscheinlicher ist als der Schnitt;
    /// überzählige ersetzen die ohne Nachkommen.
    /// </summary>
    private void Auslesen(double kaelter)
    {
        int kleinster = Ketten.Min(k => k.Wert);
        double[] anteile = [.. Ketten.Select(k => Math.Exp((kleinster - k.Wert) * kaelter))];
        double je = anteile.Sum() / Ketten.Length;
        double zeiger = zufall.NextDouble() * je;
        int[] nachkommen = new int[Ketten.Length];
        double summe = 0;
        for (int i = 0; i < Ketten.Length; i++)
        {
            summe += anteile[i];
            while (zeiger < summe)
            {
                nachkommen[i]++;
                zeiger += je;
            }
        }

        int[] ohne = [.. Enumerable.Range(0, Ketten.Length).Where(i => nachkommen[i] == 0)];
        int[] doppelt = [.. Enumerable.Range(0, Ketten.Length).SelectMany(i => Enumerable.Repeat(i, Math.Max(0, nachkommen[i] - 1)))];
        foreach ((int ziel, int quelle) in ohne.Zip(doppelt))
        {
            Ketten[ziel].Uebernehmen(Ketten[quelle]);
        }
    }
}

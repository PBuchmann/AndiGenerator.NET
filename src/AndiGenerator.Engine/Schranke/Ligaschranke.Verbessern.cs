// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Der Feinschliff mit CP-SAT in Ausschnitten und mit mehreren Startpunkten (Peter, 23.12.2026: „mehrere Startpunkte“, „mit genetischem
/// Algorithmus kombinieren“). Am ganzen Modell blieb CP-SAT je nach Lauf nach einer halben Minute an ganz verschiedenen Stellen stehen.
/// </summary>
public sealed partial class Ligaschranke
{
    /// <summary>So viele Fäden rechnen an einem Ausschnitt.</summary>
    private const int FaedenJeAusschnitt = 2;

    /// <summary>So lange rechnet ein Ausschnitt höchstens.</summary>
    private static readonly TimeSpan JeAusschnitt = TimeSpan.FromSeconds(8);

    /// <summary>So lange rechnet eine Kreuzung höchstens.</summary>
    private static readonly TimeSpan JeKreuzung = TimeSpan.FromSeconds(12);

    /// <summary>Ohne besseren Plan so lange, und ein Lauf am ganzen Modell endet.</summary>
    private static readonly TimeSpan Stockt = TimeSpan.FromSeconds(25);

    /// <summary>Ohne besseren Plan so lange, und die Ausschnitte bekommen einen neuen Startpunkt.</summary>
    private static readonly TimeSpan NeuerStart = TimeSpan.FromSeconds(50);

    /// <summary>Je Ansetzungsspalte ihre Zeile zum Festhalten (0 bis 1 = frei); beim ersten Verbessern angelegt.</summary>
    private Dictionary<int, int>? halteZeilen;

    /// <summary>
    /// Der ähnlichste Plan, der hält, was im Modell feststeht (Pflicht, Wünsche und die Gruppen davor): so wenige andere Ansetzungen wie
    /// möglich (Peter, 23.12.2026). So wird ein Plan zum Startpunkt, der bei C gut ist, aber Pflicht oder Wünsche verletzt.
    /// </summary>
    /// <param name="plan">Der Plan.</param>
    /// <param name="ziel">Das Ziel, dessen Hilfsspalten der Plan braucht.</param>
    /// <param name="loeser">Der Löser.</param>
    /// <returns>Der Plan mit allen Hilfsspalten, oder <c>null</c>, wenn in der Zeit keiner gefunden ist.</returns>
    private double[]? Reparieren(IReadOnlyList<Spiel> plan, List<(int Spalte, double Faktor)> ziel, ISchrankenloeser loeser)
    {
        double[] x = Abbilden(plan, out _);
        List<(int Spalte, double Faktor)> geaendert = [.. termine.Where(e => x[e.Spalte] < 0.5).Select(e => (e.Spalte, 1.0))];
        double[]? nah = Minimieren(modell.Kopie(), geaendert, loeser, Stockt, aufhoeren: aufhoeren, ohneWarten: true).Werte;
        return nah is null ? null : MitHilfsspalten(nah, ziel, loeser, Stockt, ohneWarten: true);
    }

    /// <summary>
    /// Senkt ein Ziel vom Startplan aus: zuerst am ganzen Modell, bis es stockt, dann abwechselnd immer neue Ausschnitte (einige Spiele
    /// frei, die übrigen fest). Stockt auch das, kommt ein zweiter Plan dazu – der der Generierung oder ein neuer Lauf vom Startplan aus –
    /// und wird mit dem besten gekreuzt: Was in beiden gleich ist, bleibt fest, der Rest wird neu gelöst.
    /// </summary>
    /// <param name="ziel">Das Ziel.</param>
    /// <param name="loeser">Der Löser.</param>
    /// <param name="start">Der Startplan mit allen Hilfsspalten.</param>
    /// <param name="regel">Mindest- und Höchstzeit; Ende nach dem Stillstand.</param>
    /// <param name="anderer">Holt einen Plan der Generierung mit allen Hilfsspalten, oder <c>null</c>.</param>
    /// <param name="melden">Bekommt jeden besseren Plan.</param>
    /// <returns>Der beste Plan.</returns>
    private double[] Verbessern(List<(int Spalte, double Faktor)> ziel, ISchrankenloeser loeser, double[] start, Laufzeitregel regel, Func<double[]?> anderer, Action<double[]>? melden)
    {
        var uhr = Stopwatch.StartNew();
        TimeSpan zuletzt = TimeSpan.Zero;
        var sperre = new Lock();
        double[] bester = start;
        double wert = Wert(ziel, start);
        if (halteZeilen is null)
        {
            halteZeilen = [];
            foreach (int spalte in termine.Select(e => e.Spalte).Concat(ohneTermin.Select(u => u.Spalte)))
            {
                halteZeilen[spalte] = modell.Zeilen;
                modell.Zeile([spalte], 0, 1);
            }
        }

        // Am ganzen Modell; ist der beste Wert bewiesen, gibt es nichts mehr zu tun.
        if (Loesen(modell, loeser, start, Rest(), Stockt).Bewiesen)
        {
            return bester;
        }

        (int Spalte, int Gruppe, int Heim, int Gast, int Tag)[] ansetzungen = [
            .. termine.Select(e => (e.Spalte, Gruppe(e.Spiel), d.SpielHeim[e.Spiel], d.SpielGast[e.Spiel], d.WunschTag[e.Wunsch])),
            .. ohneTermin.Select(u => (u.Spalte, Gruppe(u.Spiel), d.SpielHeim[u.Spiel], d.SpielGast[u.Spiel], 0)),
        ];
        int spiele = ansetzungen.Select(a => a.Gruppe).Distinct().Count();
        var zufall = new Random(spiele);

        // Viele kleine Ausschnitte nebeneinander bringen mehr als einer mit allen Fäden (25.12.2026): In Klassen mit vielen Koppeln stand
        // der Plan sonst minutenlang still.
        int nebeneinander = Suchversuch.Loeser ? Math.Max(1, loeser.Faeden / FaedenJeAusschnitt) : 1;
        ISchrankenloeser kleiner = nebeneinander > 1 ? loeser.MitFaeden(FaedenJeAusschnitt) : loeser;
        (Ganzzahlmodell Modell, Random Zufall)[] arbeiter = [(modell, zufall), .. Enumerable.Range(1, nebeneinander - 1).Select(i => (modell.Kopie(), new Random(spiele + (i * 7919))))];
        int[] freie = [.. arbeiter.Select(_ => spiele / 2)];
        TimeSpan ausschnitteSeit = uhr.Elapsed;
        bool generierung = true;
        while (!Fertig())
        {
            if (uhr.Elapsed - Spaeter(zuletzt, ausschnitteSeit) < NeuerStart)
            {
                System.Threading.Tasks.Parallel.For(0, nebeneinander, new ParallelOptions { MaxDegreeOfParallelism = nebeneinander }, Ausschnitte);
                continue;
            }

            Festhalten(modell, bester, null);
            double[]? zweiter = generierung ? anderer() : null;
            generierung = !generierung;
            if (zweiter is not null)
            {
                // Von dort aus besser werden, bevor gekreuzt wird; ist es der beste Plan selbst, hilft nur ein neuer Startpunkt.
                zweiter = Verschieden(zweiter).Count == 0 ? null : Loesen(modell, loeser, zweiter, Kuerzer(Stockt), null).Werte ?? zweiter;
            }

            zweiter ??= Loesen(modell, loeser, start, Kuerzer(Stockt), null).Werte;
            if (zweiter is not null && !Fertig())
            {
                HashSet<int> verschieden = Verschieden(zweiter);
                if (verschieden.Count > 0)
                {
                    Festhalten(modell, bester, verschieden);
                    Loesen(modell, loeser, bester, Kuerzer(JeKreuzung), null);
                }
            }

            ausschnitteSeit = uhr.Elapsed;
        }

        Festhalten(modell, bester, null);
        return bester;

        // Löst immer neue Ausschnitte auf einem eigenen Modell, bis der Plan zu lange gleich bleibt.
        void Ausschnitte(int nummer)
        {
            (Ganzzahlmodell eigenes, Random eigener) = arbeiter[nummer];
            while (!Fertig() && uhr.Elapsed - Spaeter(zuletzt, ausschnitteSeit) < NeuerStart)
            {
                double[] von;
                lock (sperre)
                {
                    von = bester;
                }

                Festhalten(eigenes, von, Ausschnitt(von, freie[nummer], eigener));
                TimeSpan vorher = uhr.Elapsed;
                bool bewiesen = Loesen(eigenes, kleiner, von, Kuerzer(JeAusschnitt), null).Bewiesen;

                // So groß, dass ein Ausschnitt gerade noch ganz gelöst wird: Kleinere bringen kaum etwas.
                int schritt = (bewiesen, uhr.Elapsed - vorher < JeAusschnitt / 8) switch
                {
                    (true, true) => 3,
                    (true, false) => 1,
                    _ => -2,
                };
                freie[nummer] = Math.Clamp(freie[nummer] + schritt, Math.Max(2, spiele / 6), Math.Max(2, spiele * 3 / 4));
            }
        }

        HashSet<int> Verschieden(double[] plan) => [.. ansetzungen.Where(a => bester[a.Spalte] > 0.5 != plan[a.Spalte] > 0.5).Select(a => a.Gruppe)];

        TimeSpan Rest() => regel.Hoechstens > uhr.Elapsed ? regel.Hoechstens - uhr.Elapsed : TimeSpan.Zero;

        TimeSpan Kuerzer(TimeSpan zeit) => zeit < Rest() ? zeit : Rest();

        static TimeSpan Spaeter(TimeSpan a, TimeSpan b) => a > b ? a : b;

        bool Fertig() => wert < 0.5 || aufhoeren?.Invoke() == true || Rest() < TimeSpan.FromSeconds(1)
            || (uhr.Elapsed >= regel.Mindestens && uhr.Elapsed - zuletzt >= regel.Stillstand);

        // Löst das Modell, wie es gerade festgehalten ist; ein besserer Plan gilt und wird gemeldet.
        (double[]? Werte, bool Bewiesen) Loesen(Ganzzahlmodell welches, ISchrankenloeser womit, double[] von, TimeSpan hoechstens, TimeSpan? stillstand)
        {
            Laufzeitregel? grenze = stillstand is { } s ? new Laufzeitregel(TimeSpan.FromSeconds(5), hoechstens, s) : null;
            (int schranke, int? gefunden, double[]? werte, _) = Minimieren(welches, ziel, womit, hoechstens, von, aufhoeren, grenze, Uebernehmen, ohneWarten: true);
            if (werte is not null)
            {
                Uebernehmen(werte);
            }

            return (werte, gefunden is int g && schranke >= g);
        }

        void Uebernehmen(double[] werte)
        {
            lock (sperre)
            {
                double neu = Wert(ziel, werte);
                if (neu < wert - 0.5)
                {
                    wert = neu;
                    bester = werte;
                    zuletzt = uhr.Elapsed;
                    melden?.Invoke(werte);
                }
                else if (neu < wert + 0.5)
                {
                    // Gleich gut, aber anders: von dort aus geht es oft weiter.
                    bester = werte;
                }
            }
        }

        // Hält alle Spiele des Plans fest außer den freien (null: alle frei).
        void Festhalten(Ganzzahlmodell welches, double[] plan, HashSet<int>? freie)
        {
            foreach ((int spalte, int gruppe, _, _, _) in ansetzungen)
            {
                bool fest = freie is not null && !freie.Contains(gruppe) && plan[spalte] > 0.5;
                welches.ZeileGrenzen(halteZeilen[spalte], fest ? 1 : 0, 1);
            }
        }

        // Die freien Spiele: die von einigen Mannschaften, die eines Zeitraums oder ganz zufällige.
        HashSet<int> Ausschnitt(double[] von, int anzahl, Random wuerfel)
        {
            (int Spalte, int Gruppe, int Heim, int Gast, int Tag)[] plan = [.. ansetzungen.Where(a => von[a.Spalte] > 0.5).OrderBy(_ => wuerfel.Next())];
            int art = wuerfel.Next(3);
            if (art == 0)
            {
                int[] rang = [.. Enumerable.Range(0, d.N).OrderBy(_ => wuerfel.Next())];
                plan = [.. plan.OrderBy(a => Math.Min(rang[a.Heim], rang[a.Gast]))];
            }
            else if (art == 1)
            {
                int mitte = plan[0].Tag;
                plan = [.. plan.OrderBy(a => Math.Abs(a.Tag - mitte))];
            }

            return [.. plan.Select(a => a.Gruppe).Take(anzahl)];
        }
    }
}

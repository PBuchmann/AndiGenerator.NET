// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Grenzen statt Verschieben in schweren Klassen (Peter, 15.12.2026): 3-Tage-Abstand und 2 Spiele pro Woche sollen so gut wie
/// möglich werden, aber nicht um jeden Preis. In Klassen mit der Wechselregel im Fenster (viele Koppeltermine) setzt das Programm
/// beim Rechnen Schritt für Schritt eine Grenze (je die Hälfte der jetzigen Verstöße, z. B. 18 → 9 → 4 → 2 → 1 → 0). Ein Schritt
/// bleibt, wenn die Pflicht nicht schlechter wird und die Wünsche höchstens um die <see cref="Wunschtoleranz"/> steigen (gemessen
/// am Plan vor dem ersten Schritt); sonst gilt wieder die letzte gute Grenze, und der Versuch endet.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>So lange bekommt ein Schritt höchstens, bevor er bewertet wird.</summary>
    private static readonly TimeSpan GrenzschrittDauer = TimeSpan.FromSeconds(40);

    /// <summary>So lange rechnet ein Schritt mindestens, bevor er vorzeitig gelten darf.</summary>
    private static readonly TimeSpan GrenzschrittMindestens = TimeSpan.FromSeconds(10);

    private (int A, int B)? grenzbezug;
    private Dictionary<Kostenkriterium, int>? grenzVersuch;
    private Dictionary<Kostenkriterium, int> grenzGut = [];
    private TimeSpan grenzschrittSeit;
    private bool grenzversuchFertig;

    /// <summary>Wie viel mehr Wunschverstöße ein „kleiner Nachteil“ ist (Peter, 15.12.2026): 10 %, mindestens 2.</summary>
    /// <param name="wuensche">Die Wunschverstöße vorher.</param>
    /// <returns>Die erlaubte Zunahme.</returns>
    internal static int Wunschtoleranz(int wuensche) => Math.Max(2, (int)Math.Ceiling(wuensche * 0.1));

    /// <summary>Der nächste Grenzwert: die Hälfte (abgerundet), 0 bleibt 0.</summary>
    /// <param name="jetzt">Die Verstöße jetzt.</param>
    /// <returns>Die Grenze des nächsten Schritts.</returns>
    internal static int NaechsteGrenze(int jetzt) => jetzt / 2;

    private static string Beschreiben(IReadOnlyDictionary<Kostenkriterium, int> grenzen) =>
        string.Join(" und ", grenzen.Select(e => string.Create(Deutsch, $"„{Planqualitaet.Name(e.Key)}“ höchstens {e.Value}")));

    /// <summary>Vergisst den Versuch (neue Rechnung oder Eingriff des Klassenleiters).</summary>
    /// <param name="beenden"><c>true</c>: für diese Rechnung keine weiteren Schritte.</param>
    private void GrenzversuchVergessen(bool beenden)
    {
        // Selbst gesetzte Grenzen gelten nur für diese Rechnung.
        foreach (Kostenkriterium k in grenzGut.Keys.Concat(grenzVersuch?.Keys ?? Enumerable.Empty<Kostenkriterium>()).Distinct().ToList())
        {
            eigeneGrenzen = Kriteriengrenzen.Mit(eigeneGrenzen, k, null);
        }

        grenzbezug = null;
        grenzVersuch = null;
        grenzGut = [];
        grenzversuchFertig = beenden;
    }

    /// <summary>Beim Rechnen (jede Sekunde): den Grenzversuch einen Schritt weiterführen.</summary>
    private void GrenzversuchSchritt(Plansitzung s, Suchstand st)
    {
        if (grenzversuchFertig || st.Phase == 0 || st.Pausiert || Seite != Normalseite.Planung || suche is null || saisonAnzahlen.Count == 0)
        {
            return;
        }

        if (Wechselregeln.Wirksam(s.Staffel) == Wechselregel.Streng)
        {
            grenzversuchFertig = true;
            return;
        }

        static int Summe(IEnumerable<Kostenkriterium> ks, IReadOnlyDictionary<Kostenkriterium, int> w) => ks.Sum(j => w.GetValueOrDefault(j));
        int aJetzt = Summe(basisEinteilung.A, saisonAnzahlen) + saisonHarte;
        int bJetzt = Summe(basisEinteilung.B, saisonAnzahlen);
        if (grenzVersuch is not { } versuch)
        {
            // Nur Kann-Kriterien ohne eigene Grenze des Klassenleiters.
            Kostenkriterium[] kriterien = [.. Variantensuche.Hochstufbar.Where(k => basisEinteilung.StufeVon(k) == Stufe.C && (!eigeneGrenzen.ContainsKey(k) || grenzGut.ContainsKey(k)))];
            var neu = kriterien.Where(k => saisonAnzahlen.GetValueOrDefault(k) > 0).ToDictionary(k => k, k => NaechsteGrenze(saisonAnzahlen.GetValueOrDefault(k)));
            if (neu.Count == 0 || st.Gesamt - st.Zeit < GrenzschrittDauer)
            {
                grenzversuchFertig = true;
                return;
            }

            grenzbezug ??= (aJetzt, bJetzt);
            grenzVersuch = neu;
            grenzschrittSeit = st.Zeit;
            GrenzenSetzenSelbst(neu);
            VerschiebeMeldung = $"Das Programm versucht {Beschreiben(neu)} – Pflicht soll nicht schlechter werden, Wünsche höchstens um {Wunschtoleranz(grenzbezug.Value.B)} mehr.";
            return;
        }

        TimeSpan seit = st.Zeit - grenzschrittSeit;
        (int aBezug, int bBezug) = grenzbezug!.Value;
        bool erreicht = versuch.All(e => saisonAnzahlen.GetValueOrDefault(e.Key) <= e.Value);
        bool gut = erreicht && aJetzt <= aBezug && bJetzt <= bBezug + Wunschtoleranz(bBezug);
        if (gut && seit >= GrenzschrittMindestens)
        {
            grenzGut = versuch;
            grenzVersuch = null;
            VerschiebeMeldung = string.Create(Deutsch, $"Geschafft: {Beschreiben(versuch)}, Wünsche {bBezug} → {bJetzt}.");
            return;
        }

        if (seit >= GrenzschrittDauer)
        {
            GrenzenSetzenSelbst(grenzGut);
            grenzVersuch = null;
            grenzversuchFertig = true;
            VerschiebeMeldung = grenzGut.Count > 0
                ? $"{Beschreiben(versuch)} ging nicht ohne zu großen Nachteil – es bleibt bei {Beschreiben(grenzGut)}."
                : $"{Beschreiben(versuch)} ging nicht ohne zu großen Nachteil – das Programm lässt es, wie es ist.";
        }
    }

    /// <summary>Setzt die Grenzen des Versuchs für die laufende Suche (die übrigen Grenzen bleiben).</summary>
    private void GrenzenSetzenSelbst(IReadOnlyDictionary<Kostenkriterium, int> grenzen)
    {
        IReadOnlyDictionary<Kostenkriterium, int> neu = eigeneGrenzen;
        foreach (Kostenkriterium k in Variantensuche.Hochstufbar)
        {
            if (grenzen.TryGetValue(k, out int g))
            {
                neu = Kriteriengrenzen.Mit(neu, k, g);
            }
            else if (grenzVersuch?.ContainsKey(k) == true || grenzGut.ContainsKey(k))
            {
                neu = Kriteriengrenzen.Mit(neu, k, null);
            }
        }

        if (Kriteriengrenzen.Text(neu) == Kriteriengrenzen.Text(eigeneGrenzen))
        {
            return;
        }

        eigeneGrenzen = neu;
        OnPropertyChanged(nameof(Grenzen));
        if (suche is { } laufend)
        {
            einteilungsauftrag = einteilungsauftrag.ContinueWith(_ => laufend.GrenzenAendern(neu), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }
}

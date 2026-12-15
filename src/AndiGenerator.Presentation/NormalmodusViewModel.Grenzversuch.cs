// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Grenzen statt Verschieben in schweren Klassen (Peter, 15.12.2026): Beim Rechnen führt der normale Modus jede Sekunde den
/// <see cref="Application.Grenzversuch"/> weiter – in Klassen mit der Wechselregel im Fenster, für 3-Tage-Abstand und 2 Spiele pro
/// Woche ohne eigene Grenze des Klassenleiters. Die Grenzen des Versuchs gelten nur für diese Rechnung.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private Grenzversuch? grenzversuch;
    private bool grenzversuchFertig;

    /// <summary>Holt oder setzt die Einstellungen des Grenzversuchs (Tests).</summary>
    public Grenzeinstellungen Grenzeinstellungen { get; set; } = Grenzeinstellungen.Standard;

    /// <summary>Vergisst den Versuch (neue Rechnung oder Eingriff des Klassenleiters).</summary>
    /// <param name="beenden"><c>true</c>: für diese Rechnung keine weiteren Schritte.</param>
    private void GrenzversuchVergessen(bool beenden)
    {
        // Selbst gesetzte Grenzen gelten nur für diese Rechnung.
        foreach (Kostenkriterium k in grenzversuch?.Grenzen.Keys.ToList() ?? [])
        {
            eigeneGrenzen = Kriteriengrenzen.Mit(eigeneGrenzen, k, null);
        }

        grenzversuch = null;
        grenzversuchFertig = beenden;
    }

    /// <summary>Beim Rechnen (jede Sekunde): den Grenzversuch einen Schritt weiterführen.</summary>
    private void GrenzversuchSchritt(Plansitzung s, Suchstand st)
    {
        if (grenzversuchFertig || st.Phase == 0 || st.Pausiert || Seite != Normalseite.Planung || suche is null || saisonAnzahlen.Count == 0 || saisonPlan is null)
        {
            return;
        }

        if (Wechselregeln.Wirksam(s.Staffel) == Wechselregel.Streng)
        {
            grenzversuchFertig = true;
            return;
        }

        grenzversuch ??= new Grenzversuch(Grenzeinstellungen);
        static int Summe(IEnumerable<Kostenkriterium> ks, IReadOnlyDictionary<Kostenkriterium, int> w) => ks.Sum(j => w.GetValueOrDefault(j));
        int aJetzt = Summe(basisEinteilung.A, saisonAnzahlen) + saisonHarte;
        int bJetzt = Summe(basisEinteilung.B, saisonAnzahlen);

        // Nur Kann-Kriterien ohne eigene Grenze des Klassenleiters.
        Kostenkriterium[] kandidaten = [.. Variantensuche.Hochstufbar.Where(k => basisEinteilung.StufeVon(k) == Stufe.C && (!eigeneGrenzen.ContainsKey(k) || grenzversuch.Grenzen.ContainsKey(k)))];
        IReadOnlyDictionary<Kostenkriterium, int> vorher = grenzversuch.Grenzen;
        Grenzschritt? schritt = grenzversuch.Weiter(st.Zeit, st.Gesamt - st.Zeit, aJetzt, bJetzt, saisonAnzahlen, saisonPlan, kandidaten);
        if (grenzversuch.Fertig)
        {
            grenzversuchFertig = true;
        }

        if (schritt is null)
        {
            return;
        }

        GrenzenSetzenSelbst(vorher, schritt.Grenzen);
        if (schritt.Zurueck is { } zurueck && suche is { } laufend)
        {
            // Vom Plan des letzten guten Stands aus weiterrechnen (Highs11: sonst blieb die Suche beim schlechteren Plan).
            einteilungsauftrag = einteilungsauftrag.ContinueWith(_ => laufend.PlanEinspielen(zurueck, "Grenzversuch: zurück zum Plan davor"), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        VerschiebeMeldung = schritt.Meldung;
    }

    /// <summary>Ersetzt die Grenzen des Versuchs für die laufende Suche (die übrigen Grenzen bleiben).</summary>
    private void GrenzenSetzenSelbst(IReadOnlyDictionary<Kostenkriterium, int> alt, IReadOnlyDictionary<Kostenkriterium, int> grenzen)
    {
        IReadOnlyDictionary<Kostenkriterium, int> neu = eigeneGrenzen;
        foreach (Kostenkriterium k in alt.Keys.Except(grenzen.Keys))
        {
            neu = Kriteriengrenzen.Mit(neu, k, null);
        }

        foreach ((Kostenkriterium k, int g) in grenzen)
        {
            neu = Kriteriengrenzen.Mit(neu, k, g);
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

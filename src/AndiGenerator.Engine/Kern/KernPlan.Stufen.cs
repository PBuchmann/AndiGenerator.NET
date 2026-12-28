// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>Bewertung nach Kriterien und Stufen für den Automodus (MIGRATIONSPLAN Abschnitt 11).</summary>
internal sealed partial class KernPlan
{
    /// <summary>
    /// Bewertet den aktuellen Stand je Kriterium (Anzahl der Verstöße und Kosten) und fasst nach Stufen zusammen; danach
    /// stehen in <see cref="StufenAnzahl"/> die Verstöße je Mannschaft (wie <see cref="KostenAnzahl"/>, dazu die Pausen der
    /// Spielverteilung; bei Heimkoppel nur „unbedingt“, „wenn möglich“ steht in <see cref="KoppelWeich"/>).
    /// </summary>
    /// <param name="stufen">Stufe je Kriterium (Index = <see cref="Kostenkriterium"/>).</param>
    /// <param name="anzahl">Wird gefüllt: Verstöße je Kriterium.</param>
    /// <param name="kosten">Wird gefüllt: Kosten je Kriterium.</param>
    /// <returns>Harte Fehler, Verstöße A, B und C, Kosten der Stufe C.</returns>
    public Stufenwert StufenBewerten(Stufe[] stufen, double[] anzahl, double[] kosten)
    {
        Sortieren();
        Kosten();
        double hart = FehlterminKosten() + SpielfreieTageKosten() + NichtErlaubteKosten();
        int harte = (int)Math.Round(hart / (10.0 * RefPlan.MaxKostenOhneHartenFehler));
        Array.Clear(anzahl);
        Array.Clear(kosten);
        Berechnungsoptionen optionen = D.Optionen;
        Zusatzverstoesse zusatz = ZusatzZaehlen(meldungen: false);
        Array.Copy(KostenAnzahl, StufenAnzahl, KostenAnzahl.Length);
        for (int t = 0; t < D.N; t++)
        {
            StufenAnzahl[(t * KernDefinition.AnzahlArten) + (int)MannschaftsKostenart.Spielverteilung] = zusatz.Spielverteilung[t];

            // Heimkoppel zählt nur „unbedingt“; „wenn möglich“ ist ein eigenes Kriterium (Peter, 12.11.2026).
            StufenAnzahl[(t * KernDefinition.AnzahlArten) + (int)MannschaftsKostenart.Heimkoppel] = KoppelHart[t];

            // Abstand H/A: Gegner außerhalb des Solls (Peter, 28.11.2026).
            StufenAnzahl[(t * KernDefinition.AnzahlArten) + (int)MannschaftsKostenart.AbstandHeimAuswaerts] = zusatz.HinRueckAusserhalb![t];

            // Der Wechsel im Fenster ersetzt den Wechsel H/A (Peter, 30.11. und 01.12.2026), mit seinem Gewicht.
            StufenAnzahl[(t * KernDefinition.AnzahlArten) + (int)MannschaftsKostenart.WechselHeimAuswaerts] = 0;
            bool wechsel = optionen.Fuer(MannschaftsKostenart.WechselHeimAuswaerts) != Gewichtung.NichtBeruecksichtigen;
            WechselFensterJe[t] = wechsel ? zusatz.WechselFenster![t] : 0;
            WechselSerieJe[t] = wechsel ? zusatz.WechselSerie![t] : 0;

            // Sperrtermine von Mannschaften mit vielen zählen als eigenes Kriterium (Peter, 15.12.2026).
            int sperr = (t * KernDefinition.AnzahlArten) + (int)MannschaftsKostenart.Sperrtermine;
            SperrVieleJe[t] = D.VieleSperrtermine[t] && optionen.Fuer(MannschaftsKostenart.Sperrtermine) != Gewichtung.NichtBeruecksichtigen ? Math.Max(0, StufenAnzahl[sperr]) : 0;
            if (D.VieleSperrtermine[t])
            {
                StufenAnzahl[sperr] = 0;
            }
        }

        foreach (MannschaftsKostenart art in Enum.GetValues<MannschaftsKostenart>())
        {
            if (optionen.Fuer(art) == Gewichtung.NichtBeruecksichtigen || art == MannschaftsKostenart.WechselHeimAuswaerts)
            {
                continue;
            }

            for (int t = 0; t < D.N; t++)
            {
                int k = (t * KernDefinition.AnzahlArten) + (int)art;
                anzahl[(int)art] += Math.Max(0, StufenAnzahl[k]);
                bool viele = art == MannschaftsKostenart.Sperrtermine && D.VieleSperrtermine[t];
                kosten[viele ? (int)Kostenkriterium.SperrtermineViele : (int)art] += KostenWert[k];
            }
        }

        if (optionen.VereinsinterneSpieleAmAnfang != Gewichtung.NichtBeruecksichtigen)
        {
            double vereinsintern = VereinsinterneSpieleAmAnfangKosten();
            kosten[(int)Kostenkriterium.VereinsinterneSpieleAmAnfang] = vereinsintern;
            anzahl[(int)Kostenkriterium.VereinsinterneSpieleAmAnfang] = vereinsintern > 0 ? TeamsNichtAmAnfang() : 0;
        }

        if (optionen.Spieltag != Gewichtung.NichtBeruecksichtigen || optionen.SpieltagUeberlappung != Gewichtung.NichtBeruecksichtigen)
        {
            RefPlan.Spieltagskosten s = SpieltagsKosten();
            kosten[(int)Kostenkriterium.Spieltaglaenge] = s.Breite;
            kosten[(int)Kostenkriterium.Spieltagueberlappung] = s.Ueberlappung;
            kosten[(int)Kostenkriterium.LetzterSpieltagLaenge] = s.LetzteBreite;
            kosten[(int)Kostenkriterium.LetzterSpieltagUeberlappung] = s.LetzteUeberlappung;
            anzahl[(int)Kostenkriterium.Spieltaglaenge] = s.Breite > 0 ? zusatz.SpieltageLaenge : 0;
            anzahl[(int)Kostenkriterium.Spieltagueberlappung] = s.Ueberlappung > 0 ? zusatz.SpieltageUeberlappung : 0;
            anzahl[(int)Kostenkriterium.LetzterSpieltagLaenge] = s.LetzteBreite > 0 ? zusatz.LetzterLaenge : 0;
            anzahl[(int)Kostenkriterium.LetzterSpieltagUeberlappung] = s.LetzteUeberlappung > 0 ? zusatz.LetzterUeberlappung : 0;
        }

        if (D.WieMeinl)
        {
            anzahl[(int)Kostenkriterium.LetzterSpieltagLaenge] = zusatz.LetzterLaenge;
        }

        if (optionen.Fuer(MannschaftsKostenart.Heimkoppel) != Gewichtung.NichtBeruecksichtigen)
        {
            anzahl[(int)Kostenkriterium.HeimkoppelWennMoeglich] = KoppelWeich.Sum();
        }

        anzahl[(int)Kostenkriterium.SperrtermineViele] = SperrVieleJe.Sum();

        // Die Kosten des ersetzten Wechsels H/A trägt der Wechsel im Fenster (wie Stufeneinteilung.Anzahlen).
        anzahl[(int)Kostenkriterium.WechselFenster] = WechselFensterJe.Sum();
        anzahl[(int)Kostenkriterium.WechselSerie] = WechselSerieJe.Sum();
        if (optionen.Fuer(MannschaftsKostenart.WechselHeimAuswaerts) != Gewichtung.NichtBeruecksichtigen)
        {
            double wechselKosten = 0;
            for (int t = 0; t < D.N; t++)
            {
                wechselKosten += KostenWert[(t * KernDefinition.AnzahlArten) + (int)MannschaftsKostenart.WechselHeimAuswaerts];
            }

            Stufeneinteilung.WechselkostenTeilen(wechselKosten, anzahl, kosten);
        }

        double[] jeStufe = new double[3];
        double kostenC = 0;
        int? fehlendeTage = D.Meinl == Meinlwerte.Mindestabstand ? Enumerable.Range(0, D.N).Sum(DichteTage) : null;
        for (int k = 0; k < stufen.Length; k++)
        {
            double zahl = Meinlwertung.EngeSpiele(stufen[k], (Kostenkriterium)k, D.Meinl, anzahl[k], fehlendeTage);
            jeStufe[(int)stufen[k]] += Stufeneinteilung.ImVergleich(stufen[k], (Kostenkriterium)k, zahl, D.Meinl, D.Feinpunkte[k]);
            if (stufen[k] == Stufe.C)
            {
                kostenC += kosten[k];
            }
        }

        return new Stufenwert(harte, (int)jeStufe[0], (int)jeStufe[1], 0, (int)jeStufe[2], kostenC);
    }
}

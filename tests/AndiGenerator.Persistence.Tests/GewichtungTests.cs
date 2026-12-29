// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Persistence.Tests;

public class GewichtungTests
{
    [Fact]
    public void Kostenart_zaehlt_oder_zaehlt_nicht()
    {
        Berechnungsoptionen ohne = Berechnungsoptionen.Standard.MitKostenart(MannschaftsKostenart.Sperrtermine, zaehlt: false);

        Assert.Equal(Gewichtung.NichtBeruecksichtigen, ohne.Fuer(MannschaftsKostenart.Sperrtermine));
        Assert.Equal(Berechnungsoptionen.AnzahlKostenarten - 1, ohne.JeKostenart.Count(g => g == Gewichtung.Normal));
        Assert.All(Berechnungsoptionen.Standard.JeKostenart, g => Assert.Equal(Gewichtung.Normal, g));
        Assert.Equal(Gewichtung.Normal, ohne.MitKostenart(MannschaftsKostenart.Sperrtermine, zaehlt: true).Fuer(MannschaftsKostenart.Sperrtermine));
    }

    [Fact]
    public void Ohne_Gewichtungen_bleibt_nur_was_nicht_zaehlen_soll()
    {
        Gewichtung[] je = [.. Berechnungsoptionen.Standard.JeKostenart];
        je[(int)MannschaftsKostenart.Sperrtermine] = Gewichtung.ExtremHoch;
        je[(int)MannschaftsKostenart.ParalleleSpiele] = Gewichtung.NichtBeruecksichtigen;
        Berechnungsoptionen alt = Berechnungsoptionen.Standard with
        {
            Spieltag = Gewichtung.SehrHoch,
            JeKostenart = je,
            Mannschaften = [new("4711", Gewichtung.Hoch, Berechnungsoptionen.Standard.JeKostenart)],
            Doppelrunde = true,
        };

        Berechnungsoptionen neu = alt.OhneGewichtungen();

        Assert.Equal((Gewichtung.Normal, Gewichtung.Normal, Gewichtung.NichtBeruecksichtigen), (neu.Spieltag, neu.Fuer(MannschaftsKostenart.Sperrtermine), neu.Fuer(MannschaftsKostenart.ParalleleSpiele)));
        Assert.Empty(neu.Mannschaften);
        Assert.True(neu.Doppelrunde);
    }

    /// <summary>
    /// Kriterien, die im Original nur Kosten haben, bekommen eine Anzahl (Pausen, zu lange bzw. überlappende Spieltage) – nur,
    /// wenn sie Kosten haben – und zählen bei den C-Verstößen mit.
    /// </summary>
    [Fact]
    public void Spielverteilung_und_Spieltage_bekommen_eine_Anzahl()
    {
        var zellen = Enumerable.Repeat(new Kostenzelle(-1, -1, 0), Berechnungsoptionen.AnzahlKostenarten).ToArray();
        zellen[(int)MannschaftsKostenart.Spielverteilung] = new Kostenzelle(-1, -1, 50);
        var zusatz = new Zusatzverstoesse([2, 1], 3, 4, 1, 0, [], [[], []], []);
        var bewertung = new Planbewertung(0, 0, 0, 0, 10, 20, 0, 30, 0, [MannschaftsKostenart.Spielverteilung], [new("A", zellen, 50, []), new("B", zellen, 50, [])], 0, zusatz);

        IReadOnlyList<Qualitaetskriterium> kriterien = Planqualitaet.Kriterien(bewertung);

        Assert.Equal(3, kriterien.Single(k => k.Kriterium == Kostenkriterium.Spielverteilung).Anzahl);
        Assert.Equal(3, kriterien.Single(k => k.Kriterium == Kostenkriterium.Spieltaglaenge).Anzahl);
        Assert.Equal(4, kriterien.Single(k => k.Kriterium == Kostenkriterium.Spieltagueberlappung).Anzahl);
        Assert.Equal(1, kriterien.Single(k => k.Kriterium == Kostenkriterium.LetzterSpieltagLaenge).Anzahl);
        Assert.Equal(0, kriterien.Single(k => k.Kriterium == Kostenkriterium.LetzterSpieltagUeberlappung).Anzahl);

        // Je vier Tage zu langer Pausen zählen in der Summe wie ein Verstoß (Peter, 23.12.2026): 3 Tage zählen 1.
        Assert.Equal(1 + 3 + 4 + 1, Stufeneinteilung.Standard.Zaehlen(bewertung).CAnzahl);
    }

    [Fact]
    public void Qualitaet_zaehlt_Verstoesse_je_Kriterium()
    {
        static Kostenzelle[] Zellen(int sperrAnzahl, int sperrGesamt)
        {
            var zellen = Enumerable.Repeat(new Kostenzelle(-1, -1, 0), Berechnungsoptionen.AnzahlKostenarten).ToArray();
            zellen[(int)MannschaftsKostenart.Sperrtermine] = new Kostenzelle(sperrAnzahl, sperrGesamt, sperrAnzahl * 100.0);
            zellen[(int)MannschaftsKostenart.Hallenbelegung] = new Kostenzelle(0, -1, 0);
            return zellen;
        }

        var bewertung = new Planbewertung(
            2e10 + 500,
            0,
            2e10,
            0,
            0,
            0,
            0,
            0,
            0,
            [MannschaftsKostenart.Sperrtermine],
            [
                new Mannschaftsbewertung("A", Zellen(2, 10), 200, []),
                new Mannschaftsbewertung("B", Zellen(1, 5), 100, []),
            ]);

        IReadOnlyList<Qualitaetskriterium> kriterien = Planqualitaet.Kriterien(bewertung);

        Qualitaetskriterium ohneTermin = kriterien.Single(k => k.Name == "Spiele ohne Termin");
        Assert.Equal(0, ohneTermin.Anzahl);
        Qualitaetskriterium ungueltig = kriterien.Single(k => k.Name == "Spiele mit ungültigem Termin");
        Assert.Equal(2, ungueltig.Anzahl);
        Assert.False(ungueltig.Erfuellt);
        Assert.True(ungueltig.IstPflicht);

        // Standard: Sperrtermine (von Mannschaften mit wenigen) in A (Peter, 15.12.2026).
        Qualitaetskriterium sperr = kriterien.Single(k => k.Kriterium == Kostenkriterium.Sperrtermine);
        Assert.Equal("A6", sperr.Stufe);
        Assert.Equal(3, sperr.Anzahl);
        Assert.Equal(15, sperr.Gesamtzahl);
        Assert.Equal(300.0, sperr.Kosten);

        // Standard: vereinsinterne Spiele am Anfang zuerst (A2), dann Hallenbelegung.
        Assert.Equal(Kostenkriterium.VereinsinterneSpieleAmAnfang, kriterien.Single(k => k.Stufe == "A2").Kriterium);
        Qualitaetskriterium halle = kriterien.Single(k => k.Stufe == "A3");
        Assert.Equal(Kostenkriterium.Hallenbelegung, halle.Kriterium);
        Assert.True(halle.Erfuellt);
        Assert.Null(kriterien.Single(k => k.Stufe == "B3").Anzahl); // Ausweichtermine; „Sperrtermine (viele)“ fehlt ohne solche Mannschaften
        Assert.DoesNotContain(kriterien, k => k.Stufe.StartsWith('C') && k.Name == "Sperrtermine");

        // Eigene Einteilung des Staffelleiters: Sperrtermine als erstes A-Kriterium (nach den harten Fehlern A1).
        Stufeneinteilung eigene = Stufeneinteilung.Standard.Einstufen(Kostenkriterium.Sperrtermine, Stufe.A);
        for (int i = 0; i < 4; i++)
        {
            eigene = eigene.Verschieben(Kostenkriterium.Sperrtermine, -1);
        }

        IReadOnlyList<Qualitaetskriterium> umgestuft = Planqualitaet.Kriterien(bewertung, eigene);
        Assert.Equal("A2", umgestuft.Single(k => k.Kriterium == Kostenkriterium.Sperrtermine).Stufe);
        Assert.Equal("A4", umgestuft.Single(k => k.Kriterium == Kostenkriterium.Hallenbelegung).Stufe);
        Assert.Equal(eigene.Text(), Stufeneinteilung.AusText(eigene.Text()).Text());

        // Nach unten umgestuft kommt ein Kriterium an die erste Stelle der neuen Stufe, nach oben ans Ende.
        Stufeneinteilung runter = Stufeneinteilung.Standard.Einstufen(Kostenkriterium.Hallenbelegung, Stufe.B);
        Assert.Equal(Kostenkriterium.Hallenbelegung, runter.B[0]);
        Stufeneinteilung hoch = Stufeneinteilung.Standard.Einstufen(Kostenkriterium.DreiTageAbstand, Stufe.B);
        Assert.Equal(Kostenkriterium.DreiTageAbstand, hoch.B[^1]);

        // Ziehen und Ablegen: Das Kriterium übernimmt Stufe und Stelle seines Nachbarn; Spieltage bleiben in C.
        Stufeneinteilung abgelegt = Stufeneinteilung.Standard.Platzieren(Kostenkriterium.DreiTageAbstand, Kostenkriterium.Hallenbelegung, davor: false);
        Assert.Equal(Stufe.A, abgelegt.StufeVon(Kostenkriterium.DreiTageAbstand));
        Assert.Equal(abgelegt.Position(Kostenkriterium.Hallenbelegung) + 1, abgelegt.Position(Kostenkriterium.DreiTageAbstand));
        Assert.Same(Stufeneinteilung.Standard, Stufeneinteilung.Standard.Platzieren(Kostenkriterium.Spieltaglaenge, Kostenkriterium.Sperrtermine, davor: true));
    }
}

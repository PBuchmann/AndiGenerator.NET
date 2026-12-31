// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Persistence.Tests;

/// <summary>Was an den gemeldeten Wünschen nicht oder schwer lösbar ist (Peter, 26.12.2026), an erfundenen Staffeln.</summary>
public sealed class WunschpruefungTests
{
    private const string OhneTermine = "Auswärtskoppeln ohne passende Termine";
    private const string NurGesperrt = "Auswärtskoppeln nur auf einem eigenen Sperrtermin";

    private static readonly DateOnly Beginn = new(2026, 9, 5);

    [Fact]
    public void Eine_Staffel_mit_genug_Terminen_hat_keine_Befunde() =>
        Assert.Empty(Pruefen(Team("Adorf", 0), Team("Bdorf", 1), Team("Cdorf", 2), Team("Ddorf", 3)));

    [Fact]
    public void Zu_wenige_Heimtermine_und_ganz_gesperrte_Gastgeber_sind_nicht_loesbar()
    {
        Mannschaft b = Team("Bdorf", 1);
        IReadOnlyList<Wunschbefund> befunde = Pruefen(
            Team("Adorf", 0) with { Heimspieltermine = [.. Team("Adorf", 0).Heimspieltermine.Take(2)] },
            b,
            Team("Cdorf", 2) with { Sperrtermine = [.. b.Heimspieltermine.Select(t => DateOnly.FromDateTime(t.Zeitpunkt))] },
            Team("Ddorf", 3));

        Wunschbefund wenige = Assert.Single(befunde, x => x.Titel == "Zu wenige Heimtermine");
        Assert.False(wenige.Loesbar);
        Assert.Equal("Adorf: Platz für 2 von 3 Heimspielen", Assert.Single(wenige.Einzelheiten));

        Wunschbefund gesperrt = Assert.Single(befunde, x => x.Titel.StartsWith("Spiele, die nur auf einem Sperrtermin", StringComparison.Ordinal));
        Assert.Equal("Bdorf gegen Cdorf: alle 8 Heimtermine sind gesperrt", Assert.Single(gesperrt.Einzelheiten));

        // Das nicht Lösbare steht vor dem Schwierigen.
        Assert.Equal(befunde.OrderBy(x => x.Loesbar), befunde);
    }

    /// <summary>„Nicht unter der Woche“ geht nur, wenn der Gastgeber am Wochenende einen freien Heimtermin hat (Peter, 31.12.2026).</summary>
    [Fact]
    public void Nur_am_Wochenende_geht_nicht_ohne_Heimtermin_am_Wochenende()
    {
        Mannschaft b = Team("Bdorf", 1);
        Mannschaft mittwochs = b with { Heimspieltermine = [.. b.Heimspieltermine.Select(t => t with { Zeitpunkt = t.Zeitpunkt.AddDays(4) })] };
        Mannschaft a = Team("Adorf", 0) with { KeinWochenspielGegen = ["Bdorf", "Cdorf"] };
        const string Titel = "Spiele, die nur unter der Woche möglich sind";
        Wunschbefund befund = Assert.Single(Pruefen(a, mittwochs, Team("Cdorf", 2), Team("Ddorf", 3)), x => x.Titel == Titel);
        Assert.False(befund.Loesbar);
        Assert.Equal("Adorf bei Bdorf: Der Gastgeber hat nur unter der Woche Heimtermine", Assert.Single(befund.Einzelheiten));
        Assert.DoesNotContain(Pruefen(a, b, Team("Cdorf", 2), Team("Ddorf", 3)), x => x.Titel == Titel);
    }

    [Fact]
    public void Mehr_unbedingte_Heimkoppeln_als_moeglich_fallen_auf()
    {
        Mannschaft a = Team("Adorf", 0);
        a = a with { Heimspieltermine = [.. a.Heimspieltermine.Select((t, i) => i < 2 ? t with { Koppelung = Terminkoppelung.Koppeltermin, Prioritaet = Koppelprioritaet.Hart } : t)] };
        Wunschbefund b = Assert.Single(Pruefen(a, Team("Bdorf", 1), Team("Cdorf", 2), Team("Ddorf", 3)));
        Assert.Equal("Adorf: 2 unbedingte Koppeltermine", Assert.Single(b.Einzelheiten));
        Assert.Contains("höchstens 1 Koppeln", b.Erklaerung, StringComparison.Ordinal);
    }

    [Fact]
    public void Auswaertskoppeln_zaehlen_je_Gastgeber()
    {
        // Bdorf und Cdorf haben nie am selben Tag Heimtermine, Bdorf und Ddorf immer (mittags und abends).
        Mannschaft b = Team("Bdorf", 1);
        Mannschaft c = Team("Cdorf", 2);
        Mannschaft d = Team("Ddorf", 1, stunde: 19);
        Auswaertskoppel nie = new("Bdorf", "Cdorf", Auswaertskoppelart.AmSelbenTag);
        Auswaertskoppel geht = new("Bdorf", "Ddorf", Auswaertskoppelart.AmSelbenTag);
        Mannschaft a = Team("Adorf", 0);

        Assert.Contains(Pruefen(a with { Auswaertskoppeln = [nie] }, b, c, d), x => x is { Titel: OhneTermine, Loesbar: false });
        Assert.DoesNotContain(Pruefen(a with { Auswaertskoppeln = [geht] }, b, c, d), x => x.Titel is OhneTermine or NurGesperrt);

        // Selbst gesperrt: Nur eins von beiden geht.
        DateOnly[] tage = [.. b.Heimspieltermine.Select(t => DateOnly.FromDateTime(t.Zeitpunkt))];
        Assert.Equal("Adorf bei Bdorf und Ddorf", Assert.Single(Assert.Single(Pruefen(a with { Auswaertskoppeln = [geht], Sperrtermine = tage }, b, c, d), x => x.Titel == NurGesperrt).Einzelheiten));

        // Gibt es für beide Gastgeber einen anderen Wunsch, der geht, fehlt nichts.
        Mannschaft e = Team("Edorf", 2, stunde: 19);
        Auswaertskoppel auch = new("Cdorf", "Edorf", Auswaertskoppelart.AmSelbenTag);
        Assert.DoesNotContain(Pruefen(a with { Auswaertskoppeln = [nie, geht, auch] }, b, c, d, e), x => x.Titel == OhneTermine);
    }

    [Fact]
    public void Nicht_beruecksichtigte_Kriterien_werden_nicht_geprueft()
    {
        Mannschaft a = Team("Adorf", 0) with { Auswaertskoppeln = [new("Bdorf", "Cdorf", Auswaertskoppelart.AmSelbenTag)] };
        Staffel s = Staffel(a, Team("Bdorf", 1), Team("Cdorf", 2), Team("Ddorf", 3));
        Assert.NotEmpty(Wunschpruefung.Pruefen(s, Berechnungsoptionen.Standard));
        Gewichtung[] ohne = [.. Berechnungsoptionen.Standard.JeKostenart];
        ohne[(int)MannschaftsKostenart.Auswaertskoppel] = Gewichtung.NichtBeruecksichtigen;
        Assert.Empty(Wunschpruefung.Pruefen(s, Berechnungsoptionen.Standard with { JeKostenart = ohne }));
    }

    private static IReadOnlyList<Wunschbefund> Pruefen(params Mannschaft[] mannschaften) => Wunschpruefung.Pruefen(Staffel(mannschaften), Berechnungsoptionen.Standard);

    private static Staffel Staffel(params Mannschaft[] mannschaften) =>
        new("Prüfstaffel", "1", "Herren", Beginn, Beginn.AddDays(240), Beginn.AddDays(120), mannschaften, [], [], [], null, []);

    /// <summary>Acht Heimtermine, je vier in Hin- und Rückrunde, um <paramref name="versatz"/> Wochen verschoben.</summary>
    private static Mannschaft Team(string name, int versatz, int stunde = 14)
    {
        IEnumerable<Heimspieltermin> termine = Enumerable.Range(0, 8)
            .Select(i => Beginn.AddDays((7 * ((4 * (i % 4)) + versatz)) + (i < 4 ? 0 : 126)))
            .Select(t => new Heimspieltermin(t.ToDateTime(new TimeOnly(stunde, 0)), 0, false, string.Empty, Terminkoppelung.Keine, Koppelprioritaet.Moeglich, null, false));
        return new Mannschaft(name, name, name, name, 1, string.Empty, -1, [.. termine], [], [], [], [], []);
    }
}

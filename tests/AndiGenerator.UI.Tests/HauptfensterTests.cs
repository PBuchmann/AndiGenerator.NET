// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Presentation;
using AndiGenerator.Presentation.Tests;
using AndiGenerator.UI.Ansichten;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Dock.Avalonia.Controls;
using Xunit.Abstractions;

namespace AndiGenerator.UI.Tests;

/// <summary>
/// Rauchtest des Hauptfensters: Staffel öffnen, Einrichtung abschließen und jede Ansicht einmal mit dem Plan aus click-TT
/// anzeigen und zeichnen. Die Inhalte prüfen die ViewModel-Tests; hier geht es um XAML, Bindungen, Vorlagen und Zeichnen.
/// </summary>
[Collection(OberflaechenSammlung.Name)]
public sealed class HauptfensterTests : IDisposable
{
    private readonly string ordner = Path.Combine(Path.GetTempPath(), "andigen-ui-" + Guid.NewGuid().ToString("N"));
    private readonly Oberflaeche oberflaeche;
    private readonly ITestOutputHelper ausgabe;

    public HauptfensterTests(Oberflaeche oberflaeche, ITestOutputHelper ausgabe)
    {
        this.oberflaeche = oberflaeche;
        this.ausgabe = ausgabe;
        oberflaeche.Protokoll.Leeren();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(ordner, recursive: true);
        }
        catch (IOException)
        {
            // Aufräumen ist nicht Teil des Tests.
        }
    }

    /// <summary>
    /// Die angeklickte Wertung gilt nach dem Abschließen, auf welchem Weg auch immer man dorthin kommt (Peter, 29.12.2026: Der Klick auf
    /// „wie der Meinl-Generator“ wurde nicht angenommen).
    /// </summary>
    /// <param name="weg">Was zwischen dem Klick und dem Abschließen geschieht.</param>
    /// <returns>Erledigt nach dem Test.</returns>
    [Theory]
    [InlineData("sofort")]
    [InlineData("uebernehmen")]
    [InlineData("blaettern")]
    [InlineData("verband")]
    public Task Angeklickte_Wertung_gilt_nach_dem_Abschliessen(string weg) => oberflaeche.Ausfuehren(async () =>
    {
        Directory.CreateDirectory(Path.Combine(ordner, "daten"));
        string datei = Path.Combine(ordner, "daten", "staffel.xml");
        File.Copy(Path.Combine(Testdaten.Referenz, "datendialoge", "D01_Allgemein.xml"), datei);
        var o = new TestOberflaeche { DateiZumOeffnen = datei, Sammeln = true };
        using var modell = new HauptfensterViewModel(o, () => new HostWindow(), Path.Combine(ordner, "basis"), null);
        var fenster = new HauptfensterView { DataContext = modell, Width = 1400, Height = 900 };
        fenster.Show();
        try
        {
            await modell.Normal.OeffnenCommand.ExecuteAsync(null);
            o.Abarbeiten();
            Oberflaeche.Zeichnen(fenster);
            EinrichtungViewModel einrichtung = Assert.IsType<EinrichtungViewModel>(modell.Einrichtung);
            Einrichtungsschritt profil = einrichtung.Schritte.Single(s => s.HatVerbaende);
            einrichtung.Aktiv = profil;
            profil.GewaehlterVerband = Verband.Finden("dttb");
            Oberflaeche.Zeichnen(fenster);
            Klicken(Knopf(1));
            Assert.False(profil.ParalleleBeachten);

            if (weg == "uebernehmen")
            {
                await einrichtung.UebernehmenCommand.ExecuteAsync(null);
            }
            else if (weg == "verband")
            {
                profil.GewaehlterVerband = Verband.Finden("httv");
            }
            else if (weg == "blaettern")
            {
                foreach (Einrichtungsschritt s in einrichtung.Schritte.Concat(einrichtung.Schritte.Reverse()).Append(profil))
                {
                    einrichtung.Aktiv = s;
                    Oberflaeche.Zeichnen(fenster);
                    einrichtung.Aktiv = profil;
                    Oberflaeche.Zeichnen(fenster);
                }
            }

            Oberflaeche.Zeichnen(fenster);
            einrichtung.Aktiv = profil;
            Oberflaeche.Zeichnen(fenster);
            Assert.Equal((false, true), (Knopf(0).IsChecked, Knopf(1).IsChecked));
            await einrichtung.AbschliessenCommand.ExecuteAsync(null);
            Assert.Contains("Meinl", modell.Normal.Zielname, StringComparison.Ordinal);
        }
        finally
        {
            fenster.Close();
        }

        RadioButton Knopf(int nummer) => fenster.GetVisualDescendants().OfType<EinrichtungAnsicht>().Single(a => a.IsEffectivelyVisible)
            .GetVisualDescendants().OfType<RadioButton>().Where(r => r.GroupName == "ArtDesPlans").ElementAt(nummer);

        void Klicken(RadioButton knopf)
        {
            knopf.BringIntoView();
            Oberflaeche.Zeichnen(fenster);
            Point ort = knopf.TranslatePoint(new Point(10, knopf.Bounds.Height / 2), fenster) ?? default;
            fenster.MouseDown(ort, MouseButton.Left);
            fenster.MouseUp(ort, MouseButton.Left);
            Oberflaeche.Zeichnen(fenster);
        }
    });

    [Fact]
    public Task Alle_Ansichten_werden_ohne_Fehler_angezeigt() => oberflaeche.Ausfuehren(async () =>
    {
        Directory.CreateDirectory(Path.Combine(ordner, "daten"));
        string datei = Path.Combine(ordner, "daten", "staffel.xml");
        File.Copy(Path.Combine(Testdaten.Referenz, "datendialoge", "D01_Allgemein.xml"), datei);
        var o = new TestOberflaeche { DateiZumOeffnen = datei, Sammeln = true };
        using var modell = new HauptfensterViewModel(o, () => new HostWindow(), Path.Combine(ordner, "basis"), null);

        // Der normale Modus plante nach dem Öffnen sofort; geprüft wird hier der Expertenmodus.
        modell.ExperteCommand.Execute(null);
        var fenster = new HauptfensterView { DataContext = modell, Width = 1400, Height = 900 };
        fenster.Show();
        try
        {
            Oberflaeche.Zeichnen(fenster);
            await modell.OeffnenCommand.ExecuteAsync(null);
            o.Abarbeiten();
            Oberflaeche.Zeichnen(fenster);
            Assert.NotEmpty(fenster.GetVisualDescendants().OfType<EinrichtungAnsicht>());

            EinrichtungViewModel einrichtung = Assert.IsType<EinrichtungViewModel>(modell.Einrichtung);
            await einrichtung.AbschliessenCommand.ExecuteAsync(null);
            o.Abarbeiten();
            Oberflaeche.Zeichnen(fenster);

            Zeigen<QualitaetAnsicht>(fenster, o, modell.QualitaetsansichtCommand);
            Zeigen<MeldungenAnsicht>(fenster, o, modell.MeldungsansichtCommand);
            Zeigen<TerminplanAnsicht>(fenster, o, modell.TerminplanansichtCommand);
            Zeigen<DiagrammAnsicht>(fenster, o, modell.DiagrammansichtCommand);
            Zeigen<TerminwunschAnsicht>(fenster, o, modell.TerminwunschansichtCommand);
            Zeigen<NachbarterminAnsicht>(fenster, o, modell.NachbarterminansichtCommand);
            Zeigen<OptionenAnsicht>(fenster, o, modell.EinstellungenCommand);
            Zeigen<LeitstandAnsicht>(fenster, o, modell.LeitstandCommand);
            Zeigen<VerlaufAnsicht>(fenster, o, modell.VerlaufCommand);

            // Kompaktspieltage: erst ausgeschaltet (Erklärung), dann eingeschaltet mit Raster, Karte und Spieltagen.
            Zeigen<KompaktspieltageAnsicht>(fenster, o, modell.KompaktspieltageCommand);
            var kompakt = (KompaktspieltageAnsichtViewModel)fenster.GetVisualDescendants().OfType<KompaktspieltageAnsicht>().Single().DataContext!;
            await kompakt.EinschaltenCommand.ExecuteAsync(null);
            o.Abarbeiten();
            Oberflaeche.Zeichnen(fenster);
            Assert.True(kompakt.Eingeschaltet);
            Assert.NotEmpty(kompakt.Zeilen);
            kompakt.MannschaftWaehlenCommand.Execute(kompakt.Spalten[0].Name);
            Oberflaeche.Zeichnen(fenster);
            await kompakt.AusschaltenCommand.ExecuteAsync(null);
            Assert.False(kompakt.Eingeschaltet);
        }
        finally
        {
            fenster.Close();
        }

        Assert.Empty(o.Meldungen);
        oberflaeche.KeineFehler(ausgabe);
    });

    private static void Zeigen<T>(Window fenster, TestOberflaeche o, IRelayCommand befehl)
        where T : Control
    {
        Assert.True(befehl.CanExecute(null));
        befehl.Execute(null);
        o.Abarbeiten();
        Oberflaeche.Zeichnen(fenster);
        T ansicht = Assert.Single(fenster.GetVisualDescendants().OfType<T>());
        if (ansicht.DataContext is AnsichtViewModel plan)
        {
            plan.Quelle = PlanQuelle.ClickTt;
            o.Abarbeiten();
            Oberflaeche.Zeichnen(fenster);
        }
    }
}

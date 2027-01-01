// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Presentation;
using AndiGenerator.Rendering;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace AndiGenerator.UI;

/// <summary>
/// Die Kurve der Seite „Ihr Plan“ (Peter, 01.01.2027: „Der Plan der von oben sinkt und die untere Grenze die ansteigt“): oben die Linie des
/// Plans, unten die bewiesene Grenze, dazwischen je Ziel eine Farbe, solange dort noch etwas gehen kann. Vergrößert zeigt sie das Ende,
/// darunter liegt dann der ganze Lauf mit einem Rahmen um den Ausschnitt.
/// </summary>
public sealed class Grenzkurve : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Bild"/>.</summary>
    public static readonly StyledProperty<Kurvenbild?> BildProperty = AvaloniaProperty.Register<Grenzkurve, Kurvenbild?>(nameof(Bild));

    /// <summary>Definiert die Eigenschaft <see cref="Ganz"/>.</summary>
    public static readonly StyledProperty<bool> GanzProperty = AvaloniaProperty.Register<Grenzkurve, bool>(nameof(Ganz));

    /// <summary>Definiert die Eigenschaft <see cref="Lupe"/>.</summary>
    public static readonly StyledProperty<int> LupeProperty = AvaloniaProperty.Register<Grenzkurve, int>(nameof(Lupe), 1);

    /// <summary>Der Platz für die Namen der beiden Linien.</summary>
    private const double Rechts = 84;

    private const double Uhrzeile = 22;

    /// <summary>So hoch ist der ganze Lauf unter dem Ausschnitt, mit seiner Überschrift.</summary>
    private const double Streifen = 62;

    private const double Streifenkopf = 18;

    /// <summary>So nah muss die Maus der Linie des Plans kommen.</summary>
    private const double Treffer = 7;

    /// <summary>Ab so vielen besseren Plänen im Ausschnitt bleiben die Punkte weg, sie lägen übereinander.</summary>
    private const int MeistePunkte = 60;

    /// <summary>Der Grund über dem Plan: heller als der Boden, damit die Grenze gut zu sehen ist.</summary>
    private static readonly IBrush Oben = new ImmutableSolidColorBrush(Color.Parse("#FAF9F6"));

    /// <summary>Der Boden unter der Grenze: So gut ist kein Plan.</summary>
    private static readonly IBrush Boden = new ImmutableSolidColorBrush(Color.Parse("#DADDE2"));

    private Point? maus;

    static Grenzkurve() => AffectsRender<Grenzkurve>(BildProperty, GanzProperty, LupeProperty);

    /// <summary>Holt oder setzt, was gezeichnet wird.</summary>
    public Kurvenbild? Bild
    {
        get => GetValue(BildProperty);
        set => SetValue(BildProperty, value);
    }

    /// <summary>Holt oder setzt einen Wert, der angibt, ob der ganze Verlauf zu sehen ist.</summary>
    public bool Ganz
    {
        get => GetValue(GanzProperty);
        set => SetValue(GanzProperty, value);
    }

    /// <summary>Holt oder setzt, wievielmal stärker der Ausschnitt vergrößert ist.</summary>
    public int Lupe
    {
        get => GetValue(LupeProperty);
        set => SetValue(LupeProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        // Durchsichtig, damit die Maus auch zwischen den Linien gemeldet wird.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var feld = new Rect(0, 0, Math.Max(0, Bounds.Width - Rechts), Math.Max(0, Bounds.Height - Uhrzeile - (Ganz ? 0 : Streifen)));
        if (Bild is not { Staende.Count: > 0 } bild || feld.Width < 60 || feld.Height < 60)
        {
            return;
        }

        Kurvenausschnitt ausschnitt = bild.Ausschnitt(Ganz, Lupe);
        var treppe = new Treppe(bild, ausschnitt, feld, Ganz);
        context.DrawRectangle(Oben, null, feld);
        (string hinweis, int gezeigt) = maus is { } m && feld.Contains(m)
            ? bild.Hinweis(bild.Standnummer(treppe.Zeit(m.X)), 1 - (m.Y / feld.Height), ausschnitt, Treffer / feld.Height)
            : (string.Empty, -1);

        // Was außerhalb des Felds steht, vor dem Ausschnitt: Auf einem vergrößerten Bildschirmfoto fehlt alles, was erst nach ihm kommt.
        context.DrawLine(new Pen(Pinsel.Farbe("Grau"), 1), feld.BottomLeft + new Point(0, 0.5), feld.BottomRight + new Point(0, 0.5));
        Beschriften(context, bild, ausschnitt, feld);
        if (!Ganz)
        {
            Uebersicht(context, bild, ausschnitt, new Rect(0, Bounds.Height - Streifen + Streifenkopf, feld.Width, Streifen - Streifenkopf - 2));
        }

        using (context.PushClip(feld))
        {
            Zeichnen(context, treppe, gezeigt);
        }

        if (hinweis.Length > 0)
        {
            Hinweiszeichner.Zeichnen(new AvaloniaZeichenflaeche(context), new Diagrammhinweis(maus!.Value.X, maus.Value.Y, 4, hinweis), Bounds.Width, Bounds.Height);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        maus = e.GetPosition(this);
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        maus = null;
        InvalidateVisual();
    }

    private static void Zeichnen(DrawingContext context, Treppe t, int gezeigt)
    {
        int schichten = t.Bild.Schichten.Count;
        context.DrawGeometry(Boden, null, t.Flaeche((_, _) => 0, (_, unten) => unten, boden: true));
        StreamGeometry? umriss = null;
        for (int s = 0; s < schichten; s++)
        {
            int nummer = s;
            if (!t.Nummern.Any(i => t.Bild.Staende[i].Luecke[nummer] > 0))
            {
                continue;
            }

            StreamGeometry flaeche = t.Flaeche((i, _) => t.Anteil(i, nummer), (i, _) => t.Anteil(i, nummer + 1), boden: false);
            context.DrawGeometry(Zielfarben.Von(t.Bild.Schichten[s].Farbe), new Pen(Brushes.White, 0.8), flaeche);
            umriss = s == gezeigt ? flaeche : umriss;
        }

        if (umriss is not null)
        {
            context.DrawGeometry(null, new Pen(Pinsel.Farbe("Tinte"), 1.6), umriss);
        }

        IBrush tinte = Pinsel.Farbe("Tinte");
        context.DrawGeometry(null, new Pen(Pinsel.Farbe("Tinte2"), 2.4), t.Linie(oben: false));
        context.DrawGeometry(null, new Pen(tinte, 2.4), t.Linie(oben: true));
        Point[] besser = [.. t.Nummern.Where(i => t.Bild.Staende[i].Aenderung.Length > 0).Select(i => new Point(t.X(t.Bild.Staende[i].Zeit), t.Y(t.Bild.Staende[i].Plan)))];
        if (!t.Gestaucht && besser.Length <= MeistePunkte)
        {
            foreach (Point p in besser)
            {
                context.DrawEllipse(tinte, new Pen(Brushes.White, 1.3), p, 4, 4);
            }
        }
    }

    private static void Uebersicht(DrawingContext context, Kurvenbild bild, Kurvenausschnitt ausschnitt, Rect feld)
    {
        Text(context, "Der ganze Lauf", new Point(0, feld.Y - (Streifenkopf / 2)), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: false);
        context.DrawRectangle(Oben, null, feld);

        // Die Wurzel dehnt das Ende, sonst läge es als Strich am Boden.
        double ganz = Math.Max(1e-9, bild.Staende.Max(s => s.Plan));
        double dauer = Math.Max(0.1, (bild.Ende - bild.Staende[0].Zeit).TotalSeconds);
        double X(TimeSpan z) => feld.X + (feld.Width * Math.Clamp((z - bild.Staende[0].Zeit).TotalSeconds / dauer, 0, 1));
        double Y(double wert) => feld.Bottom - (feld.Height * 0.94 * Math.Sqrt(Math.Max(0, wert) / ganz));
        context.DrawGeometry(Boden, null, Stufen(s => s.Grenze, geschlossen: true));
        context.DrawGeometry(null, new Pen(Pinsel.Farbe("Tinte"), 1.6), Stufen(s => s.Plan, geschlossen: false));
        double von = X(ausschnitt.Von);
        context.DrawRectangle(null, new Pen(Pinsel.Farbe("Akzent"), 2), new Rect(von + 1, feld.Y + 1, Math.Max(5, feld.Right - von - 2), feld.Height - 2), 3, 3);

        StreamGeometry Stufen(Func<Kurvenstand, double> wert, bool geschlossen)
        {
            var g = new StreamGeometry();
            using StreamGeometryContext c = g.Open();
            c.BeginFigure(new Point(feld.X, geschlossen ? feld.Bottom : Y(wert(bild.Staende[0]))), geschlossen);
            for (int i = 0; i < bild.Staende.Count; i++)
            {
                double y = Y(wert(bild.Staende[i]));
                c.LineTo(new Point(X(bild.Staende[i].Zeit), y));
                c.LineTo(new Point(i + 1 < bild.Staende.Count ? X(bild.Staende[i + 1].Zeit) : feld.Right, y));
            }

            if (geschlossen)
            {
                c.LineTo(feld.BottomRight);
            }

            c.EndFigure(geschlossen);
            return g;
        }
    }

    private static void Text(DrawingContext context, string text, Point mitte, string farbe, double groesse, FontWeight dicke, bool rechtsbuendig)
    {
        var t = new FormattedText(text, CultureInfo.GetCultureInfo("de-DE"), FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, dicke), groesse, Pinsel.Farbe(farbe));
        context.DrawText(t, new Point(rechtsbuendig ? mitte.X - t.Width : mitte.X, mitte.Y - (t.Height / 2)));
    }

    /// <summary>Schreibt rechts an die Linien, welche es sind, und darunter die Zeiten.</summary>
    private void Beschriften(DrawingContext context, Kurvenbild bild, Kurvenausschnitt ausschnitt, Rect feld)
    {
        double plan = Math.Clamp(feld.Height * (1 - ausschnitt.Hoehe(bild.Jetzt.Plan)), 9, feld.Height - 52);
        double grenze = feld.Height * (1 - ausschnitt.Hoehe(bild.Jetzt.Grenze));
        bool darunter = grenze > feld.Height;
        grenze = Math.Clamp(grenze, plan + 20, feld.Height - 24);
        double x = feld.Right + 8;
        Text(context, "Ihr Plan", new Point(x, plan), "Tinte", 13, FontWeight.SemiBold, rechtsbuendig: false);
        Text(context, "Bewiesene", new Point(x, grenze), "Tinte2", 13, FontWeight.SemiBold, rechtsbuendig: false);
        Text(context, darunter ? "Grenze ↓" : "Grenze", new Point(x, grenze + 16), "Tinte2", 13, FontWeight.SemiBold, rechtsbuendig: false);
        double y = feld.Bottom + 11;
        Text(context, Ganz ? "zufällig verteilt" : Kurvenbild.Uhr(ausschnitt.Von), new Point(0, y), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: false);
        Text(context, Kurvenbild.Uhr(bild.Ende), new Point(feld.Right, y), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: true);
    }

    /// <summary>Rechnet Zeiten und Werte in Punkte um und bildet die Stufen der Linien und Flächen.</summary>
    private sealed class Treppe
    {
        private readonly Kurvenausschnitt ausschnitt;
        private readonly Rect feld;
        private readonly double dauer;
        private readonly double[][] summen;

        public Treppe(Kurvenbild bild, Kurvenausschnitt ausschnitt, Rect feld, bool ganz)
        {
            (Bild, this.ausschnitt, this.feld, Gestaucht) = (bild, ausschnitt, feld, ganz);
            dauer = Math.Max(0.1, (bild.Ende - ausschnitt.Von).TotalSeconds);
            int erster = bild.Standnummer(ausschnitt.Von);
            Nummern = [.. Enumerable.Range(erster, bild.Staende.Count - erster)];
            summen = new double[bild.Staende.Count][];
            foreach (int i in Nummern)
            {
                IReadOnlyList<double> luecke = bild.Staende[i].Luecke;
                double alles = Math.Max(1e-9, luecke.Sum());
                summen[i] = new double[luecke.Count + 1];
                for (int s = 0; s < luecke.Count; s++)
                {
                    summen[i][s + 1] = summen[i][s] + (luecke[s] / alles);
                }
            }
        }

        public Kurvenbild Bild { get; }

        /// <summary>Holt einen Wert, der angibt, ob die Zeit gestaucht ist: Ganz am Anfang sinkt fast alles in Sekunden, sonst stünde links nur ein Strich.</summary>
        public bool Gestaucht { get; }

        /// <summary>Holt die Nummern der Stände, die zu sehen sind.</summary>
        public IReadOnlyList<int> Nummern { get; }

        public double X(TimeSpan zeit)
        {
            double anteil = Math.Clamp((zeit - ausschnitt.Von).TotalSeconds / dauer, 0, 1);
            return feld.Width * (Gestaucht ? Math.Sqrt(anteil) : anteil);
        }

        public TimeSpan Zeit(double x)
        {
            double anteil = Math.Clamp(x / feld.Width, 0, 1);
            return ausschnitt.Von + TimeSpan.FromSeconds(dauer * (Gestaucht ? anteil * anteil : anteil));
        }

        /// <summary>Die Höhe eines Werts; weit außerhalb begrenzt, sonst werden die Flächen riesig.</summary>
        public double Y(double wert) => feld.Height * (1 - Math.Clamp(ausschnitt.Hoehe(wert), -2, 3));

        /// <summary>Wo eine Schicht im Abstand zwischen Grenze und Plan beginnt, als Höhe im Bild.</summary>
        public double Anteil(int stand, int schicht)
        {
            (double unten, double oben) = (Y(Bild.Staende[stand].Grenze), Y(Bild.Staende[stand].Plan));
            return unten + ((oben - unten) * summen[stand][schicht]);
        }

        public StreamGeometry Linie(bool oben)
        {
            var g = new StreamGeometry();
            using StreamGeometryContext c = g.Open();
            bool erster = true;
            foreach (int i in Nummern)
            {
                double y = Y(oben ? Bild.Staende[i].Plan : Bild.Staende[i].Grenze);
                var ecke = new Point(X(Bild.Staende[i].Zeit), y);
                if (erster)
                {
                    c.BeginFigure(ecke, false);
                    erster = false;
                }
                else
                {
                    c.LineTo(ecke);
                }

                c.LineTo(new Point(Ende(i), y));
            }

            c.EndFigure(false);
            return g;
        }

        /// <summary>Die Fläche zwischen zwei Stufenlinien.</summary>
        /// <param name="von">Die untere Höhe je Stand; der zweite Wert ist die Höhe der Grenze.</param>
        /// <param name="bis">Die obere Höhe je Stand, ebenso.</param>
        /// <param name="boden">Ob sie unten bis zum Rand reicht.</param>
        public StreamGeometry Flaeche(Func<int, double, double> von, Func<int, double, double> bis, bool boden)
        {
            var g = new StreamGeometry();
            using StreamGeometryContext c = g.Open();
            bool erster = true;
            foreach (int i in Nummern)
            {
                double y = bis(i, Y(Bild.Staende[i].Grenze));
                var ecke = new Point(X(Bild.Staende[i].Zeit), y);
                if (erster)
                {
                    c.BeginFigure(ecke, true);
                    erster = false;
                }
                else
                {
                    c.LineTo(ecke);
                }

                c.LineTo(new Point(Ende(i), y));
            }

            foreach (int i in Nummern.Reverse())
            {
                double y = boden ? feld.Height : von(i, Y(Bild.Staende[i].Grenze));
                c.LineTo(new Point(Ende(i), y));
                c.LineTo(new Point(X(Bild.Staende[i].Zeit), y));
            }

            c.EndFigure(true);
            return g;
        }

        private double Ende(int stand) => stand + 1 < Bild.Staende.Count ? X(Bild.Staende[stand + 1].Zeit) : feld.Width;
    }
}

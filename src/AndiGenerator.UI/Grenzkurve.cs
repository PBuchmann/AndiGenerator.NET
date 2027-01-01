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
/// Die Kurve der Seite „Ihr Plan“ (Peter, 01.01.2027: „Der Plan der von oben sinkt und die untere Grenze die ansteigt“): zwei Linien in
/// Strafpunkten, darunter der Boden, den kein Plan erreicht. Alles andere stand auf einmal da und verwirrte nur.
/// </summary>
public sealed class Grenzkurve : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Bild"/>.</summary>
    public static readonly StyledProperty<Kurvenbild?> BildProperty = AvaloniaProperty.Register<Grenzkurve, Kurvenbild?>(nameof(Bild));

    /// <summary>Der Platz für die Namen der beiden Linien.</summary>
    private const double Rechts = 190;

    private const double Uhrzeile = 20;

    /// <summary>So nah muss die Maus der Linie des Plans kommen.</summary>
    private const double Treffer = 7;

    /// <summary>Ab so vielen besseren Plänen im Ausschnitt bleiben die Punkte weg, sie lägen übereinander.</summary>
    private const int MeistePunkte = 40;

    /// <summary>Der Grund über dem Plan: heller als der Boden, damit die Grenze gut zu sehen ist.</summary>
    private static readonly IBrush Oben = new ImmutableSolidColorBrush(Color.Parse("#FAF9F6"));

    /// <summary>Der Boden unter der Grenze: So gut ist kein Plan.</summary>
    private static readonly IBrush Boden = new ImmutableSolidColorBrush(Color.Parse("#DADDE2"));

    private Point? maus;

    static Grenzkurve() => AffectsRender<Grenzkurve>(BildProperty);

    /// <summary>Holt oder setzt, was gezeichnet wird.</summary>
    public Kurvenbild? Bild
    {
        get => GetValue(BildProperty);
        set => SetValue(BildProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        // Durchsichtig, damit die Maus auch zwischen den Linien gemeldet wird.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var feld = new Rect(0, 0, Math.Max(0, Bounds.Width - Rechts), Math.Max(0, Bounds.Height - Uhrzeile));
        if (Bild is not { Staende.Count: > 0 } bild || feld.Width < 60 || feld.Height < 60)
        {
            return;
        }

        Kurvenausschnitt ausschnitt = bild.Ausschnitt();
        var treppe = new Treppe(bild, ausschnitt, feld);
        context.DrawRectangle(Oben, null, feld);

        // Was außerhalb des Felds steht, vor dem Ausschnitt: Auf einem vergrößerten Bildschirmfoto fehlt alles, was erst nach ihm kommt.
        context.DrawLine(new Pen(Pinsel.Farbe("Grau"), 1), feld.BottomLeft + new Point(0, 0.5), feld.BottomRight + new Point(0, 0.5));
        Beschriften(context, bild, ausschnitt, feld);
        using (context.PushClip(feld))
        {
            Zeichnen(context, treppe);
        }

        if (maus is { } m && feld.Contains(m) && bild.Hinweis(bild.Standnummer(treppe.Zeit(m.X)), 1 - (m.Y / feld.Height), ausschnitt, Treffer / feld.Height) is { Length: > 0 } hinweis)
        {
            Hinweiszeichner.Zeichnen(new AvaloniaZeichenflaeche(context), new Diagrammhinweis(m.X, m.Y, 4, hinweis), Bounds.Width, Bounds.Height);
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

    private static void Zeichnen(DrawingContext context, Treppe t)
    {
        IBrush akzent = Pinsel.Farbe("Akzent");
        context.DrawGeometry(Boden, null, t.Stufen(s => s.Grenze, boden: true));
        context.DrawGeometry(null, new Pen(Pinsel.Farbe("Tinte2"), 2), t.Stufen(s => s.Grenze, boden: false));
        context.DrawGeometry(null, new Pen(akzent, 2.4), t.Stufen(s => s.Plan, boden: false));
        Point[] besser = [.. t.Nummern.Where(i => t.Bild.Staende[i].Aenderung.Length > 0).Select(i => new Point(t.X(t.Bild.Staende[i].Zeit), t.Y(t.Bild.Staende[i].Plan)))];
        foreach (Point p in besser.Length <= MeistePunkte ? besser : [])
        {
            context.DrawEllipse(akzent, new Pen(Brushes.White, 1.2), p, 3.6, 3.6);
        }
    }

    private static void Text(DrawingContext context, string text, Point mitte, string farbe, double groesse, FontWeight dicke, bool rechtsbuendig = false)
    {
        var t = new FormattedText(text, CultureInfo.GetCultureInfo("de-DE"), FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, dicke), groesse, Pinsel.Farbe(farbe));
        context.DrawText(t, new Point(rechtsbuendig ? mitte.X - t.Width : mitte.X, mitte.Y - (t.Height / 2)));
    }

    /// <summary>Schreibt rechts an die Linien, welche es sind und wie viele Strafpunkte sie haben, und darunter die Zeiten.</summary>
    private static void Beschriften(DrawingContext context, Kurvenbild bild, Kurvenausschnitt ausschnitt, Rect feld)
    {
        double plan = Math.Clamp(feld.Height * (1 - ausschnitt.Hoehe(bild.Jetzt.Plan)), 9, feld.Height - 28);
        double grenze = Math.Clamp(feld.Height * (1 - ausschnitt.Hoehe(bild.Jetzt.Grenze)), plan + 18, feld.Height - 8);
        double x = feld.Right + 8;
        Text(context, bild.Plantext, new Point(x, plan), "Akzent", 12.5, FontWeight.SemiBold);
        Text(context, bild.Grenztext, new Point(x, grenze), "Tinte2", 12.5, FontWeight.SemiBold);
        double y = feld.Bottom + 10;
        Text(context, Kurvenbild.Uhr(ausschnitt.Von), new Point(0, y), "Tinte2", 11, FontWeight.Normal);
        Text(context, Kurvenbild.Uhr(bild.Ende), new Point(feld.Right, y), "Tinte2", 11, FontWeight.Normal, rechtsbuendig: true);
    }

    /// <summary>Rechnet Zeiten und Werte in Punkte um und bildet die Stufen der Linien.</summary>
    private sealed class Treppe
    {
        private readonly Kurvenausschnitt ausschnitt;
        private readonly Rect feld;
        private readonly double dauer;

        public Treppe(Kurvenbild bild, Kurvenausschnitt ausschnitt, Rect feld)
        {
            (Bild, this.ausschnitt, this.feld) = (bild, ausschnitt, feld);
            dauer = Math.Max(0.1, (bild.Ende - ausschnitt.Von).TotalSeconds);
            int erster = bild.Standnummer(ausschnitt.Von);
            Nummern = [.. Enumerable.Range(erster, bild.Staende.Count - erster)];
        }

        public Kurvenbild Bild { get; }

        /// <summary>Holt die Nummern der Stände, die zu sehen sind.</summary>
        public IReadOnlyList<int> Nummern { get; }

        public double X(TimeSpan zeit) => feld.Width * Math.Clamp((zeit - ausschnitt.Von).TotalSeconds / dauer, 0, 1);

        public TimeSpan Zeit(double x) => ausschnitt.Von + TimeSpan.FromSeconds(dauer * Math.Clamp(x / feld.Width, 0, 1));

        /// <summary>Die Höhe eines Werts; weit außerhalb begrenzt, sonst werden die Flächen riesig.</summary>
        public double Y(double wert) => feld.Height * (1 - Math.Clamp(ausschnitt.Hoehe(wert), -2, 3));

        public StreamGeometry Stufen(Func<Kurvenstand, double> wert, bool boden)
        {
            var g = new StreamGeometry();
            using StreamGeometryContext c = g.Open();
            c.BeginFigure(new Point(0, boden ? feld.Height : Y(wert(Bild.Staende[Nummern[0]]))), boden);
            foreach (int i in Nummern)
            {
                double y = Y(wert(Bild.Staende[i]));
                c.LineTo(new Point(X(Bild.Staende[i].Zeit), y));
                c.LineTo(new Point(i + 1 < Bild.Staende.Count ? X(Bild.Staende[i + 1].Zeit) : feld.Width, y));
            }

            if (boden)
            {
                c.LineTo(feld.BottomRight);
            }

            c.EndFigure(boden);
            return g;
        }
    }
}

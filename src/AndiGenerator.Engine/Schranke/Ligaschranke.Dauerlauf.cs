// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Engine.Schranke;

/// <summary>Eine Rechnung am ganzen Modell, die neben den Ausschnitten durchläuft (Peter, 31.12.2026).</summary>
public sealed partial class Ligaschranke
{
    /// <summary>
    /// Senkt ein Ziel am ganzen Modell auf einem eigenen Faden, bis der beste Wert bewiesen ist (<see cref="ISchrankenloeser.Beweiser"/>).
    /// Die übrigen Läufe finden schnell brauchbare Pläne, bleiben aber oft stehen (Verbandsliga Süd-West: 2 von 10 Läufen lagen auch nach
    /// zehn Minuten 10 % über dem besten Plan); dieser findet lange nichts und kommt dann in einem Schritt ans Ziel – gemessen in der
    /// Verbandsoberliga nach 28, in der Verbandsliga Süd-West nach 75 bis 109 Sekunden.
    /// </summary>
    private sealed class Dauerlauf : IDisposable
    {
        private static readonly Laufzeitregel Regel = new(TimeSpan.FromSeconds(60), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(3));

        private readonly Lock sperre = new();
        private readonly Task aufgabe;
        private double[]? bester;
        private double wert = double.PositiveInfinity;
        private volatile bool ende;
        private volatile bool bewiesen;

        /// <summary>Beginnt die Rechnung.</summary>
        /// <param name="modell">Das Modell (eine eigene Kopie).</param>
        /// <param name="ziel">Das Ziel.</param>
        /// <param name="loeser">Der Löser.</param>
        /// <param name="start">Ein Plan als Startpunkt, oder <c>null</c>.</param>
        /// <param name="aufhoeren">Bricht ab, oder <c>null</c>.</param>
        /// <param name="melden">Bekommt jeden besseren Plan.</param>
        /// <param name="bewiesenMelden">Bekommt den besten Wert, sobald er bewiesen ist.</param>
        /// <param name="grenzeMelden">Bekommt jede höhere Grenze: Darunter kommt kein Plan.</param>
        public Dauerlauf(Ganzzahlmodell modell, List<(int Spalte, double Faktor)> ziel, ISchrankenloeser loeser, double[]? start, Func<bool>? aufhoeren, Action<double[]> melden, Action<int> bewiesenMelden, Action<int> grenzeMelden)
        {
            void Neu(double[] werte)
            {
                double neu = Wert(ziel, werte);
                lock (sperre)
                {
                    if (neu > wert - 0.5)
                    {
                        return;
                    }

                    wert = neu;
                    bester = werte;
                }

                melden(werte);
            }

            aufgabe = Task.Run(() =>
            {
                (int schranke, int? gefunden, double[]? werte, _) = Minimieren(modell, ziel, loeser, Regel.Hoechstens, start, () => ende || aufhoeren?.Invoke() == true, Regel, Neu, ohneWarten: true, grenzeMelden);
                if (werte is not null)
                {
                    Neu(werte);
                }

                grenzeMelden(schranke);
                if (gefunden is int g && schranke >= g)
                {
                    bewiesen = true;
                    bewiesenMelden(g);
                }
            });
        }

        /// <summary>Holt einen Wert, der angibt, ob sein bester Plan bewiesen der beste ist.</summary>
        public bool Bewiesen => bewiesen;

        /// <summary>Holt einen Wert, der angibt, ob er noch rechnet.</summary>
        public bool Rechnet => !aufgabe.IsCompleted;

        /// <summary>Sein bester Plan, wenn er besser ist als ein Wert.</summary>
        /// <param name="als">Der Wert.</param>
        /// <returns>Der Plan, oder <c>null</c>.</returns>
        public double[]? Besser(double als)
        {
            lock (sperre)
            {
                return wert < als - 0.5 ? bester : null;
            }
        }

        /// <summary>Beendet die Rechnung und wartet auf sie (höchstens ein paar Zehntelsekunden).</summary>
        public void Dispose()
        {
            ende = true;

            // Die Schranke rechnet auf einem Hintergrund-Thread ohne Synchronisationskontext: Warten blockiert keine Oberfläche.
#pragma warning disable VSTHRD002
            aufgabe.Wait();
#pragma warning restore VSTHRD002
        }
    }
}

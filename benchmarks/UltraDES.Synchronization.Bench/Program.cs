using System.Diagnostics;
using System.Globalization;

namespace UltraDES.Synchronization.Bench
{
    /// <summary>
    /// Compares the 240-state cell with recorded TAC companion timings (results/case_study.json)
    /// and checks exact and heuristic reset searches on the same Černý automata.
    /// </summary>
    public static class Program
    {
        /// <summary>Runs the comparisons and returns zero if all searches pass their checks.</summary>
        public static int Main()
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var cell = ManufacturingCell.Create();
            var plant = cell.Plant;
            Console.WriteLine("Cell states {0}, transitions {1}, |Q0| {2}", plant.Size, plant.Transitions.Count(), cell.InitialStates.Count);

            var rows = new[]
            {
                Time("Γ_INC", () => plant.SynthesizeOpacityReset(cell.Secret, cell.NonSecret, cell.Forcible, OpacityGoal.Inclusion), 0.000535),
                Time("Γ_PUB", () => plant.SynthesizeOpacityReset(cell.Secret, cell.NonSecret, cell.Forcible, OpacityGoal.Public, cell.Observable), 0.238),
                Time("Γ_SYN", () => plant.SynthesizeOpacityReset(cell.Secret, cell.NonSecret, cell.Forcible, OpacityGoal.Synchronization), 0.035),
                Time("modular", () => cell.ModularReset(), 0.000142)
            };

            Console.WriteLine();
            Console.WriteLine("{0,-10} {1,8} {2,8} {3,12} {4,12}", "search", "length", "nodes", "C# s", "Python s");
            foreach (var row in rows)
            {
                Console.WriteLine(
                    "{0,-10} {1,8} {2,8} {3,12:0.000000} {4,12:0.000000}",
                    row.Name,
                    row.Length,
                    row.Nodes,
                    row.Seconds,
                    row.PythonSeconds);
            }

            Console.WriteLine();
            Console.WriteLine("Černý reset words (median of 3 runs after warm-up)");
            Console.WriteLine("{0,3} {1,-20} {2,9} {3,7} {4,5} {5,10}", "n", "search", "threshold", "length", "rank", "C# ms");
            foreach (var n in new[] { 8, 12, 14 }) CompareResets(n);
            return rows.All(row => row.Length > 0) ? 0 : 1;
        }

        private static void CompareResets(int n)
        {
            var automaton = AutomatonFamilies.Cerny(n);
            var threshold = AutomatonFamilies.CernyThreshold(n);
            Run("Forward BFS", () => automaton.ShortestResetWord(), exact: true);
            Run("Bidirectional BFS", () => automaton.ShortestResetWordBidirectional(), exact: true);
            Run("SynchroP", () => automaton.SynchroPResetWord());
            Run("SynchroPL", () => automaton.SynchroPLResetWord());
            Run("FastSynchro", () => automaton.FastSynchroResetWord());
            Run("BeamSearch (64)", () => automaton.BeamSearchResetWord(beamWidth: 64));
            Run("Natarajan 2′", () => automaton.NatarajanAlgorithm2PrimeResetWord());

            void Run(string name, Func<IReadOnlyList<AbstractEvent>> search, bool exact = false)
            {
                search();
                var samples = new (double Milliseconds, int Length, int Rank)[3];
                for (var i = 0; i < samples.Length; i++)
                {
                    var start = Stopwatch.GetTimestamp();
                    var word = search();
                    var elapsed = Stopwatch.GetElapsedTime(start);
                    var rank = word == null ? 0 : automaton.Rank(word);
                    if (rank != 1 || word.Count < threshold || (exact && word.Count != threshold))
                        throw new InvalidOperationException($"{name} failed the reset check for C{n}.");
                    samples[i] = (elapsed.TotalMilliseconds, word.Count, rank);
                }
                Array.Sort(samples);
                var median = samples[1];
                Console.WriteLine("{0,3} {1,-20} {2,9} {3,7} {4,5} {5,10:F3}",
                    n, name, threshold, median.Length, median.Rank, median.Milliseconds);
            }
        }

        private static Row Time(string name, Func<WordSearchResult> search, double pythonSeconds)
        {
            search();
            var watch = Stopwatch.StartNew();
            var result = search();
            watch.Stop();
            return new Row(name, result.Word.Count, result.Nodes, watch.Elapsed.TotalSeconds, pythonSeconds);
        }

        private readonly struct Row
        {
            public Row(string name, int length, int nodes, double seconds, double pythonSeconds)
            {
                Name = name;
                Length = length;
                Nodes = nodes;
                Seconds = seconds;
                PythonSeconds = pythonSeconds;
            }

            public string Name { get; }

            public int Length { get; }

            public int Nodes { get; }

            public double Seconds { get; }

            public double PythonSeconds { get; }
        }
    }
}

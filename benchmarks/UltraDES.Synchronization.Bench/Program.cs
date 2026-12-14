using System.Diagnostics;
using System.Linq;
using UltraDES.Synchronization;

namespace UltraDES.Synchronization.Bench
{
    /// <summary>
    /// Times the 240-state cell against the Python timings stored with the TAC companion
    /// (results/case_study.json). The Python numbers are from that run, not a fresh Python execution.
    /// </summary>
    public static class Program
    {
        public static int Main()
        {
            var cell = ManufacturingCell.Create();
            var plant = cell.Plant;
            System.Console.WriteLine("Cell states {0}, transitions {1}, |Q0| {2}", plant.Size, plant.Transitions.Count(), cell.InitialStates.Count);

            var rows = new[]
            {
                Time("Γ_INC", () => plant.SynthesizeOpacityReset(cell.Secret, cell.NonSecret, cell.Forcible, OpacityGoal.Inclusion), 0.000535),
                Time("Γ_PUB", () => plant.SynthesizeOpacityReset(cell.Secret, cell.NonSecret, cell.Forcible, OpacityGoal.Public, cell.Observable), 0.238),
                Time("Γ_SYN", () => plant.SynthesizeOpacityReset(cell.Secret, cell.NonSecret, cell.Forcible, OpacityGoal.Synchronization), 0.035),
                Time("modular", () => cell.ModularReset(), 0.000142)
            };

            System.Console.WriteLine();
            System.Console.WriteLine("{0,-10} {1,8} {2,8} {3,12} {4,12}", "search", "length", "nodes", "C# s", "Python s");
            foreach (var row in rows)
            {
                System.Console.WriteLine(
                    "{0,-10} {1,8} {2,8} {3,12:0.000000} {4,12:0.000000}",
                    row.Name,
                    row.Length,
                    row.Nodes,
                    row.Seconds,
                    row.PythonSeconds);
            }

            var cerny = Stopwatch.StartNew();
            var threshold = AutomatonFamilies.Cerny(8).ResetThreshold();
            cerny.Stop();
            System.Console.WriteLine();
            System.Console.WriteLine("Cerny n=8 threshold {0} in {1:0.000} s", threshold, cerny.Elapsed.TotalSeconds);
            return threshold == 49 && rows.All(row => row.Length > 0) ? 0 : 1;
        }

        private static Row Time(string name, System.Func<WordSearchResult> search, double pythonSeconds)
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

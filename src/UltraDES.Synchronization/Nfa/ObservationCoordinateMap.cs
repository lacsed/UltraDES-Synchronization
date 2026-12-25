#nullable enable
using System.Globalization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace UltraDES.Synchronization.Nfa
{
    /// <summary>Loads observation-zone coordinates and rejects missing or malformed labels.</summary>
    public static class ObservationCoordinateMap
    {
        /// <summary>Reads <c>observation_coordinates</c> and checks that every state observation is present.</summary>
        public static IReadOnlyDictionary<string, double[]> LoadAndValidate(string json, IndexedNfa nfa)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            if (nfa == null) throw new ArgumentNullException(nameof(nfa));

            XElement root;
            try
            {
                var quotas = new XmlDictionaryReaderQuotas();
                XmlDictionaryReaderQuotas.Max.CopyTo(quotas);
                quotas.MaxDepth = 64;
                using var reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), quotas);
                root = XElement.Load(reader);
            }
            catch (XmlException ex)
            {
                throw new FormatException("Invalid observation JSON.", ex);
            }

            var obs = root.Element("observation_coordinates");
            if (obs == null || (string?)obs.Attribute("type") != "object")
                throw new InvalidOperationException("JSON is missing a valid observation_coordinates object.");

            var coords = new Dictionary<string, double[]>(StringComparer.Ordinal);
            int? dimension = null;
            foreach (var prop in obs.Elements())
            {
                if ((string?)prop.Attribute("type") != "array")
                    throw new InvalidOperationException($"Observation '{prop.Name.LocalName}' has non-array coordinates.");
                var values = prop.Elements().Select(v =>
                {
                    if (!double.TryParse(v.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                        throw new InvalidOperationException($"Observation '{prop.Name.LocalName}' has a non-numeric coordinate.");
                    return d;
                }).ToArray();
                if (values.Length == 0)
                    throw new InvalidOperationException($"Observation '{prop.Name.LocalName}' has empty coordinates.");
                if (values.Any(v => double.IsNaN(v) || double.IsInfinity(v)))
                    throw new InvalidOperationException($"Observation '{prop.Name.LocalName}' has a non-finite coordinate.");
                dimension ??= values.Length;
                if (values.Length != dimension)
                    throw new InvalidOperationException($"Observation '{prop.Name.LocalName}' has dimension {values.Length}, expected {dimension}.");
                if (!coords.TryAdd(prop.Name.LocalName, values))
                    throw new InvalidOperationException($"Duplicate observation coordinate '{prop.Name.LocalName}'.");
            }
            if (coords.Count == 0)
                throw new InvalidOperationException("observation_coordinates is empty.");

            foreach (var state in nfa.States)
            {
                if (string.IsNullOrEmpty(state.Observation) || !coords.ContainsKey(state.Observation))
                    throw new InvalidOperationException(
                        $"State '{state.Name}' has observation '{state.Observation}' that is missing from observation_coordinates.");
            }
            return coords;
        }

        /// <summary>L-infinity distance between two state observations. Unknown labels throw.</summary>
        public static double Distance(IReadOnlyDictionary<string, double[]> coords, NfaStateInfo a, NfaStateInfo b)
        {
            if (coords == null) throw new ArgumentNullException(nameof(coords));
            if (a.Observation == null || b.Observation == null ||
                !coords.TryGetValue(a.Observation, out var ca) || !coords.TryGetValue(b.Observation, out var cb))
                throw new InvalidOperationException($"Missing observation_coordinates for '{a.Observation}' or '{b.Observation}'.");
            if (ca.Length != cb.Length)
                throw new InvalidOperationException("Observation coordinate dimensions differ.");
            double maxDiff = 0;
            for (int i = 0; i < ca.Length; i++)
                maxDiff = Math.Max(maxDiff, Math.Abs(ca[i] - cb[i]));
            return maxDiff;
        }
    }
}

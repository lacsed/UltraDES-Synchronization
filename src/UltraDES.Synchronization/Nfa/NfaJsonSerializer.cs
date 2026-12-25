#nullable enable
using System.Globalization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace UltraDES.Synchronization.Nfa
{
    /// <summary>Reads compact and rich NFA JSON and writes a self-contained rich representation.</summary>
    public static class NfaJsonSerializer
    {
        /// <summary>Reads an NFA from a JSON file.</summary>
        public static IndexedNfa FromJsonFile(string path) => FromJson(File.ReadAllText(path));

        /// <summary>Reads an NFA from JSON. If initial states are unspecified, all safe states are initial.</summary>
        /// <remarks>Events default to controllable and observable. Unsafe states must be explicitly designated.</remarks>
        public static IndexedNfa FromJson(string json) => FromJson(json, Array.Empty<string>());

        /// <summary>Reads an NFA, additionally treating the supplied state names as unsafe.</summary>
        public static IndexedNfa FromJson(string json, IEnumerable<string> unsafeStateNames)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            if (unsafeStateNames == null) throw new ArgumentNullException(nameof(unsafeStateNames));
            XElement root;
            try
            {
                // The framework's JSON reader exposes objects and arrays as typed XML elements.
                var quotas = new XmlDictionaryReaderQuotas();
                XmlDictionaryReaderQuotas.Max.CopyTo(quotas);
                quotas.MaxDepth = 64;
                using var reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), quotas);
                root = XElement.Load(reader, LoadOptions.PreserveWhitespace);
            }
            catch (XmlException ex)
            {
                throw new FormatException("Invalid NFA JSON.", ex);
            }

            Require(root, "object");
            var stateItems = Items(root.Element("states")).ToArray();
            var eventItems = Items(root.Element("events")).ToArray();
            var stateIndices = Names(stateItems);
            var eventIndices = Names(eventItems);
            var states = ReadStates(root, stateItems, stateIndices, unsafeStateNames);
            var events = ReadEvents(root, eventItems, eventIndices);
            var edges = ReadTransitions(root.Element("transitions"), stateIndices, eventIndices);
            return new IndexedNfa(Text(root.Element("name")) ?? string.Empty, states, events, edges,
                ReadParameters(Field(root, "params", "parameters")));
        }

        private static IEnumerable<NfaStateInfo> ReadStates(XElement root, XElement[] items,
            Dictionary<string, int> indices, IEnumerable<string> unsafeStateNames)
        {
            HashSet<string> StateSet(XElement? field)
            {
                var names = field == null ? new HashSet<string>() : Strings(field).ToHashSet(StringComparer.Ordinal);
                foreach (var name in names) Resolve(indices, name, "state");
                return names;
            }

            var initialField = Field(root, "initial_states", "initialStates", "initial");
            var defaultInitial = initialField == null && !items.Any(item => item.Element("initial") != null);
            var initial = StateSet(initialField);
            var marked = StateSet(Field(root, "marked_states", "markedStates", "marked"));
            var secret = StateSet(Field(root, "secret_states", "secretStates", "secrets", "secret_set"));
            var forbidden = StateSet(Field(root, "unsafe_states", "unsafeStates", "forbidden_states"));
            forbidden.UnionWith(unsafeStateNames);
            var observations = Map(Field(root, "observation_map", "observations"));
            var cells = Map(Field(root, "cell_labels", "cells"));

            for (var i = 0; i < items.Length; i++)
            {
                var item = items[i];
                var name = Name(item);
                var isUnsafe = forbidden.Contains(name) || Flag(item.Element("unsafe"));
                var cell = cells.GetValueOrDefault(name);
                var index = Field(item, "cell_index", "index") ?? Field(cell, "cell_index", "index");
                var center = Field(item, "cell_center", "center") ?? Field(cell, "cell_center", "center");
                yield return new NfaStateInfo(i, name,
                    initial.Contains(name) || Flag(item.Element("initial"), defaultInitial && !isUnsafe),
                    marked.Contains(name) || Flag(item.Element("marked")),
                    secret.Contains(name) || Flag(item.Element("secret")), isUnsafe,
                    Text(observations.GetValueOrDefault(name) ?? item.Element("observation")),
                    index == null || Kind(index) == "null" ? null : Items(index).Select(Integer).ToArray(), Vector(center),
                    Text(item.Element("label") ?? cell?.Element("label")));
            }
        }

        private static IEnumerable<NfaEventInfo> ReadEvents(XElement root, XElement[] items,
            Dictionary<string, int> indices)
        {
            var controllable = Map(root.Element("controllability"));
            var observable = Map(root.Element("observability"));
            foreach (var item in items)
            {
                var name = Name(item);
                yield return new NfaEventInfo(indices[name], name,
                    Flag(controllable.GetValueOrDefault(name) ?? item.Element("controllable"), true),
                    Flag(observable.GetValueOrDefault(name) ?? item.Element("observable"), true));
            }
        }

        private static IEnumerable<(int, int, int)> ReadTransitions(XElement? transitions,
            Dictionary<string, int> states, Dictionary<string, int> events)
        {
            if (transitions == null) yield break;
            foreach (var item in Items(transitions))
            {
                XElement? from, ev, to;
                if (Kind(item) == "array")
                {
                    var triple = item.Elements().ToArray();
                    if (triple.Length != 3) throw new FormatException("A transition requires three entries.");
                    (from, ev, to) = (triple[0], triple[1], triple[2]);
                }
                else
                {
                    Require(item, "object");
                    from = Field(item, "from", "source");
                    ev = item.Element("event");
                    to = Field(item, "to", "target");
                }
                var source = Resolve(states, RequiredText(from), "state");
                var eventIndex = Resolve(events, RequiredText(ev), "event");
                foreach (var target in Strings(to))
                    yield return (source, eventIndex, Resolve(states, target, "state"));
            }
        }

        private static NfaAbstractionParams? ReadParameters(XElement? item)
        {
            if (item == null || Kind(item) == "null") return null;
            var fields = Map(item);
            var lower = Vector(item.Element("domain_lower"));
            var upper = Vector(item.Element("domain_upper"));
            if (item.Element("domain") is XElement domain)
            {
                var bounds = Items(domain).Select(pair => Vector(pair)).ToArray();
                if (bounds.Any(pair => pair?.Length != 2))
                    throw new FormatException("Each domain interval must contain two bounds.");
                lower ??= bounds.Select(pair => pair![0]).ToArray();
                upper ??= bounds.Select(pair => pair![1]).ToArray();
            }

            var extra = Map(item.Element("extra")).ToDictionary(p => p.Key, p => Number(p.Value));
            foreach (var field in fields)
                if (Kind(field.Value) == "number" && field.Key is not ("epsilon" or "eta" or "tau"))
                    extra[field.Key] = Number(field.Value);
            return new NfaAbstractionParams(OptionalNumber(item.Element("epsilon")), OptionalNumber(item.Element("eta")),
                OptionalNumber(item.Element("tau")), lower, upper,
                extra.Count == 0 && item.Element("extra") == null ? null : extra);
        }

        private static Dictionary<string, int> Names(XElement[] items)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < items.Length; i++)
            {
                var name = Name(items[i]);
                if (!result.TryAdd(name, i)) throw new FormatException($"Duplicate name '{name}'.");
            }
            return result;
        }

        private static string Name(XElement item) => RequiredText(Kind(item) == "object" ? item.Element("name") : item);

        private static int Resolve(Dictionary<string, int> indices, string name, string kind) =>
            indices.TryGetValue(name, out var index) ? index : throw new FormatException($"Unknown {kind} '{name}'.");

        private static XElement? Field(XElement? item, params string[] names)
        {
            if (item == null) return null;
            foreach (var name in names)
                if (item.Element(name) is XElement field) return field;
            return null;
        }

        private static string? Kind(XElement item) => (string?)item.Attribute("type");

        private static XElement Require(XElement? item, string type)
        {
            if (item == null || Kind(item) != type)
                throw new FormatException($"Expected a JSON {type} for '{item?.Name.LocalName ?? "missing field"}'.");
            return item;
        }

        private static Dictionary<string, XElement> Map(XElement? item)
        {
            var result = new Dictionary<string, XElement>(StringComparer.Ordinal);
            if (item == null) return result;
            foreach (var field in Require(item, "object").Elements())
            {
                // JSON keys that are not XML names are represented by an 'item' attribute.
                var key = (string?)field.Attribute("item") ?? field.Name.LocalName;
                if (!result.TryAdd(key, field)) throw new FormatException($"Duplicate entry '{key}'.");
            }
            return result;
        }

        private static IEnumerable<XElement> Items(XElement? item) => Require(item, "array").Elements();

        private static string RequiredText(XElement? item) => Require(item, "string").Value;

        private static string? Text(XElement? item) => item == null || Kind(item) == "null" ? null : RequiredText(item);

        private static IEnumerable<string> Strings(XElement? item) => item != null && Kind(item) == "array"
            ? Items(item).Select(RequiredText) : new[] { RequiredText(item) };

        private static bool Flag(XElement? item, bool fallback = false) =>
            item == null ? fallback : bool.Parse(Require(item, "boolean").Value);

        private static int Integer(XElement item) => int.Parse(Require(item, "number").Value, CultureInfo.InvariantCulture);

        private static double Number(XElement item)
        {
            var value = double.Parse(Require(item, "number").Value, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (!double.IsFinite(value)) throw new FormatException("Expected a finite number.");
            return value;
        }

        private static double? OptionalNumber(XElement? item) => item == null || Kind(item) == "null" ? null : Number(item);

        private static double[]? Vector(XElement? item) =>
            item == null || Kind(item) == "null" ? null : Items(item).Select(Number).ToArray();

        /// <summary>Writes a rich NFA document, including explicit flags even for empty state sets.</summary>
        public static string ToJson(IndexedNfa nfa)
        {
            if (nfa == null) throw new ArgumentNullException(nameof(nfa));
            using var stream = new MemoryStream();
            using var writer = JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, false);

            void Start(string key, string type)
            {
                writer.WriteStartElement(key);
                writer.WriteAttributeString("type", type);
            }

            void StringField(string key, string? value)
            {
                if (value == null) return;
                Start(key, "string");
                writer.WriteString(value);
                writer.WriteEndElement();
            }

            void BooleanField(string key, bool value)
            {
                Start(key, "boolean");
                writer.WriteValue(value);
                writer.WriteEndElement();
            }

            void NumberField(string key, double? value, bool customKey = false)
            {
                if (value == null) return;
                if (!double.IsFinite(value.Value)) throw new ArgumentException("JSON requires finite numbers.", nameof(nfa));
                if (customKey)
                {
                    writer.WriteStartElement("a", "item", "item");
                    writer.WriteAttributeString("item", key);
                    writer.WriteAttributeString("type", "number");
                }
                else Start(key, "number");
                writer.WriteString(value.Value.ToString("R", CultureInfo.InvariantCulture));
                writer.WriteEndElement();
            }

            void VectorField(string key, IEnumerable<double>? values)
            {
                if (values == null) return;
                Start(key, "array");
                foreach (var value in values) NumberField("item", value);
                writer.WriteEndElement();
            }

            Start("root", "object");
            StringField("name", nfa.Name);
            Start("states", "array");
            foreach (var s in nfa.States)
            {
                Start("item", "object");
                StringField("name", s.Name);
                BooleanField("initial", s.IsInitial);
                BooleanField("marked", s.IsMarked);
                BooleanField("secret", s.IsSecret);
                BooleanField("unsafe", s.IsUnsafe);
                StringField("observation", s.Observation);
                StringField("label", s.Label);
                VectorField("cell_index", s.CellIndex?.Select(i => (double)i));
                VectorField("cell_center", s.CellCenter);
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            Start("events", "array");
            foreach (var ev in nfa.Events)
            {
                Start("item", "object");
                StringField("name", ev.Name);
                BooleanField("controllable", ev.IsControllable);
                BooleanField("observable", ev.IsObservable);
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            Start("transitions", "array");
            foreach (var (source, ev, target) in nfa.Transitions())
            {
                Start("item", "array");
                StringField("item", nfa.States[source].Name);
                StringField("item", nfa.Events[ev].Name);
                StringField("item", nfa.States[target].Name);
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            if (nfa.AbstractionParams is NfaAbstractionParams parameters)
            {
                Start("params", "object");
                NumberField("epsilon", parameters.Epsilon);
                NumberField("eta", parameters.Eta);
                NumberField("tau", parameters.Tau);
                VectorField("domain_lower", parameters.DomainLower);
                VectorField("domain_upper", parameters.DomainUpper);
                if (parameters.Extra != null)
                {
                    Start("extra", "object");
                    foreach (var pair in parameters.Extra) NumberField(pair.Key, pair.Value, true);
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            writer.Flush();
            return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
        }
    }
}

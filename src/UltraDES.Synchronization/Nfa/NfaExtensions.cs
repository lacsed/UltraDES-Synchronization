#nullable enable
using UltraDES;

namespace UltraDES.Synchronization.Nfa
{
    /// <summary>Conversions from UltraDES automata to indexed NFAs.</summary>
    public static class NfaExtensions
    {
        /// <inheritdoc cref="IndexedNfa.FromDeterministicFiniteAutomaton"/>
        public static IndexedNfa ToIndexedNfa(this DeterministicFiniteAutomaton dfa,
            IEnumerable<AbstractState>? initialStates = null, IEnumerable<AbstractState>? secretStates = null,
            Func<AbstractState, string?>? observationMap = null) =>
            IndexedNfa.FromDeterministicFiniteAutomaton(dfa, initialStates, secretStates, observationMap);
    }
}

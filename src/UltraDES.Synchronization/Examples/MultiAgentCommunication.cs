using System.Globalization;
using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// The five-agent communication scheme of CDC 2021, Section V.
    /// </summary>
    /// <remarks>
    /// Agents are states 0, …, n−1. A ring in which the only event is the task message b exposes the
    /// leader once the intruder knows the final state. Replacing the ring by the Černý automaton on
    /// {a, b} embeds the same task in a synchronizing word, so every agent is a possible leader.
    /// </remarks>
    public static class MultiAgentCommunication
    {
        /// <summary>
        /// The ring of Section V-A: state m goes to m+1 (mod n) on the single event b.
        /// </summary>
        /// <param name="agents">Number of agents. The case study uses 5.</param>
        /// <returns>The ring. The initial state is agent 0; every state is a possible leader.</returns>
        public static DeterministicFiniteAutomaton Ring(int agents = 5)
        {
            if (agents < 2) throw new ArgumentOutOfRangeException(nameof(agents));
            var message = new Event("b", Controllability.Uncontrollable);
            var states = Named(agents);
            var transitions = new Transition[agents];
            for (var i = 0; i < agents; i++)
                transitions[i] = new Transition(states[i], message, states[(i + 1) % agents]);
            return new DeterministicFiniteAutomaton(transitions, states[0], "Ring" + agents.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// The Černý communication model of Section V-B. Event a is the extra message that confuses
        /// the intruder. The shortest synchronizing word has length (n − 1)² and ends in state 1.
        /// </summary>
        /// <param name="agents">Number of agents. The case study uses 5.</param>
        /// <returns>The Černý automaton C_n.</returns>
        public static DeterministicFiniteAutomaton Synchronizing(int agents = 5)
        {
            return AutomatonFamilies.Cerny(agents);
        }

        /// <summary>
        /// How many b-steps the ring needs to go from <paramref name="leader"/> to <paramref name="receiver"/>.
        /// </summary>
        /// <param name="agents">Number of agents.</param>
        /// <param name="leader">Leader state. The case study uses 4.</param>
        /// <param name="receiver">Agent that executes the task. The case study uses 2.</param>
        /// <returns>The string b repeated (receiver − leader) mod n times. For 4 then 2 on five agents this is bbb.</returns>
        public static IReadOnlyList<AbstractEvent> RingMission(int agents, int leader, int receiver)
        {
            var ring = Ring(agents);
            var message = ring.Events.Single();
            var steps = ((receiver - leader) % agents + agents) % agents;
            var word = new AbstractEvent[steps];
            for (var i = 0; i < steps; i++) word[i] = message;
            return word;
        }

        /// <summary>
        /// Synchronizing mission of Section V-C: the Černý word, which ends in state 1, followed by
        /// enough b-steps to reach <paramref name="receiver"/>.
        /// </summary>
        /// <param name="agents">Number of agents.</param>
        /// <param name="receiver">Agent that must receive the task. The case study uses 2, so one extra b.</param>
        /// <returns>The word ws. For five agents and receiver 2 the length is 16 + 1 = 17.</returns>
        public static IReadOnlyList<AbstractEvent> SynchronizingMission(int agents, int receiver)
        {
            var model = Synchronizing(agents);
            var reset = model.Events.Single(ev => ev.ToString() == "a");
            var cycle = model.Events.Single(ev => ev.ToString() == "b");
            var word = new List<AbstractEvent>(AutomatonFamilies.CernyWord(agents, reset, cycle));
            var steps = ((receiver - 1) % agents + agents) % agents;
            for (var i = 0; i < steps; i++) word.Add(cycle);
            return word;
        }

        private static State[] Named(int agents)
        {
            var states = new State[agents];
            for (var i = 0; i < agents; i++)
                states[i] = new State(i.ToString(CultureInfo.InvariantCulture), i == 0 ? Marking.Marked : Marking.Unmarked);
            return states;
        }
    }
}

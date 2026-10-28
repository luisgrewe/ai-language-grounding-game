using System.Collections.Generic;
using UnityEngine;

namespace GroundingGame.Stall
{
    /// <summary>
    /// One shift's worth of pressure. Escalation across shifts is authored here rather than in
    /// code, so later shifts are content work instead of new systems.
    ///
    /// Must stay in a file of its own name: Unity only resolves the script reference of an asset
    /// when the type lives in a matching file, and assets of an unresolvable type load as null.
    /// </summary>
    [CreateAssetMenu(fileName = "Shift", menuName = "AI Grounding Game/Shift Definition")]
    public class ShiftDefinition : ScriptableObject
    {
        public int shiftNumber = 1;
        public string title = "Opening Shift";

        [TextArea(2, 5)]
        public string briefing = "Your first day. Teach the alien what things are called.";

        public List<OrderDefinition> orderPool = new List<OrderDefinition>();

        [Tooltip("How many customers arrive before the shift ends.")]
        public int customerCount = 4;

        [Tooltip("How many can be waiting at once. Raising this is what eventually outpaces one pair of hands.")]
        public int maxSimultaneousCustomers = 1;

        public float firstSpawnDelay = 4f;

        public float spawnInterval = 14f;

        [Tooltip("Scales each order's patience, for tightening the screws on later shifts.")]
        public float patienceMultiplier = 1f;
    }
}

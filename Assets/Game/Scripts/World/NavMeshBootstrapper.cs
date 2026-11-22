using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace GroundingGame.World
{
    /// <summary>
    /// Bakes the walkable surface when the scene loads. Baking at runtime keeps the generated scene
    /// self-contained: there is no NavMesh asset to keep in sync with a procedurally built market,
    /// and the plaza is small enough that the bake costs a few milliseconds.
    ///
    /// Agents that woke before the bake failed to register ("there is no valid NavMesh"), so they
    /// are put back onto the surface here. The execution order only biases script Awake calls, which
    /// is why the re-registration pass is the part actually relied on.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    [RequireComponent(typeof(NavMeshSurface))]
    public class NavMeshBootstrapper : MonoBehaviour
    {
        private void Awake()
        {
            var surface = GetComponent<NavMeshSurface>();
            if (surface == null)
            {
                return;
            }

            surface.BuildNavMesh();
            ReseatAgents(surface.agentTypeID);
        }

        private static void ReseatAgents(int surfaceAgentType)
        {
            NavMeshAgent[] agents = Object.FindObjectsByType<NavMeshAgent>();

            for (int i = 0; i < agents.Length; i++)
            {
                NavMeshAgent agent = agents[i];
                if (!agent.isActiveAndEnabled || agent.isOnNavMesh)
                {
                    continue;
                }

                var filter = new NavMeshQueryFilter
                {
                    agentTypeID = agent.agentTypeID,
                    areaMask = agent.areaMask
                };

                agent.enabled = false;
                NavMeshHit hit;
                if (!NavMesh.SamplePosition(agent.transform.position, out hit, 6f, filter))
                {
                    // A player build can keep a stale agent type on the prefab that no longer matches
                    // the one the surface bakes for; walking on the mesh that exists beats standing still.
                    filter.agentTypeID = surfaceAgentType;
                    if (agent.agentTypeID == surfaceAgentType ||
                        !NavMesh.SamplePosition(agent.transform.position, out hit, 6f, filter))
                    {
                        Debug.LogWarning($"No compatible NavMesh point within 6 meters of {agent.name}.", agent);
                        agent.enabled = true;
                        continue;
                    }

                    agent.agentTypeID = surfaceAgentType;
                }

                agent.transform.position = hit.position + Vector3.up * agent.baseOffset;
                agent.enabled = true;
            }
        }
    }
}

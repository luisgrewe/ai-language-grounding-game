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
            ReseatAgents();
        }

        private static void ReseatAgents()
        {
            NavMeshAgent[] agents = Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None);

            for (int i = 0; i < agents.Length; i++)
            {
                NavMeshAgent agent = agents[i];
                if (agent == null)
                {
                    continue;
                }

                // Toggling forces the native agent to be created against the surface that now exists.
                agent.enabled = false;
                agent.enabled = true;

                NavMeshHit hit;
                if (NavMesh.SamplePosition(agent.transform.position, out hit, 6f, NavMesh.AllAreas))
                {
                    agent.Warp(hit.position);
                }
            }
        }
    }
}
